"""Measure actual loopback processing HTTP requests, errors, and service recovery.

This measures the lightweight processing backend only, not AI inference or XR hardware.
"""
import base64
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import secrets
import socket
import statistics
import subprocess
import sys
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'ReleaseValidation/current/evidence'


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', 0))
        port = probe.getsockname()[1]
    url = 'http://127.0.0.1:' + str(port)
    token = secrets.token_urlsafe(24)
    environment = dict(os.environ, XRAI_SERVICE_TOKEN=token)
    command = [sys.executable, '-m', 'uvicorn', 'Services.xrai_fastapi_service:app', '--host', '127.0.0.1', '--port', str(port)]
    flags = subprocess.CREATE_NO_WINDOW if os.name == 'nt' else 0

    def request(path, body=None, authenticated=True):
        headers = {'Content-Type': 'application/json'}
        if authenticated:
            headers['Authorization'] = 'Bearer ' + token
        req = urllib.request.Request(url + path, data=json.dumps(body).encode() if body is not None else None, headers=headers)
        with urllib.request.urlopen(req, timeout=10) as response:
            return json.loads(response.read())

    log = (OUT / 'processing-live-service.log').open('w', encoding='utf-8')
    def start():
        process = subprocess.Popen(command, cwd=ROOT, env=environment, stdout=log, stderr=subprocess.STDOUT, creationflags=flags)
        try:
            until = time.monotonic() + 30
            while time.monotonic() < until:
                if process.poll() is not None:
                    raise RuntimeError('Processing service exited during startup')
                try:
                    state = request('/health')
                    if state.get('service') != 'xrai-fastapi-backend':
                        raise RuntimeError('Unexpected service owns validation port')
                    return process
                except (OSError, urllib.error.URLError):
                    time.sleep(0.1)
            raise RuntimeError('Processing service startup timed out')
        except BaseException:
            if process.poll() is None:
                process.terminate()
                process.wait(timeout=10)
            raise

    process = start()
    try:
        count, concurrency = 200, 8
        def ingest(index):
            text = 'Isolated request ' + str(index) + ': ventilation switch manual. ' * 100
            body = {'filename': 'manual.txt', 'content_base64': base64.b64encode(text.encode()).decode()}
            began = time.perf_counter()
            result = request('/ingest/document', body)
            assert result['text'] == text, 'Cross-request content mismatch'
            return (time.perf_counter() - began) * 1000
        began = time.perf_counter()
        with ThreadPoolExecutor(max_workers=concurrency) as pool:
            latencies = sorted(pool.map(ingest, range(count)))
        elapsed = time.perf_counter() - began
        try:
            request('/health', authenticated=False)
            raise AssertionError('Unauthenticated request succeeded')
        except urllib.error.HTTPError as error:
            assert error.code == 401
        try:
            request('/vision/inspect', {'image_base64': 'invalid!base64'})
            raise AssertionError('Malformed payload succeeded')
        except urllib.error.HTTPError as error:
            assert error.code == 400
        recovered = request('/health')['status'] == 'ok'
        process.terminate()
        process.wait(timeout=15)
        process = start()
        restart_recovered = request('/health')['status'] == 'ok'
        result = {'scope': 'Loopback HTTP text processing only; no AI model/GPU/device benchmark',
                  'requests': count, 'concurrency': concurrency, 'failures': 0,
                  'elapsed_seconds': elapsed, 'throughput_requests_per_second': count / elapsed,
                  'latency_ms': {'min': latencies[0], 'median': statistics.median(latencies),
                                 'p95': latencies[int(0.95 * (len(latencies) - 1))], 'max': latencies[-1]},
                  'unauthorized_rejected': True, 'malformed_input_rejected': True,
                  'recovered_after_invalid_request': recovered, 'recovered_after_process_restart': restart_recovered,
                  'completed_utc': time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())}
        (OUT / 'processing-benchmark.json').write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
        print(json.dumps(result, indent=2))
    finally:
        if process.poll() is None:
            process.terminate()
            process.wait(timeout=15)
        log.close()


if __name__ == '__main__':
    main()
