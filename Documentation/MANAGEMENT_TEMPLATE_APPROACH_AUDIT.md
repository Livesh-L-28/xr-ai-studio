# Management, template and development approach audit

Authority: `FRAMEWORK_ACCEPTANCE_SPECIFICATION.md`, reconciled from the user's explicit seventeen-interface/four-approach baseline. This is an implementation map, not a functional acceptance certificate. New manager operations need affected Unity tests and real configured provider execution. Mock/protocol cases are supplementary. No interface is marked fully verified by counting tabs.

## Seventeen shared management interfaces

All surfaces share `XraiManagementHubWindow`; their implementation reuses existing framework operations. `XraiManagementHubWindow.Advanced.cs` adds the missing manager operations without creating duplicate windows. Legacy enum members remain for serialized compatibility; the navigation labels follow the authoritative names.

| ID | Interface / existing surface | Actual connected operations | Remaining functional acceptance and software gaps |
|---|---|---|---|
| M01 | AI Model Manager / AiModels | Select saved provider/model profile; actual authenticated discovery; actual inference through runtime adapter; inspect response/error; shared usage record | Execute supported models after profile reload; install/remove/model compatibility and complete discovery pagination remain incomplete |
| M02 | Provider Manager / AiProviders | Create/edit/duplicate persisted LLM and embedding profiles; actual discovery, cancellation; inference through M01 using the same profile | Routing/fallback configuration persistence is not yet exposed as a complete manager operation; cloud live accounts remain unavailable |
| M03 | Knowledge Base & RAG / KnowledgeBases | Source/parser/chunking/embedding/vector settings saved in profile; configured retrieval through WorkflowRunner; actual external indexing; inspect evidence/status | Document versioning/atomic replacement, complete delete/reindex controls, caller permission policy, reranker/model configuration and service restart acceptance remain |
| M04 | Agent Manager / Agents | Saved roles/provider profiles and budgets; real sequential MultiAgentOrchestrator execution; step output/traces/failures; cancellation | Supervisor configuration, agent-specific memory management, tool budgets and real multi-agent provider acceptance remain |
| M05 | Tools & MCP / ToolsAndMcp | Actual host registry, persisted explicit allowlist, per-call human dialog, dry-run/execute, permission revocation and audit display | Full REST/DB/MCP registration/discovery configuration remains SDK based; complete persisted transport profiles and live acceptance remain |
| M06 | Scene & XR Context / SceneContext | Saved scene profiles, actual ContextManager capture; direct scene component inspectors and optional adapter context | Complete binding authoring/lifecycle acceptance across supported adapters and physical XR devices remains |
| M07 | Memory Manager / Memory | Inspect/export/redact/delete actual session or persistent store; corruption-preserving failure handling | Editing existing turns, semantic/episodic/user-profile management and summaries/budget configuration remain incomplete |
| M08 | Voice & Audio / VoiceConfig | Saved STT/TTS/voice profiles, actual microphone enumeration and endpoint checks; direct runtime audio components | Complete streaming/VAD/wake-word/interruption management, device lifecycle and physical microphone/speaker acceptance remain |
| M09 | Vision & Multimodal / VisionAndMultimodal | Saved provider/task/confidence/timeout profile; actual selected PNG/JPEG inference through HttpVisionProviderClient; inspect detections/OCR/result | Camera/video capture controls, capability discovery, actual segmentation masks/classification/VLM/OCR model acceptance remain |
| M10 | System Prompt & Structured Output / PromptLibrary | Persisted prompt profiles and structured schema assets; prompt preview; actual sample JSON schema validation | Version history and executing a selected prompt/schema as a full generation contract remain incomplete |
| M11 | Evaluation / SchemaBuilder legacy enum | Saved dataset/provider profile; validate dataset IDs/count/status expectations; execute actual provider per case; provenance-labelled report and export | Status evaluation alone is insufficient for semantic quality; actual model/prompt comparisons, RAG/agent metrics and regression datasets remain |
| M12 | Monitoring & Diagnostics / DiagnosticsAndEval | Actual diagnostic events; shared runtime token/cost/latency records and refresh; no disconnected private counters | Resource/GPU/throughput monitoring, complete run persistence and measured operational thresholds remain |
| M13 | Deployment / DeploymentProfiles | Saved deployment profile edit/duplicate and select active override | Runtime profile selection persistence and release policy enforcement need complete acceptance |
| M14 | AI Service / AiServices | Opens the existing service manager, retaining real persisted interpreter/service kind/ports/health and owned process lifecycle | Dependency/model setup automation and all supported service failure/restart paths still need full acceptance |
| M15 | Workflow & Template / WorkflowTemplates | Uses current thirteen-template registry; validate/open actual graph in Studio; existing save/load/run tools | Feature-specific real-provider execution and reusable generated assets for every template remain mandatory |
| M16 | Reusable Configuration Profile / ReusableProfiles | Create/edit/duplicate/save actual model/KB/agent/tool/vision/evaluation/memory/deployment assets; KB source/parser/chunking roundtrip wiring fixed | Complete runtime consumption of all profile fields and workflow/application asset metadata remains incomplete |
| M17 | Security & Governance / ActionRegistry legacy enum | Saved explicit tool policy, runtime allowlist/revocation, audits, action registry, actual prompt scan/wrapping, trusted callback status | Full endpoint/rate/retention enforcement and policy lifecycle integration remain; pattern scanning does not establish prompt-injection immunity |

## Thirteen templates

`ApplicationTemplateRegistry` is authoritative for the current registered workflows. Other legacy enums contain six scene-generator and eight workflow-builder kinds and must not be confused with the thirteen application workflows.

| Template ID | Existing intended execution | Actual gap or correction |
|---|---|---|
| ai_chatbot | LLM + connected conversation memory | Default static memory session replaced with per-node isolation; real-provider save/reload/reuse still required |
| voice_assistant | STT/router/LLM/TTS/audio | Connected TTS failure now fails by default; explicit `TtsOptional` permits declared text-only degradation; synthesized bytes are audio-ready, not proof of speaker playback |
| document_assistant | RAG evidence + LLM | Real ingestion/retrieval/citation/abstention across formats/backends remains mandatory; mock default is not acceptance |
| intelligent_npc | Personality LLM + conversation memory | Added the previously missing connected NPC memory node; animation/navigation/direct NPC component acceptance remains |
| industrial_training | RAG/scene/structured/action approval | Actual procedure data and request-bound action approval/provider output must execute; domain fixtures do not establish functionality |
| equipment_troubleshooting | Manual evidence + scene context | Actual manual ingestion and changed observed state must change grounded responses |
| ai_tutor | Curriculum RAG + learner memory | Static tutor session replaced with per-node isolation; learner isolation and adapted responses need real execution |
| ar_object_assistant | Registered spatial context + LLM | Selected/pointed object must affect result; physical AR acceptance remains separate |
| event_driven_automation | Trigger/structured/human-approved action | Explicit runtime approval fixed; reusable actual event subscription and trigger-to-run lifecycle still require acceptance |
| scene_voice_knowledge_assistant | Combined voice/RAG/context/memory/LLM/audio | All connected feature outputs must be asserted; partial chat success is insufficient |
| vision_assistant | Actual capture/vision handler + LLM | Missing vision handler now fails; observation reaches model as untrusted data; real camera/models remain required |
| multi_agent_assistant | Registered agents + connected RAG | Fixed ignored connected RAG, node step budget and per-run deadline; missing evidence fails before agents execute; actual multi-provider roles still need acceptance |
| api_connected_assistant | Allowlisted real tool/API + LLM | Fixed automatic human approval and falsely successful rejected/missing tool; complete MCP/REST live execution remains required |

Connected VR procedure output now fails/cancels if the configured adapter hook is unavailable, returns false or throws. Absence is also rejected during graph availability validation. These corrections prevent chat-only output being counted as successful full application execution.

## Four development approaches

| Approach | Actual reusable implementation | Remaining acceptance |
|---|---|---|
| Quick Builder | XraiQuickBuilderWindow, registry templates, application asset creation, existing scene generator; shared runtime tool/usage stores now connected | Configure/create/run/edit/save/reload/reuse all applicable apps with actual providers; deterministic template matching is explicitly labelled |
| Visual workflow | XraiMainWorkspaceWindow/GraphView/Inspector, typed connections, node configuration, save/load/validate/run, traces/playground | Complete actual control-flow and all node settings; profile binding/runtime consumption and feature-specific success/failure checks |
| Direct Unity components | AiAssistant/Knowledge/Memory/NPC/Voice/Scene/Action components and hierarchy/inspector creation | Live scene lifecycle, persisted bindings, cancellation and platform/device execution; generated editor scenes alone do not prove deployment |
| SDK + natural-language assisted workflow | Public providers/registries/WorkflowRunner/graph JSON and NaturalLanguageWorkflowGenerator.ProposeWithLlmAsync | Real structured graph generation and review/apply/save/reuse; the current Quick Builder only exposes deterministic matching, and application metadata is not comprehensively applied by ResolveWorkflowGraph |

New regression fixtures cover profile asset persistence, KB source/parser roundtrip, explicit registry permissions/revocation/per-call confirmation, actual evaluation error propagation with mock provenance, role configuration validation and bounded traces. They deliberately do not mark any of the seventeen interfaces functionally VERIFIED without the universal acceptance protocol.
