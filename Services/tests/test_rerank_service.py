"""Protocol and safety checks use explicit model doubles, never live model acceptance."""
import asyncio
import importlib.util
from pathlib import Path
import sys
import tempfile
import threading
import time
import unittest

import httpx

SOURCE = Path(__file__).resolve().parents[1] / "xrai_rerank_service.py"
if not SOURCE.exists(): SOURCE = Path(__file__).with_name("xrai_rerank_service.py")
spec = importlib.util.spec_from_file_location("xrai_rerank_service", SOURCE)
service = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = service
spec.loader.exec_module(service)
TOKEN = "unit-test-token-" + "a" * 32


class ModelDouble:
    ready = False
    model_hashes = {}

    def __init__(self, scores=None, delay=0, failure=None):
        self.scores = [1, 3, 2] if scores is None else scores
        self.delay, self.failure = delay, failure
        self.entered = threading.Event()
        self.exited = threading.Event()

    def predict(self, query, documents, cancel, register):
        self.entered.set()
        try:
            deadline = time.monotonic() + self.delay
            while time.monotonic() < deadline:
                if cancel.wait(0.001): raise service.InferenceCancelled()
            if self.failure: raise self.failure
            self.ready = True
            return self.scores[:len(documents)]
        finally:
            self.exited.set()


class RerankServiceTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.config = service.ServiceConfig(TOKEN, Path(self.directory.name))
        self.headers = {"Authorization": "Bearer " + TOKEN}
        self.payload = {"query": "private application question", "documents": [
            {"id": "first", "text": "first content"}, {"id": "second", "text": "second content"},
            {"id": "third", "text": "third content"}], "top_k": 2}

    def client(self, engine=None, config=None):
        app = service.create_app(config or self.config, engine or ModelDouble())
        return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://test")

    async def test_health_does_not_claim_unloaded_model_ready(self):
        async with self.client() as client:
            health = (await client.get("/health")).json()
            self.assertFalse(health["ready"])
            self.assertFalse(health["model_loaded"])

    async def test_missing_wrong_auth_cannot_reach_inference_or_metadata(self):
        engine = ModelDouble()
        async with self.client(engine) as client:
            for headers in ({}, {"Authorization": "Bearer wrong"}):
                self.assertEqual(401, (await client.post("/rerank", json=self.payload, headers=headers)).status_code)
                self.assertEqual(401, (await client.get("/info", headers=headers)).status_code)
        self.assertFalse(engine.entered.is_set())

    async def test_ranking_preserves_ids_indices_and_reports_raw_model_scores(self):
        async with self.client() as client:
            result = (await client.post("/rerank", json=self.payload, headers=self.headers)).json()
            self.assertEqual(["second", "third"], [item["id"] for item in result["results"]])
            self.assertEqual([1, 2], [item["index"] for item in result["results"]])
            self.assertEqual("cross_encoder_raw_logit", result["score_kind"])
            self.assertNotIn("content", str(result))

    async def test_invalid_inputs_rejected_without_echoing_private_content(self):
        variants = [{**self.payload, "query": ""}, {**self.payload, "query": "x" * 2049},
                    {**self.payload, "documents": []}, {**self.payload, "top_k": True},
                    {**self.payload, "timeout_ms": 30001}, {**self.payload, "unknown": "private-value"},
                    {**self.payload, "documents": [{"id": "same", "text": "private-value"}] * 2}]
        async with self.client() as client:
            for payload in variants:
                response = await client.post("/rerank", json=payload, headers=self.headers)
                self.assertEqual(422, response.status_code)
                self.assertNotIn("private-value", response.text)

    async def test_oversize_body_is_rejected_before_model(self):
        engine = ModelDouble()
        async with self.client(engine) as client:
            response = await client.post("/rerank", content=b"x" * (service.MAX_BODY_BYTES + 1), headers=self.headers)
            self.assertEqual(413, response.status_code)
        self.assertFalse(engine.entered.is_set())

    async def test_busy_model_has_bounded_admission_and_releases_gate(self):
        engine = ModelDouble(delay=0.1)
        async with self.client(engine) as client:
            first = asyncio.create_task(client.post("/rerank", json=self.payload, headers=self.headers))
            for _ in range(200):
                if engine.entered.is_set(): break
                await asyncio.sleep(0.001)
            busy = await client.post("/rerank", json=self.payload, headers=self.headers)
            self.assertEqual(503, busy.status_code)
            self.assertIn("MODEL_BUSY", busy.text)
            self.assertEqual(200, (await first).status_code)
            self.assertEqual(200, (await client.post("/rerank", json=self.payload, headers=self.headers)).status_code)

    async def test_timeout_signals_actual_worker_cancellation_and_recovers(self):
        engine = ModelDouble(delay=0.2)
        async with self.client(engine) as client:
            response = await client.post("/rerank", json={**self.payload, "timeout_ms": 1}, headers=self.headers)
            self.assertEqual(504, response.status_code)
            for _ in range(200):
                if engine.exited.is_set(): break
                await asyncio.sleep(0.001)
            self.assertTrue(engine.exited.is_set())
            engine.delay = 0
            self.assertEqual(200, (await client.post("/rerank", json=self.payload, headers=self.headers)).status_code)

    async def test_missing_real_model_returns_unavailable_without_fabricated_scores(self):
        async with self.client(service.OnnxCrossEncoder(self.config)) as client:
            result = await client.post("/rerank", json=self.payload, headers=self.headers)
            self.assertEqual(503, result.status_code)
            self.assertIn("MODEL_UNAVAILABLE", result.text)
            self.assertNotIn("results", result.text)

    async def test_nonfinite_or_incomplete_model_scores_fail_closed(self):
        for scores in ([float("nan"), 2, 3], [1]):
            async with self.client(ModelDouble(scores)) as client:
                result = await client.post("/rerank", json=self.payload, headers=self.headers)
                self.assertEqual(502, result.status_code)
                self.assertNotIn("results", result.text)

    async def test_rate_limit_applies_to_authenticated_inference(self):
        config = service.ServiceConfig(TOKEN, Path(self.directory.name), requests_per_minute=1)
        async with self.client(config=config) as client:
            self.assertEqual(200, (await client.post("/rerank", json=self.payload, headers=self.headers)).status_code)
            self.assertEqual(429, (await client.post("/rerank", json=self.payload, headers=self.headers)).status_code)

    async def test_empty_secret_prevents_startup(self):
        app = service.create_app(service.ServiceConfig("", Path(self.directory.name)), ModelDouble())
        with self.assertRaisesRegex(RuntimeError, "XRAI_RERANK_TOKEN"):
            async with app.router.lifespan_context(app): pass


if __name__ == "__main__": unittest.main()
