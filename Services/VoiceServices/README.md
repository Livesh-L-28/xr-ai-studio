# Optional local voice service

The Unity core does not require Python, Faster Whisper or Kokoro. Use the explicit setup utility to provision a separate environment and model directory. It refuses to modify existing unowned environments or overwrite unknown model files. Interrupted downloads are cleaned up, and completed downloads are checksummed and recorded for safe resume. Do not infer model readiness from a running HTTP server.

```powershell
python Services/VoiceServices/setup_voice.py --env .local-voice-env --install-models --models-dir .local-voice-models
$env:XRAI_VOICE_MODELS_DIR = (Resolve-Path .local-voice-models).Path
$env:XRAI_WHISPER_MODEL = (Resolve-Path .local-voice-models/faster-whisper-tiny.en).Path
& .local-voice-env/Scripts/python.exe -m uvicorn Services.VoiceServices.voice_server:app --host 127.0.0.1 --port 8781
```

`voice-models.json` pins direct dependencies, model revisions and source/license references. Setup writes `requirements-resolved.txt` and `voice-configuration.json` inside its environment, and `download-record.json` inside the model directory. The Whisper model binary has a pinned upstream SHA256. Kokoro release assets currently have observed download hashes only; these detect later corruption but do not establish upstream authenticity. Review upstream voice notices before redistributing assets. Environments and model weights must remain outside distributable packages. `--install-models` explicitly enables downloads; normal HTTP requests never download models.

For the tested Windows x64/Python 3.11 environment, add `--requirements-lock Services/VoiceServices/requirements.windows-py311.lock.txt` to pin resolved transitive versions. This records package versions rather than wheel hashes; validate other platforms independently. Setup records detected CPU compute types and available ONNX providers without claiming that a listed GPU provider has passed inference acceptance.

Models are provisioned explicitly. `XRAI_WHISPER_MODEL` selects a local Faster Whisper model path or an already cached identifier (default `tiny.en`, CPU int8, local files only). Set `XRAI_VOICE_MODELS_DIR` to an authorized asset directory containing `kokoro-v1.0.onnx` and `voices-v1.0.bin`. Model weights and voices are not bundled or automatically downloaded during requests. Review the selected model/voice licenses before distribution.

Start from the repository root using the selected environment:

```powershell
python -m uvicorn Services.VoiceServices.voice_server:app --host 127.0.0.1 --port 8781
```

`POST /stt` accepts base64 PCM WAV (mono/stereo, 8–192 kHz, at most 16 MiB/120 seconds). Encoded WAV is passed to Whisper's file decoder so resampling/downmixing uses the actual header; arbitrary-rate samples are never mislabeled as 16 kHz. `/tts` accepts bounded text and speed from 0.5 through 2.0 and returns PCM WAV. Each inference engine allows one simultaneous request; busy requests return 429 and unavailable inference returns a redacted 503. Error paths release their inference slots.

`GET /health` distinguishes dependency availability, model loading and Kokoro asset presence. `status: not_ready` means one or both models are not loaded. The Unity service manager can manage that process while clearly reporting that inference is not ready. Calling valid STT/TTS requests after provisioning triggers synchronized lazy loading.

Unit tests use explicit model doubles and real WAV validation. They verify sample-rate header preservation, malformed/truncated input, busy/failure recovery and honest readiness. Provisioning tests exercise environment protection, download checksums, path containment and safe resume. Those tests do not establish real model inference.

Run the separate real-model check after provisioning:

```powershell
& .local-voice-env/Scripts/python.exe Services/VoiceServices/live_voice_acceptance.py --models-dir .local-voice-models --whisper-model .local-voice-models/faster-whisper-tiny.en --output ReleaseValidation/current/evidence/voice
```

This starts and stops only its own loopback service, synthesizes an original spoken phrase, recognizes the speech at 16/44.1/48 kHz including stereo, rejects malformed input, checks readiness and repeats after a process restart. It writes measured times, original generated WAVs and JSON evidence. It performs no downloads and fails if the recognizer does not recover the phrase. It tests CPU inference and HTTP behavior; microphone, speaker, perceptual quality, multilingual, GPU, Unity end-to-end and sustained workload acceptance remain separate gates. Keep this service on loopback or behind a separately authenticated gateway; this endpoint does not implement multi-user authorization or remote transport security.
