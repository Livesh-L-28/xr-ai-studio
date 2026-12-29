"""Optional loopback voice service; install models explicitly before inference."""
import base64
import binascii
import importlib.util
import io
import logging
import os
import threading
import wave
from pathlib import Path
from typing import Optional

from fastapi import FastAPI, HTTPException
from fastapi.responses import Response
from pydantic import BaseModel, Field

MODELS_DIR = Path(os.environ.get("XRAI_VOICE_MODELS_DIR", Path(__file__).resolve().parent / "models"))
KOKORO_MODEL = MODELS_DIR / "kokoro-v1.0.onnx"
KOKORO_VOICES = MODELS_DIR / "voices-v1.0.bin"
MAX_AUDIO_BYTES = 16 * 1024 * 1024
MAX_AUDIO_SECONDS = 120
app = FastAPI(title="XR AI Studio Isolated Voice Services (Faster Whisper + Kokoro)")
log = logging.getLogger(__name__)
_whisper_model = None
_kokoro = None
_whisper_lock = threading.Lock()
_kokoro_lock = threading.Lock()
_stt_slot = threading.BoundedSemaphore(1)
_tts_slot = threading.BoundedSemaphore(1)


def get_whisper():
    global _whisper_model
    with _whisper_lock:
        if _whisper_model is None:
            from faster_whisper import WhisperModel
            # Avoid a network download or a partially provisioned model during a request.
            model = os.environ.get("XRAI_WHISPER_MODEL", "tiny.en")
            _whisper_model = WhisperModel(model, device="cpu", compute_type="int8", local_files_only=True)
        return _whisper_model


def ensure_kokoro_assets():
    if not KOKORO_MODEL.is_file() or not KOKORO_VOICES.is_file():
        raise RuntimeError("Provision Kokoro model and voice assets before starting inference.")


def get_kokoro():
    global _kokoro
    with _kokoro_lock:
        if _kokoro is None:
            from kokoro_onnx import Kokoro
            ensure_kokoro_assets()
            _kokoro = Kokoro(str(KOKORO_MODEL), str(KOKORO_VOICES))
        return _kokoro


class SttRequest(BaseModel):
    request_id: Optional[str] = Field(default=None, max_length=256)
    session_id: Optional[str] = Field(default=None, max_length=256)
    language: Optional[str] = Field(default="en", max_length=32)
    audio_base64: str = Field(min_length=1, max_length=((MAX_AUDIO_BYTES + 2) // 3) * 4)


class TtsRequest(BaseModel):
    request_id: Optional[str] = Field(default=None, max_length=256)
    session_id: Optional[str] = Field(default=None, max_length=256)
    text: str = Field(min_length=1, max_length=5000)
    voice: Optional[str] = Field(default="af_heart", max_length=64)
    language: Optional[str] = Field(default="en", max_length=32)
    speed: Optional[float] = Field(default=1.0, ge=0.5, le=2.0, allow_inf_nan=False)


def validated_wav(encoded):
    try:
        raw = base64.b64decode(encoded, validate=True)
    except (ValueError, binascii.Error):
        raise HTTPException(400, "Audio must be strict base64-encoded PCM WAV.") from None
    if len(raw) > MAX_AUDIO_BYTES:
        raise HTTPException(413, "Audio payload exceeds the 16 MiB limit.")
    try:
        with wave.open(io.BytesIO(raw), "rb") as wav:
            rate, frames = wav.getframerate(), wav.getnframes()
            channels, width = wav.getnchannels(), wav.getsampwidth()
            if not 8000 <= rate <= 192000 or channels not in (1, 2) or width not in (1, 2, 3, 4):
                raise ValueError()
            if frames <= 0 or frames / rate > MAX_AUDIO_SECONDS:
                raise ValueError()
            if len(wav.readframes(frames)) != frames * channels * width:
                raise ValueError()
    except (wave.Error, EOFError, ValueError, OSError):
        raise HTTPException(400, "Audio must be a complete mono/stereo PCM WAV, 8–192 kHz, at most 120 seconds.") from None
    return raw


@app.get("/health")
def health():
    stt_available = importlib.util.find_spec("faster_whisper") is not None
    tts_available = importlib.util.find_spec("kokoro_onnx") is not None
    assets_present = KOKORO_MODEL.is_file() and KOKORO_VOICES.is_file()
    return {
        "status": "ok" if _whisper_model is not None and _kokoro is not None else "not_ready",
        "service": "xrai-voice",
        "stt": "faster-whisper:" + os.environ.get("XRAI_WHISPER_MODEL", "tiny.en"),
        "tts": "kokoro-onnx:v1.0",
        "stt_dependency_available": stt_available,
        "tts_dependency_available": tts_available,
        "stt_loaded": _whisper_model is not None,
        "tts_loaded": _kokoro is not None,
        "tts_assets_present": assets_present,
    }


@app.post("/stt")
def stt(req: SttRequest):
    raw = validated_wav(req.audio_base64)
    if not _stt_slot.acquire(blocking=False):
        raise HTTPException(429, "Speech recognition is busy; retry after the current request.")
    try:
        model = get_whisper()
        lang = (req.language or "en").split("-")[0]
        # Whisper's ndarray interface assumes 16 kHz. Its file decoder downmixes and
        # resamples from the actual WAV header; preserve that metadata here.
        segments, info = model.transcribe(io.BytesIO(raw), language=lang, beam_size=1)
        text = " ".join(seg.text.strip() for seg in segments).strip()
        return {"text": text, "language": info.language, "request_id": req.request_id, "session_id": req.session_id}
    except Exception as exc:
        log.warning("Speech recognition failed (%s).", type(exc).__name__)
        raise HTTPException(503, "Speech recognition unavailable. Verify the local model and dependencies.") from None
    finally:
        _stt_slot.release()


@app.post("/tts")
def tts(req: TtsRequest):
    if not req.text.strip():
        raise HTTPException(400, "Text must contain speech content.")
    if not _tts_slot.acquire(blocking=False):
        raise HTTPException(429, "Speech synthesis is busy; retry after the current request.")
    try:
        import numpy as np
        import soundfile as sf
        kokoro = get_kokoro()
        voice = req.voice if req.voice and req.voice != "default" else "af_heart"
        speed = req.speed if req.speed is not None else 1.0
        lang = "en-us" if not req.language or req.language.startswith("en") else req.language
        samples, sample_rate = kokoro.create(req.text, voice=voice, speed=speed, lang=lang)
        samples = np.asarray(samples)
        if samples.ndim != 1 or not samples.size or not np.isfinite(samples).all() or not 8000 <= sample_rate <= 192000:
            raise ValueError("Invalid synthesis output")
        if samples.size / sample_rate > MAX_AUDIO_SECONDS * 4:
            raise ValueError("Synthesis output exceeds limit")
        buf = io.BytesIO()
        sf.write(buf, samples, sample_rate, format="WAV", subtype="PCM_16")
        return Response(content=buf.getvalue(), media_type="audio/wav")
    except Exception as exc:
        log.warning("Speech synthesis failed (%s).", type(exc).__name__)
        raise HTTPException(503, "Speech synthesis unavailable. Verify the local model, voice assets and dependencies.") from None
    finally:
        _tts_slot.release()


if __name__ == "__main__":
    import uvicorn
    uvicorn.run(app, host="127.0.0.1", port=int(os.environ.get("XRAI_VOICE_PORT", "8781")))
