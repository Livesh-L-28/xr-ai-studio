# XR AI Studio — reconciled framework acceptance specification

Authority: user-reconciled final baseline supplied in this session. The existing `COMPLETE_AI_CAPABILITY_MATRIX.md` A01–J12 capability definitions remain authoritative in scope. Where the matrix groups IDs, the individual functional decomposition below is derived for acceptance, not a recovered original specification. All grouped obligations remain mandatory even when one derived ID passes. No requirement is removed because it currently lacks implementation or prerequisites.

XR AI Studio is a reusable, extensible, domain-independent framework. Templates exercise shared runtime infrastructure; domain-specific backend responses, fixture providers and disconnected utilities do not satisfy framework capabilities.

## Universal acceptance protocol

For every capability: inspect implementation and runtime/editor wiring; configure and persist/reload the real supported provider/service; execute realistic successful inputs and feature-specific assertions; execute malformed/unauthorized/unavailable inputs; exercise cancellation/deadlines/resource cleanup, failure/recovery,session isolation and restart persistence where applicable; record exact source/package/provider/model/data/platform hashes or versions, command, results and measured latency/resources. Unit/protocol doubles and compilation are supplementary evidence. A feature is VERIFIED only when its complete functional criteria and all mandatory prerequisite-dependent live checks pass. External blockers must identify the exact missing credential,licensed dependency or physical device; missing software implementation is not an external blocker.

Evidence belongs in the current requirement record, never inferred from overall test totals. A previous passing source snapshot remains valid only for unchanged code/configuration/dependencies. Run affected checks after changes; avoid repeating unrelated passing baselines. Before final release, all installable artifacts must independently pass clean-project installation, applicable test lanes,Windows and Android ARM64 IL2CPP builds and required operational/security gates.

## Semantic RAG evaluation acceptance

A RAG case passes only when the generated answer clears a configured embedding-similarity threshold against a reference answer, each declared critical fact appears in the answer and retrieved evidence, and citations resolve to retrieved evidence. A nonempty response or citation count is never sufficient. Evaluation text, evidence count and per-text sentence embedding work are bounded; provider outages create failed case rows without fabricated scores. The Evaluation Manager runs a saved workflow for each semantic dataset case and exports per-case results. Current live evidence exercises Ollama `qwen3:4b` with `all-minilm:22m`; it does not certify other providers or all RAG modes.

## 124 capability acceptance records

Each row also requires the universal protocol above. Derived grouped IDs retain the complete original group in `CURRENT_ACCEPTANCE.json` for traceability.

| ID | Functional acceptance obligation |
|---|---|
| A01 | Local LLM: Ollama, llama.cpp, LM Studio; Run actual supported local providers; model discovery, generation, shutdown and reconnect. |
| A02 | Cloud providers: OpenAI, Gemini, Claude, Azure OpenAI; Exercise each supported cloud protocol and real credentialed provider; do not substitute injected responses for live acceptance. |
| A03 | Inference servers: vLLM & OpenAI-compatible |
| A04 | Model discovery & capability detection |
| A05 | Model routing (task/quality/latency/cost) |
| A06 | Multi-model workflows |
| A07 | JSON & structured schema enforcement |
| A08 | Native provider function calling; Model selects declared functions, validated arguments invoke only allowed/approved tools, results continue generation; reject malformed/unknown calls, limit iterations and never replay uncertain side effects. |
| A09 | Streaming text generation |
| A10 | Provider-specific reasoning controls |
| A11 | Complete model parameter configuration |
| A12 | Retries, timeouts, cancellation & fallback |
| A13 | Externally fine-tuned models & adapters |
| A14 | Token tracking, cost budgets & request limits |
| A15 | Prompt caching where supported |
| B01 | PDF, TXT, CSV, JSON, DOCX, Markdown, HTML ingestion; Ingest real PDF,TXT,CSV,JSON,DOCX,Markdown and HTML through runtime, retrieve attributable chunks; reject malformed/encrypted/oversized inputs. |
| B02 | File, folder, website, API, database sources |
| B03 | OCR for scanned documents; Extract text from actual scanned images/PDF through OCR and retrieve it; text-only PDF parsing is not OCR. |
| B04 | Fixed, recursive, sentence, semantic, parent-child chunking; Verify fixed,recursive,sentence,semantic,parent-child chunking with boundary and source identity assertions. |
| B05 | Local & cloud embedding providers |
| B06 | FAISS, Chroma, Qdrant, pgvector adapters; Verify actual FAISS,Chroma,Qdrant,pgvector through Unity indexing/retrieval/filter/delete/reindex/restart, preserving embedding dimensions and source metadata. |
| B07 | Dense, sparse, lexical & hybrid retrieval |
| B08 | Cross-encoder & provider-based reranking; Execute actual cross-encoder/provider reranking; term overlap alone is insufficient. |
| B09 | Query rewriting, expansion & decomposition; Execute query rewriting,expansion and decomposition through retrieval, compare evidence against originals and bound provider calls. |
| B10 | Context compression |
| B11 | Metadata & permission filtering; Enforce caller document permissions before top-k on the trusted service boundary; client-supplied filters cannot grant access. |
| B12 | Agentic RAG |
| B13 | Graph RAG |
| B14 | KB import, update, delete, versioning, reindexing; Import/update/delete/version/reindex documents durably, remove stale chunks and recover from interrupted replacement. |
| B15 | Citations, evidence grounding & abstention; Citations resolve to retrieved sources; unsupported answers abstain rather than fabricate evidence. |
| B16 | Retrieval relevance, recall & faithfulness evaluation |
| C01 | Goal-driven single agents |
| C02 | Specialized multi-agent systems |
| C03 | Supervisor agents |
| C04 | Bounded multi-step planning |
| C05 | Registered tool calling |
| C06 | Agent-specific memory |
| C07 | Human approval |
| C08 | Structured agent communication |
| C09 | Iteration, time, token & cost limits |
| C10 | Agent execution tracing |
| C11 | Real MCP integration |
| C12 | Reusable agent templates |
| D01 | Vision-language model reasoning over actual image inputs |
| D02 | Unity Camera capture with lifecycle and permission handling |
| D03 | Texture2D/image ingestion and supported format validation |
| D04 | Actual YOLO object detection with confidence and labels |
| D05 | Actual image classification |
| D06 | Actual segmentation with usable masks |
| D07 | OCR on real image/scanned input |
| D08 | Spatial grounding of detections to registered scene entities |
| D09 | Gesture input events integrated with runtime execution |
| D10 | Supported original image generation provider integration |
| D11 | Supported video frame sampling and model analysis |
| E01 | Actual local/cloud speech recognition |
| E02 | Actual local/cloud speech synthesis |
| E03 | Streaming voice interaction with bounded buffering |
| E04 | Voice activity detection |
| E05 | Wake-word activation |
| E06 | Audio noise reduction and normalization |
| E07 | Speech interruption and cancellation |
| E08 | Push-to-talk lifecycle |
| E09 | Multilingual speech recognition/synthesis where provider supports it |
| E10 | Spatial audio output |
| E11 | Lip synchronization driven by actual voice output |
| E12 | Voice events and cleanup across recording/recognition/synthesis/playback |
| F01 | Registered scene objects with semantic identities |
| F02 | Selection and highlighting of registered targets |
| F03 | Spatial relationship reasoning |
| F04 | Grabbed and pointed interaction context |
| F05 | Reusable NPC context and behavior integration |
| F06 | Bounded navigation/NavMesh integration |
| F07 | Reusable training/procedure integration |
| F08 | Adaptive hints grounded in application context |
| F09 | Animator integration |
| F10 | Unity scene event integration |
| F11 | Optional VR Builder and XR Interaction Toolkit integration |
| G01 | Session/short-term conversation memory |
| G02 | Persistent memory across process restart |
| G03 | Semantic memory retrieval |
| G04 | Episodic memory retrieval |
| G05 | User profiles with controlled updates |
| G06 | Session/user/application isolation |
| G07 | Conversation summarization |
| G08 | Context token budgeting |
| G09 | Inspect/edit/export/delete memory |
| G10 | Interchangeable persistent memory adapters |
| H01 | Allowlisted REST API execution |
| H02 | Custom C# function registration/execution |
| H03 | Unity Event tool adapters |
| H04 | Supported read-only database integrations |
| H05 | Authenticated/bounded webhooks |
| H06 | Actual MCP transport/discovery/tool execution |
| H07 | Runtime event triggers |
| H08 | Conditional branches |
| H09 | Switch routing |
| H10 | Bounded loops |
| H11 | Parallel workflow branches |
| H12 | Bounded reusable subworkflows |
| H13 | Request-bound human approval and denied/revoked execution |
| I01 | Input contract/content validation |
| I02 | Output and structured schema validation |
| I03 | Tool/action/endpoint allowlists |
| I04 | Authorization and request-bound permissions |
| I05 | Secure environment credential handling |
| I06 | Sensitive information redaction |
| I07 | Auditable security decisions |
| I08 | Evidence grounding and safe abstention |
| I09 | Rate limiting and request budgets |
| I10 | Safe failure/recovery/degradation |
| I11 | Retention and data protection policies |
| I12 | Prompt-injection boundaries and constrained tool execution |
| J01 | Dataset-driven evaluation |
| J02 | Prompt comparison |
| J03 | Model comparison |
| J04 | Retrieval/grounding evaluation |
| J05 | Agent execution evaluation |
| J06 | Tool correctness/regression evaluation |
| J07 | Structured execution traces |
| J08 | Latency/throughput monitoring |
| J09 | Token/cost/resource monitoring |
| J10 | Prompt/model/configuration versioning |
| J11 | Regression reports and checks |
| J12 | Deployment profiles and operational limits |

## 17 management interfaces

Reuse existing windows,tabs,inspectors and views. Multiple acceptance interfaces may share one window; adding a label or duplicate window does not satisfy functionality. Each interface must expose applicable real configuration/execution/persistence/validation/diagnostics/error handling, with a saved-and-reloaded configuration test and actual runtime result. Shared operations must invoke framework infrastructure rather than duplicate domain logic.

| ID | User-authorized interface | Functional acceptance |
|---|---|---|
| M01 | AI Model Manager | Discover actual model availability/capabilities; select/configure models, persist/reload, execute inference and diagnose missing/incompatible models. |
| M02 | Provider Manager | Configure local/cloud endpoints and credential variable names; execute actual health/discovery/generation; persist/reload routing/fallback; display failures honestly. |
| M03 | Knowledge Base & RAG Manager | Ingest all supported document formats, configure embeddings/chunking/retrieval/reranking, persist collections, filter/index/query/delete/version/reindex and inspect citations. |
| M04 | Agent Manager | Create/configure reusable roles,providers,memory,supervision and budgets; execute actual multi-agent runs, inspect traces and handle approval/failure/cancellation. |
| M05 | Tools & MCP Manager | Register/configure/discover REST,C#,Unity,DB,webhook,MCP tools; manage schemas/allowlists/approval, execute permitted tools and inspect audit/failures. |
| M06 | Scene & XR Context Manager | Register/bind scene objects,safe state,selection,spatial/XR context; persist configuration; inspect live context and adapter lifecycle/failure. |
| M07 | Memory Manager | Inspect/edit/export/delete real session and persistent memory; manage semantic/episodic/user context,budgets,summaries and isolation. |
| M08 | Voice & Audio Manager | Configure/install optional STT/TTS,models,devices,VAD/PTT/streaming/output; execute actual audio, cancel/interrupt, persist settings and diagnose unavailable hardware. |
| M09 | Vision & Multimodal Manager | Configure/capture image,camera,video inputs and actual detection/classification/segmentation/OCR/VLM providers; execute and inspect grounded outputs/failures. |
| M10 | System Prompt & Structured Output Manager | Create/edit/version/persist prompts and structured schemas; execute actual generation/validation and show malformed/unsafe output decisions. |
| M11 | Evaluation Manager | Create/import datasets,configure comparisons/metrics,execute evaluations,inspect/export results and failures with model/prompt/data provenance. |
| M12 | Monitoring & Diagnostics Manager | Inspect actual requests/traces,latency,tokens,cost/resources,service errors and audit; filter/export redacted diagnostics and confirm recovery. |
| M13 | Deployment Manager | Configure/persist deployment constraints/platforms/endpoints/budgets/versions; validate deployment and build artifacts, diagnose incompatible configuration. |
| M14 | AI Service Manager | Detect hardware/dependencies/models; provision isolated services,configure ports,own start/stop/health/recovery and persist reproducible installation settings. |
| M15 | Workflow & Template Manager | Create/edit/validate/save/reload/reuse/run workflows and all13 original templates; preserve typed ports and real provider/service bindings. |
| M16 | Reusable Configuration Profile Manager | Create/edit/validate/save/reload/apply reusable versioned provider,memory,knowledge,scene,voice,action,deployment profiles with effective-value diagnostics. |
| M17 | Security & Governance Manager | Configure permissions,credentials,retention/redaction/rate limits/injection boundaries; test denied/approved/revoked access,inspect audit and safely recover. |

## Four development approaches

| ID | Approach | Functional acceptance |
|---|---|---|
| P01 | Quick Builder | Create a real configured application,generate components/workflow,execute intended features,edit configuration,save/reopen and reuse in another scene/project; preserve credentials as environment references. |
| P02 | Drag-and-drop visual workflows | Add/connect typed nodes,configure live services,validate,execute,inspect output/trace,edit/save/reload/reuse; reject incompatible ports and surface required-node failures. |
| P03 | Direct Unity GameObject components | Assemble reusable assistant/knowledge/memory/context/voice/action components without editor-global hidden state; execute,edit/save prefab or scene,reload/reuse; verify isolation,cancellation and destruction lifecycle. |
| P04 | Developer SDK with natural-language-assisted workflow generation | Use documented public APIs/extensions and NL-generated workflow JSON through allowlisted schema/graph validation; execute real provider workflow,edit/version/save/reload/reuse; reject unsafe code,unknown tools/nodes/edges and invalid generated configuration. |

## 13 original executable templates

All templates must be configurable,executable,editable,persistable and reusable through shared framework components. Each must demonstrate its intended feature,not merely a mock chat response or schema-valid registry entry. Test both its declared required features and safe failure when prerequisites are absent. The actual provider/service/model and assertions must be recorded. Optional degradation must be an explicit configuration decision; missing required speech,vision,tool,RAG,agent or XR/procedure behavior cannot silently count as success.

| Template | Required demonstration |
|---|---|
| ai_chatbot | Real model conversation and session memory. |
| voice_assistant | Actual recognition/generation/synthesis and output lifecycle; microphone/speaker hardware acceptance separate and explicit. |
| document_assistant | Real document ingestion,retrieval,grounded generation,citations and abstention. |
| intelligent_npc | Reusable NPC persona,scene context and persistent/session behavior. |
| industrial_training | Grounded procedure context,structured output and request-bound approved actions. |
| equipment_troubleshooting | Manual-grounded answers combined with observed scene state across reusable equipment types. |
| ai_tutor | Curriculum retrieval,conversation memory and contextual learning assistance without hardcoded answers. |
| ar_object_assistant | Registered object/selection/spatial context and grounded model response; actual AR device execution separately recorded. |
| event_driven_automation | Actual trigger,validated output,permission/approval boundary and registered action; denied/failed action must not report success. |
| scene_voice_knowledge_assistant | Integrated live voice,RAG,scene context,memory and response/output behavior. |
| vision_assistant | Actual captured/supplied image analysis reaches model context and affects grounded answer. |
| multi_agent_assistant | Actual configured agent roles/supervision,connected evidence,execution budgets and traceable handoff/recovery. |
| api_connected_assistant | Actual authorized API/MCP/tool execution with declared schema,arguments,result integration and denied/error handling. |

## Production and release gates

Verify concurrent/sustained requests,memory/GPU cleanup,provider/network/database/service outage and restart,invalid configuration,malformed model output,cancellation/retry/deadlines,resource cleanup,persistence,isolation,credential protection,unauthorized tool/action rejection,prompt injection boundaries and optional-service degradation. Record measured workload sizes,durations,throughput,latency and CPU/GPU/RAM/VRAM,including operating limits; no invented performance figures.

Install actual packaged core and optional adapters in fresh isolated Unity projects without source Assets/Library/settings; execute Python/unit/live integration,Unity EditMode/PlayMode,124 capability checks,13 templates,17 management interfaces,four approaches,security/performance checks,Windows build and Android ARM64 IL2CPP build. Physical XR/Android/audio device acceptance is distinct from compilation/APK generation.

Distribute committed framework source,core/VRBuilder/XR adapter UPM archives,service setup/manifests,13 examples,17 management capabilities,workflow tools,SDK/extensions,onboarding/API/troubleshooting/platform documentation,Windows demo,Android APK,acceptance matrix,security/performance evidence,release/license notices and artifact checksums. Exclude credentials,private assets/datasets,model weights without authorization,environments,caches and database installations. Validate the distributable artifacts themselves.

Any unresolved mandatory software failure or external acceptance blocker prevents a production-ready claim and GitHub push under the current conditional authorization. Preserve `main`,`v0.1.0`,published previews and protected projects. Never force-push or alter protected tags. A development checkpoint bundle may be labeled acceptance pending; it is not the final approved framework release.

## Runtime inference timing evidence

For Ollama, record the service-reported model-load, prompt-evaluation, and generation durations independently from end-to-end request latency. Current implementation: `OllamaLlmProvider` maps Ollama nanosecond fields to millisecond response fields; `WorkflowRunner` carries them to the execution result and token/latency tracker; Monitoring & Diagnostics renders each phase. Contract and live streaming/non-streaming tests are recorded in `Documentation/CURRENT_ACCEPTANCE.json`. This timing instrumentation does not itself establish throughput or resource limits.
## Acceptance ledger statuses

`Documentation/CURRENT_ACCEPTANCE.json` uses exactly `NOT_IMPLEMENTED`, `PARTIAL`, `IMPLEMENTED_UNVERIFIED`, `VERIFIED`, and `EXTERNALLY_BLOCKED`. `VERIFIED` requires the complete per-requirement protocol above. A successful aggregate test suite does not automatically upgrade every capability, template, interface, or development approach.