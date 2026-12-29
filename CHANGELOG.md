# Changelog

## Local acceptance hardening — 2026-12-26 (unreleased, mandatory gates pending)

- Added real vector metadata filtering, document/collection deletion and Unity controls; corrected Windows Chroma/Qdrant cleanup.
- Added generic real MCP processing tools, bounded document/image validation and processing concurrency/restart evidence.
- Fixed Unity profile/component serialization, packaged prefab generation, persistent scene knowledge, retrieval/abstention and default-session isolation.
- Enforced multi-agent step/deadline/cancellation limits; added portable service lifecycle configuration and voice WAV validation/resampling handling.
- Added reproducible UPM archive/clean-project validation tools, current evidence and a complete unfinished requirement queue. This checkpoint is not a production release.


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
