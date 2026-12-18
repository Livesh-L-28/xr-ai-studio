# XR AI Toolkit for VR Builder (`com.xrai.vrbuilder.toolkit`)

**Independent Community Extension** — This package is an independent open-source extension for MindPort's VR Builder (`co.mindport.vrbuilder.core` `v5.9.0` + `co.mindport.processengine` `v1.0.0`) on Unity `6000.3.5f2`. It is not affiliated with, maintained by, or endorsed by MindPort GmbH.

## Capabilities
- Provider-independent AI contracts (`IAiAssistantProvider`, `AiQueryRequest`, `AiQueryResponse`, `AiResponseValidator`)
- Non-blocking `RestAiAssistantProvider` (`UnityWebRequest`) and deterministic `MockAiAssistantProvider`
- Grounded RAG contracts (`IKnowledgeProvider`, `InMemoryKnowledgeProvider`, `KnowledgeCitationValidator`)
- Deterministic XR Context Engineering (`ContextManager`, `ContextBuilder`, `SemanticSceneObject`)
- Action Guardrails, SOP Preconditions, and JSON/CSV Evaluation (`EvaluationRunner`, `ActionGuardrailValidator`)
- Optional Voice contracts (`ISpeechToTextProvider`, `ITextToSpeechProvider`, `SpeakAiResponseBehavior`), bounded `SessionMemoryStore`, and redacted `ToolkitDiagnosticRegistry`

## Current Limitations (v0.1.0 Developer Preview)
- Live microphone capture (`ISpeechToTextProvider`) and physical audio hardware playback (`SpeakAiResponseBehavior`) require interactive hardware and are pending manual verification.
- Interactive VR Builder Process Editor GUI and `XrAiToolkitWindow` visual checks are pending interactive Editor verification.
- Quest 3 deployment and IL2CPP builds have not been tested; Windows64 Mono standalone build and Editor batchmode execution are verified.

See `Documentation~/` for full guides (`INSTALLATION.md`, `QUICKSTART.md`, `ARCHITECTURE.md`, `PROVIDER_CONTRACT.md`, `VRBUILDER_INTEGRATION.md`, `CONTEXT_ENGINEERING.md`, `EVALUATION_GUIDE.md`, `SAMPLE_GUIDE.md`, `COMPATIBILITY.md`, `KNOWN_LIMITATIONS.md`).
