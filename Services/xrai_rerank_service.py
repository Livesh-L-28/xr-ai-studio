"""Authenticated bounded CPU cross-encoder reranking. No lexical/model-double fallback."""
from __future__ import annotations
import asyncio
from collections import deque
from contextlib import asynccontextmanager
from dataclasses import dataclass
import hashlib
import hmac
import json
import math
import os
from pathlib import Path
import threading
import time
from typing import Annotated

from fastapi import FastAPI, HTTPException, Request
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse
from pydantic import BaseModel, ConfigDict, Field, StringConstraints, model_validator

MODEL_ID = "cross-encoder/ms-marco-MiniLM-L6-v2"
MODEL_REVISION = "233902d25c440f23af6f7d6e94d2946bac0bee0a"
MAX_BODY_BYTES = 262144
MAX_TEXT_CHARACTERS = 131072


@dataclass(frozen=True)
class ServiceConfig:
    token: str
    model_directory: Path
    threads: int = 2
    requests_per_minute: int = 120

    @classmethod
    def environment(cls):
        return cls(os.environ.get("XRAI_RERANK_TOKEN", ""),
                   Path(os.environ.get("XRAI_RERANK_MODEL_DIR", str(Path(__file__).parent / ".rerank-model"))),
                   int(os.environ.get("XRAI_RERANK_THREADS", "2")),
                   int(os.environ.get("XRAI_RERANK_REQUESTS_PER_MINUTE", "120")))


class ModelUnavailable(Exception): pass
class InferenceCancelled(Exception): pass


class OnnxCrossEncoder:
    def __init__(self, configuration):
        self.configuration = configuration
        self.session = None
        self.tokenizer = None
        self.model_hashes = {}
        self._load_lock = threading.Lock()

    @property
    def ready(self): return self.session is not None

    def load(self):
        if self.ready: return
        with self._load_lock:
            if self.ready: return
            folder = self.configuration.model_directory
            try:
                provenance = json.loads((folder / "model-provenance.json").read_text(encoding="utf-8"))
                if provenance["model_id"] != MODEL_ID or provenance["revision"] != MODEL_REVISION or provenance["license"] != "apache-2.0":
                    raise ValueError("Unexpected model provenance")
                for name in ("model.onnx", "tokenizer.json"):
                    sha = hashlib.sha256((folder / name).read_bytes()).hexdigest()
                    if sha != provenance["files"][name]["sha256"]: raise ValueError("Model bytes changed")
                    self.model_hashes[name] = sha
                import onnxruntime as ort
                from tokenizers import Tokenizer
                options = ort.SessionOptions()
                options.intra_op_num_threads = self.configuration.threads
                options.inter_op_num_threads = 1
                options.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
                session = ort.InferenceSession(str(folder / "model.onnx"), sess_options=options,
                                              providers=["CPUExecutionProvider"])
                tokenizer = Tokenizer.from_file(str(folder / "tokenizer.json"))
                tokenizer.enable_truncation(max_length=512)
                tokenizer.enable_padding(pad_id=0, pad_token="[PAD]")
                if {item.name for item in session.get_inputs()} != {"input_ids", "attention_mask", "token_type_ids"}:
                    raise ValueError("Unsupported ONNX input contract")
                self.tokenizer, self.session = tokenizer, session
            except Exception as error:
                self.session = None
                self.tokenizer = None
                raise ModelUnavailable("Pinned cross-encoder model is missing, invalid or cannot be loaded") from error

    def predict(self, query, documents, cancel, register_termination):
        self.load()
        import numpy as np
        import onnxruntime as ort
        scores = []
        for offset in range(0, len(documents), 8):
            if cancel.is_set(): raise InferenceCancelled()
            batch = self.tokenizer.encode_batch([(query, document) for document in documents[offset:offset + 8]])
            feed = {"input_ids": np.asarray([item.ids for item in batch], dtype=np.int64),
                    "attention_mask": np.asarray([item.attention_mask for item in batch], dtype=np.int64),
                    "token_type_ids": np.asarray([item.type_ids for item in batch], dtype=np.int64)}
            run_options = ort.RunOptions()
            register_termination(run_options)
            try:
                if cancel.is_set(): raise InferenceCancelled()
                logits = self.session.run(None, feed, run_options)[0]
                values = np.asarray(logits).reshape(-1).tolist()
                if len(values) != len(batch) or not all(math.isfinite(float(value)) for value in values):
                    raise ValueError("Invalid cross-encoder output")
                scores.extend(float(value) for value in values)
            finally:
                register_termination(None)
        if cancel.is_set(): raise InferenceCancelled()
        return scores


Identifier = Annotated[str, StringConstraints(strict=True, min_length=1, max_length=128, strip_whitespace=True)]
QueryText = Annotated[str, StringConstraints(strict=True, min_length=1, max_length=2048, strip_whitespace=True)]
DocumentText = Annotated[str, StringConstraints(strict=True, min_length=1, max_length=8192, strip_whitespace=True)]


class Candidate(BaseModel):
    model_config = ConfigDict(extra="forbid")
    id: Identifier
    text: DocumentText


class RerankRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    query: QueryText
    documents: list[Candidate] = Field(min_length=1, max_length=32)
    top_k: int = Field(default=4, ge=1, le=32, strict=True)
    timeout_ms: int = Field(default=10000, ge=1, le=30000, strict=True)

    @model_validator(mode="after")
    def bound_total(self):
        if len({item.id for item in self.documents}) != len(self.documents): raise ValueError("Duplicate candidate ID")
        if len(self.query) + sum(len(item.text) for item in self.documents) > MAX_TEXT_CHARACTERS:
            raise ValueError("Combined input too large")
        return self


class AdmissionMiddleware:
    def __init__(self, app, configuration):
        self.app, self.configuration = app, configuration

    async def __call__(self, scope, receive, send):
        if scope["type"] != "http":
            return await self.app(scope, receive, send)
        headers = dict(scope.get("headers", []))
        if scope.get("path") != "/health":
            token = self.configuration.token
            expected = ("Bearer " + token).encode("utf-8")
            if not token or not hmac.compare_digest(headers.get(b"authorization", b""), expected):
                return await JSONResponse({"error": "UNAUTHORIZED"}, 401)(scope, receive, send)
        if scope.get("method") == "POST":
            body = bytearray()
            while True:
                try:
                    message = await asyncio.wait_for(receive(), timeout=10)
                except asyncio.TimeoutError:
                    return await JSONResponse({"error": "REQUEST_BODY_TIMEOUT"}, 408)(scope, receive, send)
                if message["type"] == "http.disconnect": return
                body.extend(message.get("body", b""))
                if len(body) > MAX_BODY_BYTES:
                    return await JSONResponse({"error": "REQUEST_TOO_LARGE"}, 413)(scope, receive, send)
                if not message.get("more_body"): break
            replayed = False
            async def replay():
                nonlocal replayed
                if not replayed:
                    replayed = True
                    return {"type": "http.request", "body": bytes(body), "more_body": False}
                return await receive()
            return await self.app(scope, replay, send)
        return await self.app(scope, receive, send)


def create_app(configuration=None, engine=None):
    config = configuration or ServiceConfig.environment()
    encoder = engine or OnnxCrossEncoder(config)
    gate = threading.BoundedSemaphore(1)
    recent = deque()
    stats = {"completed": 0, "failed": 0, "busy_rejected": 0, "cancelled": 0}

    @asynccontextmanager
    async def lifespan(_):
        if len(config.token) < 24: raise RuntimeError("Set XRAI_RERANK_TOKEN to a secret of at least 24 characters")
        if not 1 <= config.threads <= 16 or not 1 <= config.requests_per_minute <= 10000:
            raise RuntimeError("Invalid reranking thread or request limits")
        yield

    app = FastAPI(title="XR AI cross-encoder reranking", version="0.1.0", lifespan=lifespan,
                  docs_url=None, redoc_url=None, openapi_url=None)
    app.add_middleware(AdmissionMiddleware, configuration=config)
    app.state.encoder = encoder
    app.state.stats = stats

    @app.exception_handler(RequestValidationError)
    async def invalid_request(_request, _error):
        return JSONResponse({"error": "INVALID_REQUEST", "message": "Input does not satisfy the bounded rerank schema"}, 422)

    @app.get("/health")
    async def health():
        return {"service": "xrai-cross-encoder", "running": True, "model_loaded": encoder.ready,
                "ready": encoder.ready, "device": "cpu"}

    @app.get("/info")
    async def info():
        return {"model_id": MODEL_ID, "revision": MODEL_REVISION, "license": "apache-2.0",
                "model_loaded": encoder.ready, "model_sha256": encoder.model_hashes,
                "limits": {"concurrency": 1, "candidates": 32, "query_characters": 2048,
                           "document_characters": 8192, "total_characters": MAX_TEXT_CHARACTERS,
                           "body_bytes": MAX_BODY_BYTES, "tokens_per_pair": 512, "batch_size": 8,
                           "threads": config.threads, "requests_per_minute": config.requests_per_minute},
                "score_kind": "cross_encoder_raw_logit", "stats": dict(stats)}

    @app.post("/rerank")
    async def rerank(payload: RerankRequest, request: Request):
        now = time.monotonic()
        while recent and now - recent[0] >= 60: recent.popleft()
        if len(recent) >= config.requests_per_minute:
            raise HTTPException(429, detail={"error": "RATE_LIMITED"}, headers={"Retry-After": "60"})
        if not gate.acquire(blocking=False):
            stats["busy_rejected"] += 1
            raise HTTPException(503, detail={"error": "MODEL_BUSY"}, headers={"Retry-After": "1"})
        recent.append(now)
        cancel = threading.Event()
        termination_lock = threading.Lock()
        current = [None]
        def terminate(options):
            with termination_lock:
                current[0] = options
                if options is not None and cancel.is_set(): options.terminate = True
        def stop():
            cancel.set()
            with termination_lock:
                if current[0] is not None: current[0].terminate = True
        def execute():
            try:
                return encoder.predict(payload.query, [item.text for item in payload.documents], cancel, terminate)
            finally:
                gate.release()
        async def disconnect_watch():
            while True:
                if await request.is_disconnected():
                    stop()
                    return
                await asyncio.sleep(0.01)
        task = asyncio.create_task(asyncio.to_thread(execute))
        watcher = asyncio.create_task(disconnect_watch())
        # Consume background failures even when a disconnected client/deadline stops awaiting.
        task.add_done_callback(lambda done: done.exception() if not done.cancelled() else None)
        try:
            scores = await asyncio.wait_for(asyncio.shield(task), payload.timeout_ms / 1000)
            if cancel.is_set(): raise InferenceCancelled()
            if len(scores) != len(payload.documents) or not all(math.isfinite(value) for value in scores):
                raise ValueError("Invalid model scores")
            ordered = sorted(range(len(scores)), key=lambda index: (-scores[index], index))[:payload.top_k]
            stats["completed"] += 1
            return {"succeeded": True, "model_id": MODEL_ID, "revision": MODEL_REVISION,
                    "score_kind": "cross_encoder_raw_logit", "latency_ms": round((time.monotonic() - now) * 1000, 3),
                    "results": [{"id": payload.documents[index].id, "index": index, "score": scores[index]} for index in ordered]}
        except asyncio.TimeoutError:
            stats["cancelled"] += 1
            stop()
            raise HTTPException(504, detail={"error": "RERANK_DEADLINE_EXCEEDED"})
        except asyncio.CancelledError:
            stats["cancelled"] += 1
            stop()
            raise
        except InferenceCancelled:
            stats["cancelled"] += 1
            raise HTTPException(499, detail={"error": "RERANK_CANCELLED"})
        except ModelUnavailable:
            stats["failed"] += 1
            raise HTTPException(503, detail={"error": "MODEL_UNAVAILABLE", "message": "Provision the pinned cross-encoder model before inference"})
        except Exception:
            stats["failed"] += 1
            if cancel.is_set():
                raise HTTPException(499, detail={"error": "RERANK_CANCELLED"})
            raise HTTPException(502, detail={"error": "RERANK_INFERENCE_FAILED"})
        finally:
            watcher.cancel()

    return app


app = create_app()
