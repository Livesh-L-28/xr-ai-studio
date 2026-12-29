"""Real loopback Kokoro/Whisper acceptance. No mocks, downloads or device claims."""
from __future__ import annotations
import argparse
import base64
import hashlib
import io
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request
import wave

PHRASE = "The blue lantern is beside the wooden door."


def request(url, body=None):
    payload = None if body is None else json.dumps(body).encode("utf-8")
    req = urllib.request.Request(url, data=payload, headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=180) as response:
            return response.status, response.read()
    except urllib.error.HTTPError as exc:
        return exc.code, exc.read()


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--models-dir", type=Path, required=True)
    parser.add_argument("--whisper-model", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args(argv)
    args.output.mkdir(parents=True, exist_ok=True)
    root = Path(__file__).resolve().parents[2]
    # Reserve a currently unused loopback port. A subsequent bind race fails startup.
    with socket.socket() as probe:
        probe.bind(("127.0.0.1", 0))
        port = probe.getsockname()[1]
    env = os.environ.copy()
    env.update({"XRAI_VOICE_MODELS_DIR": str(args.models_dir.resolve()),
                "XRAI_WHISPER_MODEL": str(args.whisper_model.resolve()),
                "HF_HUB_OFFLINE": "1"})
    command = [sys.executable, "-m", "uvicorn", "Services.VoiceServices.voice_server:app",
               "--host", "127.0.0.1", "--port", str(port)]
    result = {"scope": "real CPU Kokoro synthesis and Faster Whisper recognition over loopback HTTP",
              "hardware_audio_tested": False, "gpu_tested": False, "production_ready": False,
              "started_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), "runs": []}
    started = time.monotonic()
    try:
        import numpy as np
        import soundfile as sf
        for generation in range(2):
            log_path = args.output / ("voice-service-%d.log" % generation)
            process = None
            with log_path.open("wb") as log:
                try:
                    process = subprocess.Popen(command, cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT)
                    base = "http://127.0.0.1:%d" % port
                    deadline = time.monotonic() + 30
                    while True:
                        require(process.poll() is None, "Voice service exited before health acceptance")
                        try:
                            status, payload = request(base + "/health")
                            if status == 200:
                                break
                        except (OSError, urllib.error.URLError):
                            pass
                        require(time.monotonic() < deadline, "Voice service did not become reachable")
                        time.sleep(0.1)
                    initial = json.loads(payload)
                    require(initial["status"] == "not_ready", "Fresh service must report unloaded engines")
                    tick = time.monotonic()
                    status, audio = request(base + "/tts", {"text": PHRASE, "voice": "af_heart", "language": "en"})
                    require(status == 200, "Real synthesis failed with HTTP %d" % status)
                    synthesis_seconds = time.monotonic() - tick
                    samples, original_rate = sf.read(io.BytesIO(audio), dtype="float32")
                    require(samples.ndim == 1 and len(samples) > 0 and np.isfinite(samples).all(), "Synthesis produced invalid audio")
                    require(float(np.max(np.abs(samples))) > 0.01, "Synthesis produced silence")
                    (args.output / ("speech-%d.wav" % generation)).write_bytes(audio)
                    run = {"generation": generation, "synthesis_seconds": synthesis_seconds,
                           "audio_seconds": len(samples) / original_rate, "sample_rate": original_rate,
                           "wav_sha256": hashlib.sha256(audio).hexdigest(), "transcriptions": []}
                    for rate, channels in ((16000, 1), (44100, 2), (48000, 1)):
                        resampled = np.interp(np.arange(round(len(samples) * rate / original_rate)) * original_rate / rate,
                                              np.arange(len(samples)), samples)
                        if channels == 2:
                            resampled = np.column_stack((resampled, resampled))
                        wav = io.BytesIO()
                        sf.write(wav, resampled, rate, format="WAV", subtype="PCM_16")
                        tick = time.monotonic()
                        status, payload = request(base + "/stt", {"audio_base64": base64.b64encode(wav.getvalue()).decode(),
                            "language": "en", "request_id": "live-%d-%d" % (generation, rate), "session_id": "voice-acceptance"})
                        require(status == 200, "Real transcription failed with HTTP %d" % status)
                        response = json.loads(payload)
                        words = response["text"].lower()
                        require(all(word in words for word in ("blue", "lantern", "wooden", "door")),
                                "Real recognizer did not recover the acceptance phrase")
                        require(response["session_id"] == "voice-acceptance", "Session identity was lost")
                        run["transcriptions"].append({"sample_rate": rate, "channels": channels,
                            "text": response["text"], "elapsed_seconds": time.monotonic() - tick})
                    status, _ = request(base + "/stt", {"audio_base64": base64.b64encode(b"invalid WAV").decode()})
                    require(status == 400, "Malformed audio must be rejected")
                    status, payload = request(base + "/health")
                    require(status == 200 and json.loads(payload)["status"] == "ok", "Loaded engines must report readiness")
                    run["malformed_input_rejected"] = True
                    run["final_health"] = json.loads(payload)
                    result["runs"].append(run)
                finally:
                    if process is not None:
                        process.terminate()
                        try:
                            process.wait(timeout=15)
                        except subprocess.TimeoutExpired:
                            process.kill()
                            process.wait(timeout=10)
        result["result"] = "PASSED"
    except Exception as exc:
        result.update({"result": "FAILED", "error_type": type(exc).__name__, "error": str(exc)})
        raise
    finally:
        result["elapsed_seconds"] = time.monotonic() - started
        (args.output / "voice-live-acceptance.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
