# XR AI Studio

A reusable visual AI workflow toolkit for Unity and XR applications.

> **Release:** `v0.1.0 â€” Developer Preview` (Apache-2.0)  
> **Tested Unity Version:** `Unity 6000.3.5f2`  
> XR AI Studio is an independent open-source project and is not officially endorsed by Unity Technologies or MindPort.

## Why XR AI Studio?
Traditional Unity AI integrations hardcode LLM prompts, HTTP calls, RAG retrieval, and action callbacks into scene-specific scripts. XR AI Studio separates reusable AI infrastructure from scene logic through:
- **Visual Drag-and-Drop Workflow Canvas** (`Tools > XR AI Toolkit > XR AI Studio`) with typed ports and live Playground execution
- **Reusable ScriptableObject Profiles** (`XraiConfigResolver`: `DeploymentOverride > NodeOverride > AssignedProfile > ComponentDefault`)
- **Central 11-Tool Management Hub** (`Tools > XR AI Toolkit > Management Hub`)
- **Standalone Core Package** (`com.xrai.toolkit.core`) with **zero mandatory VR Builder dependency**, plus optional VR Builder `5.9.0` adapter (`com.xrai.vrbuilder.toolkit`)

## Architecture

```mermaid
flowchart LR
  Input["Text Input / Microphone + STT / Input Router"] --> Context["RAG + Scene Context + Memory + System Prompt"]
  Context --> LLM["LLM Provider (Ollama / OpenAI-Compatible / REST / Mock)"]
  LLM --> Guard["Structured Schema Validation + Approved Action Registry"]
  Guard --> Output["Chat Output / Highlight / TTS + Audio Output / VR Procedure"]
```

## Core Capabilities
1. **LLM Integration:** Streaming and non-streaming inference via `OllamaLlmProvider`, `OpenAiCompatibleLlmProvider`, `RestAiAssistantProvider`, and `MockAiAssistantProvider`, with reasoning-tag filtering (`ThinkingTagStreamFilter`) and `think: false` support.
2. **RAG & Knowledge Management:** `DocumentIngestionService` (`FixedSize`, `Sentence`, `Paragraph` chunking) with Lexical, Semantic (`all-minilm:22m`), and Hybrid retrieval.
3. **Scene-Aware AI:** `ContextManager` + `AiSceneObserverComponent` capturing bound GameObject state into untrusted context blocks.
4. **Conversation Memory:** Per-node isolated `SessionMemoryStore` and `PersistentMemoryStore` with token-budget enforcement and post-response commit.
5. **Reusable Configuration Profiles:** Create, assign, duplicate, save node settings as profile, override, reset, and preview effective resolved settings across assets and builds.
6. **Structured Response Validation:** `StructuredSchemaAsset` + `SchemaValidatorEngine` gating downstream actions.
7. **Approved Unity Actions:** Allowlisted `AiActionRegistry` with single-execution-per-request locking and optional human confirmation.
8. **Speech Recognition & Synthesis:** `AiMicrophoneRecorder`, `RestSpeechToTextProvider` (tested with isolated Faster Whisper), `RestTextToSpeechProvider` (tested with isolated Kokoro ONNX), and `AiVoiceOutputComponent`.
9. **12 Runtime UI Prefabs:** Pre-styled UI prefabs generated via `Tools > XR AI Toolkit > Rebuild 12 UI Prefabs`.
10. **Optional VR Builder Integration:** `com.xrai.vrbuilder.toolkit` adapter for VR Builder `5.9.0` + Process Engine `1.0.0`.

## Installation (Unity Package Manager)
1. Open Unity `6000.3.5f2` â†’ **Window > Package Manager > + > Add package from git URL...**
2. Install Core package (no VR Builder required):
   ```
   https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.toolkit.core#v0.1.0
   ```
3. *(Optional)* Install VR Builder adapter (requires VR Builder `5.9.0` & Process Engine `1.0.0`):
   ```
   https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.vrbuilder.toolkit#v0.1.0
   ```

## Quickstart
See [Documentation/QUICKSTART.md](Documentation/QUICKSTART.md) for step-by-step instructions to build your first AI Chatbot, Knowledge Assistant, Scene-Aware Assistant, Memory Assistant, Voice Assistant, and Structured Action workflow.

## Automated Verification Evidence (`v0.1.0`)
- **UnityProject EditMode:** 40/40 passed (`Rel_EditMode_Results.xml`) (covering core runtime, config precedence, schemas, inspectors, Management Hub, 12 UI prefabs, and assembly isolation)
- **UnityProject PlayMode:** `7/7` passed (`PLAYMODE_EXIT=0` in `Out_PlayMode_Results.xml`)
- **Fresh Core UPM Install (Zero VR Builder):** 40/40 passed (`Rel_FreshCore_Results.xml`)
- **Windows64 Standalone Build:** Succeeded (`Errors=0`, `Out_Win64_Build.log`)
- **Android ARM64 IL2CPP Build:** Earlier build succeeded (`Errors=0`, `28.17 MB` packaged APK; see [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md))
- **Live AI & Voice Inference:** Verified with local Ollama `qwen3:4b`, `all-minilm:22m`, Faster Whisper `tiny.en`, and Kokoro ONNX `v1.0`

## Security, Limitations & Contributing
- [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md) â€” Supported scope, deferred interactive GUI & Quest hardware checks
- [SECURITY.md](SECURITY.md) â€” Secret handling and reporting vulnerabilities
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) â€” Third-party package notices
- [CONTRIBUTING.md](CONTRIBUTING.md) â€” Contribution guidelines

