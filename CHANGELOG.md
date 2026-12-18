# Changelog

## [0.1.0] - 2026-12-18 (Developer Preview)
### Added
- Component-first drag-and-drop visual AI workflow editor (`Tools > XR AI Toolkit > XR AI Studio`).
- Standalone `com.xrai.toolkit.core` package with zero mandatory VR Builder dependency.
- Optional `com.xrai.vrbuilder.toolkit` adapter for VR Builder `5.9.0` and Process Engine `1.0.0`.
- Central 11-tool **Management Hub** (`Tools > XR AI Toolkit > Management Hub`).
- Reusable `ScriptableObject` configuration profiles with deterministic override resolution (`XraiConfigResolver`), GUID persistence, and runtime asset bundling (`WorkflowAsset`).
- `StructuredSchemaAsset` + `SchemaValidatorEngine` for JSON schema validation before `AiActionRegistry` execution.
- Isolated Faster Whisper STT & Kokoro ONNX TTS microservice (`Services/VoiceServices/voice_server.py`).
- 12 pre-styled runtime UI prefabs and 3 sample scenes (Equipment, Printer, NPC).
