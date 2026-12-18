# XR AI Studio — Isolated Local Voice Services

Local HTTP Speech-to-Text (**Faster Whisper**) and Text-to-Speech (**Kokoro ONNX**) microservice matching XR AI Studio's `RestSpeechToTextProvider` and `RestTextToSpeechProvider` contracts.

## Requirements
- Python **3.11** (tested with `3.11`)
- CPU or GPU environment (default config uses `faster-whisper` `tiny.en` `int8` on CPU and `kokoro-onnx` `v1.0`)

## Setup
```powershell
cd Services/VoiceServices
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
```

## Model Downloads & Licensing
On first `/stt` or `/tts` request (or pre-downloaded into `Services/VoiceServices/models/`):
- **Faster Whisper (`tiny.en`)**: downloaded via `faster-whisper` / Hugging Face Hub (MIT-licensed model/code; verify model card terms for your use case).
- **Kokoro ONNX (`kokoro-v1.0.onnx`, `voices-v1.0.bin`)**: downloaded from `kokoro-onnx` GitHub releases (`v1.0`, Apache-2.0 licensed weights/code; verify upstream terms before redistribution).
Model weights are intentionally excluded from Git via `.gitignore`.

## Launch Server
```powershell
.\.venv\Scripts\python.exe voice_server.py
```
Default port is `8781` (override via `XRAI_VOICE_PORT` environment variable).

## Endpoints
- `GET /health` — Readiness check (`{"status":"ok", ...}`)
- `POST /stt` — Accepts JSON `{ "request_id", "session_id", "language", "audio_base64" }` (base64 PCM16 WAV) and returns `{ "text": "..." }`
- `POST /tts` — Accepts JSON `{ "request_id", "session_id", "text", "voice", "language", "speed" }` and returns `audio/wav` bytes

## Unity Configuration
1. Open **Tools > XR AI Toolkit > Management Hub > 8. Voice Configuration** (or select a **Speech to Text** / **Text to Speech** node in **XR AI Studio**).
2. Set STT Endpoint URL to `http://127.0.0.1:8781/stt`.
3. Set TTS Endpoint URL to `http://127.0.0.1:8781/tts` and Voice ID to `af_heart`.
4. Click **Test STT Endpoint** / **Test TTS Synthesis** to verify connectivity.

## Troubleshooting
- **First request times out:** The first `/tts` or `/stt` call downloads `kokoro-v1.0.onnx` (~325 MB), `voices-v1.0.bin` (~28 MB), and Whisper `tiny.en`. Pre-warm once via `Invoke-RestMethod` or curl before running Unity tests.
- **Quest / Android devices:** `127.0.0.1` refers to the headset itself, not your host PC. Use your LAN IP (`http://<HOST_LAN_IP>:8781/...`) and review **Workflow Doctor** warnings.
