# Changelog

## [0.2.0] - 2026-12-29

### Added
- **Dedicated Cloud & Local Provider Architecture:** Native HTTP/SSE adapters for **Gemini**, **Claude**, and **Azure OpenAI** alongside **Ollama** and **OpenAI-compatible** providers; environment-variable credential resolution; model discovery; streaming & non-streaming inference; **Ollama inference phase timings** (`load`, `prompt_eval`, `eval` durations).
- **Constrained Provider Routing & Fallback (`LlmRouterAndFallbackService`):** Task-type, capability (vision/tool calling), quality, latency, and cost constraints with ranked objectives (`Balanced`, `HighestQuality`, `LowestLatency`, `LowestCost`), observed latency tracking, and explicit ranked fallback. Exposed in **Visual Workflow Studio** (`WorkflowNode`), **Provider Manager** (`LlmProviderProfileAsset` route chain persistence), and the shared runtime dispatcher.
- **Advanced RAG & Knowledge Pipeline:**
  - Optional external document parsing (DOCX, HTML, PDF) via authenticated HTTPS/loopback `/ingest/document` service.
  - **OCR Ingestion Pipeline:** `OcrService`, `VisionOcrProviderAdapter`, and scene-owned `OcrProviderRuntimeBinding` for scanned images and PDFs.
  - **External Vector Backends:** Real FAISS, ChromaDB, Qdrant, and pgvector adapters with server-side caller permission policies (`XRAI_VECTOR_ACCESS_POLICY`), metadata filtering before top-k, upsert/delete, reconnection, and isolated pgvector restart/concurrency validation.
  - **Cross-Encoder Reranking & Query Transformation:** Optional pairwise ONNX reranker client, bounded lexical query expansion, model-based query rewriting/decomposition, and context compression preserving citation identity.
  - **Graph & Agentic RAG:** Source-attributed `GraphKnowledgeProvider` (bounded 1–4 hop traversal) and bounded `AgenticRagController`.
  - **Semantic RAG Answer Evaluation (`RagSemanticAnswerEvaluator`):** Embedding similarity scoring, critical-fact verification, source-resolving citation checks, failed-retrieval rejection, and Evaluation Manager integration.
- **Agents, Native Tool Calling & MCP:** Bounded multi-agent orchestration with step/time budgets, supervisor agent with isolated per-agent memory, reusable `AgentTemplateRegistry` integrated into Agent Manager, opt-in bounded **native tool calling** for Ollama/OpenAI-compatible providers, and MCP client/server tool execution.
- **Multimodal Vision & Image Generation:** `UnityCameraVisionCapture` for scene-attached Vision Assistant PlayMode workflows, `HttpVisionProviderClient` with credential/size/endpoint enforcement, spatial grounding label maps, `ImageGenerationProviderRegistry` / `ImageGenerationService`, and `OpenAiImageGenerationProvider` (`gpt-image`).
- **Voice & Audio Intelligence:** Isolated local Faster Whisper STT and Kokoro ONNX TTS services with reproducible provisioning, strict PCM16 WAV validation, VAD, wake-word matching, noise reduction/normalization, interruption handling, push-to-talk lifecycle, amplitude lip-sync driver, and spatial audio blend.
- **17 Management Hub Interfaces & 13 Application Templates:** All 17 named management surfaces unified in `XraiManagementHubWindow`, 13 registered templates in `ApplicationTemplateRegistry` (including `voice_assistant`, `vision_assistant`, `multi_agent_assistant`, `api_connected_assistant`, `event_driven_automation`, and `scene_voice_knowledge_assistant`), Quick Builder `CreateApplicationAssetAtPath` persistence, and `EventTriggerRouter` named runtime trigger subscriptions.
- **Optional XR Interaction Toolkit Adapter (`com.xrai.xrit.toolkit`):** Scene-scoped hover, selection, and grab context integration verified with XRIT `3.0.11` (`10/10` PlayMode integration tests).
- **Security & Production Hardening:** Single-use request-bound human approval tokens (preventing serialized/model self-approval), endpoint allowlists, credential-bearing URL rejection, PII redaction, prompt-injection framing, sliding-window rate limiting, retention policies, and fail-closed release validation provenance (`Tools/release_validation.py`).

### Changed
- Bumped `com.xrai.toolkit.core`, `com.xrai.xrit.toolkit`, and `com.xrai.vrbuilder.toolkit` manifests and inter-package dependencies from `0.1.0` to `0.2.0`.
- Updated `Documentation/CURRENT_ACCEPTANCE.json` and `Documentation/CAPABILITY_EVIDENCE_RECONCILIATION.md` with exact-package evidence mappings and honest external blocker reporting.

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
