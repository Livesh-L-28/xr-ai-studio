import base64
import io
import os
import urllib.request
from pathlib import Path
from typing import Optional

import numpy as np
import soundfile as sf
from fastapi import FastAPI, HTTPException
from fastapi.responses import Response
from pydantic import BaseModel

MODELS_DIR = Path(__file__).resolve().parent / "models"
MODELS_DIR.mkdir(parents=True, exist_ok=True)

KOKORO_MODEL = MODELS_DIR / "kokoro-v1.0.onnx"
KOKORO_VOICES = MODELS_DIR / "voices-v1.0.bin"

app = FastAPI(title="XR AI Studio Isolated Voice Services (Faster Whisper + Kokoro)")

_whisper_model = None
_kokoro = None


def get_whisper():
    global _whisper_model
    if _whisper_model is None:
        from faster_whisper import WhisperModel
        _whisper_model = WhisperModel("tiny.en", device="cpu", compute_type="int8")
    return _whisper_model


def ensure_kokoro_assets():
    if not KOKORO_MODEL.exists():
        urllib.request.urlretrieve(
            "https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.0/kokoro-v1.0.onnx",
            str(KOKORO_MODEL),
        )
    if not KOKORO_VOICES.exists():
        urllib.request.urlretrieve(
            "https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.0/voices-v1.0.bin",
            str(KOKORO_VOICES),
        )


def get_kokoro():
    global _kokoro
    if _kokoro is None:
        from kokoro_onnx import Kokoro
        ensure_kokoro_assets()
        _kokoro = Kokoro(str(KOKORO_MODEL), str(KOKORO_VOICES))
    return _kokoro


class SttRequest(BaseModel):
    request_id: Optional[str] = None
    session_id: Optional[str] = None
    language: Optional[str] = "en"
    audio_base64: str


class TtsRequest(BaseModel):
    request_id: Optional[str] = None
    session_id: Optional[str] = None
    text: str
    voice: Optional[str] = "af_heart"
    language: Optional[str] = "en"
    speed: Optional[float] = 1.0


@app.get("/health")
def health():
    return {"status": "ok", "stt": "faster-whisper:tiny.en", "tts": "kokoro-onnx:v1.0"}


@app.post("/stt")
def stt(req: SttRequest):
    try:
        wav_bytes = base64.b64decode(req.audio_base64)
        audio, sr = sf.read(io.BytesIO(wav_bytes), dtype="float32")
        if audio.ndim > 1:
            audio = np.mean(audio, axis=1)
        model = get_whisper()
        lang = (req.language or "en").split("-")[0]
        segments, info = model.transcribe(audio, language=lang, beam_size=1)
        text = " ".join(seg.text.strip() for seg in segments).strip()
        return {"text": text, "language": info.language, "request_id": req.request_id, "session_id": req.session_id}
    except Exception as exc:
        raise HTTPException(status_code=500, detail=str(exc))


@app.post("/tts")
def tts(req: TtsRequest):
    try:
        kokoro = get_kokoro()
        voice = req.voice if req.voice and req.voice != "default" else "af_heart"
        speed = float(req.speed or 1.0)
        lang = "en-us" if not req.language or req.language.startswith("en") else req.language
        samples, sample_rate = kokoro.create(req.text, voice=voice, speed=speed, lang=lang)
        buf = io.BytesIO()
        sf.write(buf, samples, sample_rate, format="WAV", subtype="PCM_16")
        return Response(content=buf.getvalue(), media_type="audio/wav")
    except Exception as exc:
        raise HTTPException(status_code=500, detail=str(exc))


if __name__ == "__main__":
    import uvicorn
    port = int(os.environ.get("XRAI_VOICE_PORT", "8781"))
    uvicorn.run(app, host="127.0.0.1", port=port)
