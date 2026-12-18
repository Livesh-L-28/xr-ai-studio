# Known Limitations (v0.1.0 — Developer Preview)

- **Developer Preview:** `v0.1.0` is a Developer Preview release and is not certified for production deployment.
- **Unity Version Scope:** Verified on **Unity 6000.3.5f2**. Other Unity 6 or older Unity 2022/2023 versions have not been comprehensively verified.
- **Interactive GUI Acceptance:** Automated EditMode tests verify `VisualElement` construction, all 11 Management Hub tabs, component Inspectors, and 12 UI prefabs, but interactive visual GUI acceptance and screenshots in a live desktop Editor session remain incomplete.
- **Meta Quest / Android Hardware:** Earlier Android ARM64 IL2CPP compilation succeeded (`28.17 MB` packaged APK), which does **not** establish physical Meta Quest compatibility. On-device ADB deployment and runtime execution have not been verified.
- **Voice Hardware & Latency:** Physical microphone capture and audible speaker playback remain incomplete/blocked in headless test environments. Live speech inference was verified separately using Kokoro-synthesized WAV input (`Faster Whisper tiny.en -> Ollama qwen3:4b -> Kokoro ONNX v1.0`), taking approximately **59 seconds** end-to-end on CPU; latency depends heavily on hardware and model choice.
- **Provider Capabilities:** Cloud LLM keys (OpenAI, Anthropic, Gemini, Groq) were not exercised live in release verification; structured JSON enforcement varies by provider.
- **PDF Ingestion:** Scanned or compressed PDFs require registering a custom `IExternalDocumentParser`.
- **VR Builder Integration:** Optional `com.xrai.vrbuilder.toolkit` requires MindPort `co.mindport.vrbuilder.core` `5.9.0` and `co.mindport.processengine` `1.0.0` (not redistributed in this repository).
