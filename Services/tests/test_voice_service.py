"""API unit tests with explicit model doubles; no live inference claims."""
import base64
import io
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
import wave
from types import SimpleNamespace
from unittest.mock import patch

from fastapi.testclient import TestClient
from Services.VoiceServices import voice_server as voice
from Services.VoiceServices import setup_voice as setup


def wav_bytes(rate=48000, channels=2, duration=0.1):
    buf = io.BytesIO()
    with wave.open(buf, "wb") as wav:
        wav.setnchannels(channels)
        wav.setsampwidth(2)
        wav.setframerate(rate)
        wav.writeframes(b"\0\0" * int(rate * duration) * channels)
    return buf.getvalue()


class VoiceServiceTests(unittest.TestCase):
    def setUp(self):
        self.client = TestClient(voice.app)

    def test_header_and_rate_preserved_for_whisper_file_decoder(self):
        for rate in (8000, 16000, 44100, 48000):
            raw = wav_bytes(rate)
            captured = []
            def transcribe(audio, **kwargs):
                self.assertIsInstance(audio, io.BytesIO)
                captured.append(audio.getvalue())
                return iter([SimpleNamespace(text=" decoded ")]), SimpleNamespace(language="en")
            with patch.object(voice, "get_whisper", return_value=SimpleNamespace(transcribe=transcribe)):
                response = self.client.post("/stt", json={"audio_base64": base64.b64encode(raw).decode(), "request_id": "r", "session_id": "s"})
            self.assertEqual(response.status_code, 200, response.text)
            self.assertEqual(captured, [raw])
            self.assertEqual(response.json(), {"text": "decoded", "language": "en", "request_id": "r", "session_id": "s"})

    def test_rejects_malformed_and_truncated_audio_before_model_load(self):
        for raw in (b"not a wave", wav_bytes()[:-8]):
            with patch.object(voice, "get_whisper") as getter:
                response = self.client.post("/stt", json={"audio_base64": base64.b64encode(raw).decode()})
            self.assertEqual(response.status_code, 400)
            getter.assert_not_called()
        self.assertEqual(self.client.post("/stt", json={"audio_base64": "!!!"}).status_code, 400)

    def test_rejects_invalid_rate_and_duration(self):
        for raw in (wav_bytes(4000), wav_bytes(8000, 1, 121)):
            self.assertEqual(self.client.post("/stt", json={"audio_base64": base64.b64encode(raw).decode()}).status_code, 400)

    def test_backend_failure_is_redacted_and_slot_recovers(self):
        body = {"audio_base64": base64.b64encode(wav_bytes()).decode()}
        with patch.object(voice, "get_whisper", side_effect=RuntimeError("secret=C:/private/token")):
            for _ in range(2):
                response = self.client.post("/stt", json=body)
                self.assertEqual(response.status_code, 503)
                self.assertNotIn("secret", response.text)
                self.assertNotIn("private", response.text)

    def test_busy_model_returns_retryable_status(self):
        voice._stt_slot.acquire()
        try:
            response = self.client.post("/stt", json={"audio_base64": base64.b64encode(wav_bytes()).decode()})
            self.assertEqual(response.status_code, 429)
        finally:
            voice._stt_slot.release()

    def test_health_does_not_claim_unloaded_models_ready(self):
        with patch.object(voice, "_whisper_model", None), patch.object(voice, "_kokoro", None):
            result = self.client.get("/health").json()
        self.assertEqual(result["status"], "not_ready")
        self.assertFalse(result["stt_loaded"])
        self.assertFalse(result["tts_loaded"])

    def test_tts_validates_text_and_speed_before_model_load(self):
        self.assertEqual(self.client.post("/tts", json={"text": " "}).status_code, 400)
        for speed in (0, -1, 3):
            self.assertEqual(self.client.post("/tts", json={"text": "hello", "speed": speed}).status_code, 422)


class VoiceProvisioningTests(unittest.TestCase):
    def test_lock_must_preserve_direct_versions_before_environment_mutation(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(setup, "ensure_environment") as ensure:
            root = Path(directory)
            manifest = root / "manifest.json"
            manifest.write_text(json.dumps({"dependencies": ["demo-package==1.0"]}), encoding="utf-8")
            lock = root / "lock.txt"
            for content in ("demo-package>=1.0", "demo-package==2.0", "--index-url https://example.invalid"):
                lock.write_text(content, encoding="utf-8")
                with self.assertRaises(ValueError):
                    setup.main(["--env", str(root / "env"), "--manifest", str(manifest), "--requirements-lock", str(lock)])
            ensure.assert_not_called()

    def test_environment_refuses_existing_unowned_directory(self):
        with tempfile.TemporaryDirectory() as directory:
            target = Path(directory)
            (target / "keep.txt").write_text("existing environment", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "unowned"):
                setup.ensure_environment(target)
            self.assertEqual((target / "keep.txt").read_text(), "existing environment")

    def test_download_rejects_escape_and_insecure_source_before_network(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(setup.urllib.request, "urlopen") as opener:
            for path in ("../outside.bin", str(Path(directory).parent / "outside.bin")):
                with self.assertRaises(ValueError):
                    setup.download_asset({"path": path, "url": "https://example.invalid/model"}, directory)
            with self.assertRaises(ValueError):
                setup.download_asset({"path": "model.bin", "url": "http://example.invalid/model"}, directory)
            opener.assert_not_called()

    def test_corrupt_download_never_becomes_model_and_partial_is_cleaned(self):
        with tempfile.TemporaryDirectory() as directory:
            response = io.BytesIO(b"corrupted")
            response.headers = {"Content-Length": "9"}
            with patch.object(setup.urllib.request, "urlopen", return_value=response):
                with self.assertRaisesRegex(ValueError, "SHA256"):
                    setup.download_asset({"path": "model.bin", "url": "https://example.invalid/model", "sha256": "0" * 64}, directory)
            self.assertEqual(list(Path(directory).iterdir()), [])

    def test_existing_model_is_checked_and_never_overwritten(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(setup.urllib.request, "urlopen") as opener:
            target = Path(directory) / "model.bin"
            target.write_bytes(b"known-model")
            asset = {"path": "model.bin", "url": "https://example.invalid/model"}
            with self.assertRaisesRegex(ValueError, "provenance"):
                setup.download_asset(asset, directory)
            digest = hashlib.sha256(target.read_bytes()).hexdigest()
            reused = setup.download_asset(asset, directory, {"observed_sha256": digest})
            self.assertEqual(reused["observed_sha256"], digest)
            with self.assertRaisesRegex(ValueError, "differs"):
                setup.download_asset(asset, directory, {"observed_sha256": "0" * 64})
            self.assertEqual(target.read_bytes(), b"known-model")
            opener.assert_not_called()

    def test_successful_download_records_hash_and_resumes(self):
        with tempfile.TemporaryDirectory() as directory:
            payload = b"real-download-contract"
            response = io.BytesIO(payload)
            response.headers = {"Content-Length": str(len(payload))}
            asset = {"path": "engine/model.bin", "url": "https://example.invalid/model", "sha256": hashlib.sha256(payload).hexdigest()}
            manifest = {"models": [{"files": [asset]}]}
            with patch.object(setup.urllib.request, "urlopen", return_value=response) as opener:
                setup.install_models(manifest, directory)
                setup.install_models(manifest, directory)
            self.assertEqual(opener.call_count, 1)
            record = json.loads((Path(directory) / "download-record.json").read_text())
            self.assertEqual(record["files"][0]["verification"], "upstream_sha256")


if __name__ == "__main__":
    unittest.main()
