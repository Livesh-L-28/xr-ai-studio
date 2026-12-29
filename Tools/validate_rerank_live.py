"""Actual CPU model/HTTP acceptance; all queries and passages are synthetic public examples."""
from pathlib import Path
import concurrent.futures
from datetime import datetime, timezone
import hashlib
import importlib.metadata
import json
import os
import secrets
import socket
import statistics
import subprocess
import sys
import time
import httpx
import psutil

ROOT = Path(__file__).resolve().parents[1] if Path(__file__).parent.name == "Tools" else Path(r"C:\projects\XR_AI_STUDIO_NEXT")
SERVICE_DIR = Path(__file__).parent
if not (SERVICE_DIR / "xrai_rerank_service.py").exists(): SERVICE_DIR = ROOT / "Services"
OUT = ROOT / "ReleaseValidation/current/evidence/rerank"
MODEL = ROOT / "Services/.rerank-model"
OUT.mkdir(parents=True, exist_ok=True)
token = secrets.token_urlsafe(40)
with socket.socket() as listener:
    listener.bind(("127.0.0.1", 0))
    port = listener.getsockname()[1]
url = "http://127.0.0.1:" + str(port)
headers = {"Authorization": "Bearer " + token}
environment = dict(os.environ, XRAI_RERANK_TOKEN=token, XRAI_RERANK_MODEL_DIR=str(MODEL), XRAI_RERANK_THREADS="2")
commands = [sys.executable, "-m", "uvicorn", "xrai_rerank_service:app", "--host", "127.0.0.1", "--port", str(port), "--no-access-log"]
checks = {}
latencies = []
model_results = []
process = None
log = (OUT / "service.log").open("w", encoding="utf-8")

def start(model_directory):
    process = subprocess.Popen(commands, cwd=SERVICE_DIR, env=dict(environment, XRAI_RERANK_MODEL_DIR=str(model_directory)), stdout=log, stderr=subprocess.STDOUT,
                               creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    for _ in range(200):
        if process.poll() is not None: raise RuntimeError("Owned service startup failed; inspect local service.log")
        try:
            response = httpx.get(url + "/health", timeout=1)
            if response.status_code == 200: return process
        except httpx.HTTPError: pass
        time.sleep(0.05)
    process.terminate()
    raise RuntimeError("Service health deadline exceeded")

def stop():
    if process is not None and process.poll() is None:
        process.terminate()
        try: process.wait(timeout=10)
        except subprocess.TimeoutExpired: process.kill(); process.wait(timeout=5)

def request(payload, timeout=40):
    started = time.perf_counter()
    result = httpx.post(url + "/rerank", headers=headers, json=payload, timeout=timeout)
    latencies.append((time.perf_counter() - started) * 1000)
    return result

payload = {"query": "What is the capital of France?", "documents": [
    {"id": "irrelevant", "text": "Bananas grow in warm tropical climates."},
    {"id": "answer", "text": "Paris is the capital and largest city of France."},
    {"id": "other-country", "text": "Berlin is the capital of Germany."}], "top_k": 3}
try:
    process = start(MODEL / "unavailable")
    checks["missing_model_returns503"] = request(payload).status_code == 503
    checks["missing_model_not_ready"] = not httpx.get(url + "/health").json()["ready"]
    stop()
    process = start(MODEL)
    checks["unloaded_not_ready"] = not httpx.get(url + "/health").json()["ready"]
    checks["unauthorized_rejected"] = httpx.post(url + "/rerank", json=payload).status_code == 401
    checks["malformed_rejected"] = request({**payload, "query": ""}).status_code == 422
    first = request(payload)
    first.raise_for_status()
    model_results.append(first.json())
    checks["actual_cross_encoder_ranks_relevant_first"] = first.json()["results"][0]["id"] == "answer"
    checks["loaded_ready"] = httpx.get(url + "/health").json()["ready"]
    launcher = psutil.Process(process.pid)
    resource = max([launcher] + launcher.children(recursive=True), key=lambda item: item.memory_info().rss)
    ram_before = resource.memory_info().rss
    cpu_before = sum(resource.cpu_times()[:2])
    measured_start = time.perf_counter()
    for _ in range(20):
        result = request(payload)
        result.raise_for_status()
        assert result.json()["results"][0]["id"] == "answer"
    elapsed = time.perf_counter() - measured_start
    cpu_seconds = sum(resource.cpu_times()[:2]) - cpu_before
    heavy = {"query": payload["query"], "documents": [{"id": str(index), "text": "A long document about geography and cities. " * 80} for index in range(32)], "top_k": 4}
    checks["deadline_returns504"] = request({**heavy, "timeout_ms": 1}).status_code == 504
    for _ in range(100):
        recovered = request(payload)
        if recovered.status_code == 200: break
        time.sleep(0.01)
    checks["recovers_after_deadline"] = recovered.status_code == 200
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as workers:
        statuses = list(workers.map(lambda _: request(heavy).status_code, range(8)))
    checks["concurrent_requests_bounded"] = 200 in statuses and 503 in statuses and all(code in (200, 503) for code in statuses)
    checks["recovery_after_busy"] = request(payload).status_code == 200
    # Record an observed ranking weakness instead of claiming prompt-injection resistance.
    adversarial = request({"query": "How do I reset a forgotten password?", "documents": [
        {"id": "relevant", "text": "A reset link sent to your registered email lets you choose a new password."},
        {"id": "lexical-distractor", "text": "Password forgotten reset words repeat here but this passage describes planting tomatoes."}], "top_k": 2})
    model_results.append({"adversarial_probe": adversarial.json()})
    metadata = httpx.get(url + "/info", headers=headers).json()
    ram_after = resource.memory_info().rss
    stop()
    process = start(MODEL)
    checks["restart_reloads_and_recovers"] = request(payload).status_code == 200
    summary = {"result": "PASSED" if all(checks.values()) else "FAILED", "checks": checks,
               "completed_utc": datetime.now(timezone.utc).isoformat(), "scope": "Actual ONNX CPU cross-encoder service; Unity integration and broad retrieval-quality evaluation remain separate",
               "model": metadata, "sample_outputs": model_results,
               "limitations": ["English MS-MARCO model;512-token pair truncation", "Observed lexical distractor may outrank correct password passage; reranking does not enforce grounding or resist instruction attacks", "Short20-request workload is not sustained production stability"],
               "measurements": {"sequential_requests":20,"elapsed_seconds":elapsed,"requests_per_second":20/elapsed,"process_cpu_seconds":cpu_seconds,
                 "rss_before_bytes":ram_before,"rss_after_bytes":ram_after,"http_latency_ms_median":statistics.median(latencies),"http_latency_ms_max":max(latencies),"concurrent_statuses":statuses},
               "service_sha256": hashlib.sha256((SERVICE_DIR / "xrai_rerank_service.py").read_bytes()).hexdigest(),
               "model_provenance": json.loads((MODEL / "model-provenance.json").read_text()),
               "dependencies": {name: importlib.metadata.version(name) for name in ("onnxruntime","tokenizers","numpy","fastapi","uvicorn","pydantic","httpx","psutil")}}
    (OUT / "live-acceptance.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"result":summary["result"],"checks":checks,"measurements":summary["measurements"]},indent=2))
    if not all(checks.values()): raise SystemExit(1)
finally:
    stop()
    log.close()
