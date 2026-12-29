# XR AI Studio 2.0 — current autonomous execution queue

Workspace: `C:\projects\XR_AI_STUDIO_NEXT`
Branch: `development/xr-ai-studio-next`
Starting checkpoint: `365b4fe`
Release decision: **BLOCKED — not production-ready.** No release was published.

## Latest live validation and engineering change (2026-12-29)

The provenance-bound clean UPM candidate initially produced one EditMode failure: Ollama completed and citations were present, but generated prose omitted the literal `20` required by the test. This was an assertion defect, not an Ollama timeout. Updated the test to verify nonempty model output and that hybrid retrieval returned the evidence sentence containing `20 percent`. Current package SHA256: `3f01975bb202ce02d5e89a4cf9779412e6870df971d7ab465a6c7d7cc1f2426d`. Fresh exact-package results: EditMode 313/313, PlayMode 9/9, Windows build passed, Android ARM64 IL2CPP build passed (device execution remains unverified). Both the initial failed run and successful rerun are retained in validation evidence. The changed prefabs remain untouched and unstaged.

## Current engineering increment (2026-12-29)

Implemented D10's OpenAI GPT Image adapter and reusable `ImageGenerationProviderRegistry` / `ImageGenerationService` surface. The adapter validates HTTPS endpoints, reads `XRAI_OPENAI_API_KEY` at call time, checks supported dimensions and PNG bytes, propagates caller cancellation, and returns sanitized failure details. Added HTTP contract and registry tests. One cancellation test first failed on NUnit exact subtype matching and was corrected to accept the `TaskCanceledException` subtype. Full clean UPM EditMode then passed 321/321 with zero skips on package SHA256 `a95ec8026595de1baadcc33a1ed5d7f51ba1c30e4a8655e261be3c66ef7fb62e`; PlayMode passed 9/9, and Windows plus Android ARM64 IL2CPP builds passed against the same package hash. Android device execution is not verified. Live generation and editor/workflow asset persistence remain unverified; D10 stays PARTIAL.

## Semantic RAG and scene-runtime acceptance (2026-12-29)

Replaced citation-presence-only RAG evaluation with reference-answer embedding similarity, critical-fact checks in answer and retrieved evidence, source-resolving citation validation, bounded evaluation work, and explicit per-case embedding outage failures. The Evaluation Manager now accepts a saved workflow, semantic dataset, embedding profile and threshold and exports per-case results. Focused clean-package tests on core archive `ec4d14f01f775ad4aead0e0e941cee045c7bdb6f90c573960935f8af8f9b86da`: evaluator 6/6; live qwen3:4b + all-minilm:22m RAG 1/1; scene PlayMode 2/2; Management Hub surfaces 5/5. A verbose live answer initially failed semantic scoring; the prompt now requests the concise numeric value and the live rerun passed. Added PlayMode tests for attaching a WorkflowAsset to a scene GameObject and running it through RuntimeWorkflowRunner; both the mock lifecycle and real Ollama scene cases passed.

Reconciled `Documentation/CAPABILITY_EVIDENCE_RECONCILIATION.md` across all 124 IDs. Six capability criteria currently meet their specific software acceptance with mapped test evidence; all remaining IDs, templates and approaches retain open gaps. No hardware, nonlocal credentialed provider, or manual desktop UI claim is inferred from these runs.

## Current work

Resumed 2026-12-28 from uncommitted work at `365b4fe`. Preserved the two pre-existing changed prefabs locally; distributable packages intentionally use their committed public contents. Integrated prior staged management operations and retained all other valid unfinished changes. `main`, `v0.1.0`, development-preview and other projects remain protected.

Added dedicated Gemini/Claude/Azure HTTP generation, SSE, environment credentials and runtime/editor/Quick Builder routing with protocol coverage. Added opt-in bounded Ollama/OpenAI-native tool continuation with registry authorization, argument schemas and trusted host approval. Live native-tool acceptance is pending the current actual-model run; injected transport tests do not establish live cloud acceptance.

Connected bounded lexical query expansion, reranking and evidence budgets to workflow/component/editor retrieval. Local lexical/semantic filters now run before top-k. Fixed cross-document fusion identity and duplicate agentic evidence sufficiency. This does not establish model-based rewriting, cross-encoder reranking or complete advanced RAG acceptance.

Removed workflow API automatic human approval; failed/unauthorized tools fail the application. Structured workflow actions now consume the existing request/parameter-bound approval tokens rather than trusting serialized confirmation. Vision observations now reach model context as untrusted data; missing vision handlers fail explicitly. Assistant cancellation/lifecycle repairs cover retrieval through generation and superseded requests.

Real CPU Kokoro/Whisper HTTP acceptance passed six transcriptions at 16/44.1/48 kHz, malformed input, readiness and restart. Added isolated reproducible installer/model hashes/dependency lock. Isolated PostgreSQL18.6/pgvector1.0.0 passed all four real engines with no skips, eight-worker concurrency, outage detection and persistence across restart; existing PostgreSQL service was untouched. Live full Python acceptance is being rerun with that prerequisite. Neither result establishes Unity end-to-end, GPU, microphone/speaker or sustained workload acceptance.

Added a separate optional XR Interaction Toolkit3.0.11 adapter; clean-package compatibility validation is in progress. Core remains independent. Replaced echo-only Unity CI with actual optional licensed test execution and release-tool regression checks. Release evidence now binds source/archive/input/invocation hashes and fails closed for missing XML, stale evidence or incomplete binaries. Service packaging includes required JSON manifests/PowerShell installers.

The preserved package snapshot built Windows and Android ARM64 IL2CPP on 2026-12-28. Later source changes require fresh packaged builds. First new EditMode run:204/205 passed, no skips; one new cancellation test incorrectly asserted exact exception type and was corrected to accept its derived task-cancellation type. New security/lifecycle/native/adapter changes still require current Unity acceptance.

Fresh evidence: `ReleaseValidation/current/evidence`; adapter isolation: `ReleaseValidation/current/XritAdapterCompatibility`; real voice: `evidence/voice/voice-live-acceptance.json`; isolated database: `evidence/pgvector-final/pgvector-live-acceptance.json`. Historical results are not acceptance of later source edits.

## Immediate executable queue

1. Commit the reviewed Ollama acceptance-test correction and this evidence update without staging the two preserved prefabs. Continue unresolved implementation and per-ID functional acceptance; rerun only gates affected by product-source changes, and bind final evidence to the final package hash.
2. Validate Unity end-to-end voice and all four live vector backends; Python backend passes alone are partial evidence. Complete authoritative document permission enforcement and atomic document replacement/versioning. Complete D10 live generation and workflow/editor asset persistence when its API credential is available.
3. Complete model/provider-based reranking/query transformations, agentic/graph RAG runtime execution and the remaining per-ID software gaps. Dedicated cloud code and limited native tools are implemented; credentialed cloud acceptance and unsupported native providers remain pending.
4. Execute all13 original templates with real configured providers and feature-specific assertions; accept all17 original management interfaces and all four development approaches. The user reconciled17management interfaces and authorized derived per-ID criteria in FRAMEWORK_ACCEPTANCE_SPECIFICATION.md; implement and accept them without reducing grouped scope.
5. Complete sustained AI/GPU/database/network/cancellation/security tests and measured operating limits. Existing processing/voice/database runs establish only their recorded workload scope.
6. Finish optional adapter acceptance: XRIT current clean tests; VR Builder needs its licensed prerequisite packages; physical devices and audio hardware remain separate gates.
7. Finish onboarding/API/SDK/extensions documentation and full source/service/build release bundle; verify distributable inputs, manifests, licenses and checksums. Create meaningful local commits preserving user prefab changes. Only push the development branch to GitHub after every mandatory acceptance gate passes under the latest user authorization; never push main/tags or publish a GitHub release.

## External prerequisites (do not block unrelated implementation)

- Live cloud account credentials are unavailable; implement and test protocol behavior before credentialed acceptance.
- Physical Android/XR devices and microphone/speaker acceptance remain unverified. APK generation does not prove device compatibility.
- VR Builder prerequisite packages are not in the clean core project and are not redistributed. Optional adapter acceptance requires authorized copies.

## Requirement-by-requirement queue (124 entries)

Grouped definitions below are copied from `COMPLETE_AI_CAPABILITY_MATRIX.md`; the repository groups several IDs rather than defining each separately. The user authorized derived per-ID functional criteria, now saved in FRAMEWORK_ACCEPTANCE_SPECIFICATION.md; use that specification with the full grouped matrix scope. No inferred per-ID requirement is presented as authoritative.

| ID | Authoritative definition/group | Next action |
|---|---|---|
| A01 | Local LLM: Ollama, llama.cpp, LM Studio | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A02 | Cloud providers: OpenAI, Gemini, Claude, Azure OpenAI | Dedicated cloud runtime/protocol integration implemented; run credentialed success/failure/recovery acceptance for each provider. |
| A03 | Inference servers: vLLM & OpenAI-compatible | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A04 | Model discovery & capability detection | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A05 | Model routing (task/quality/latency/cost) | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A06 | Multi-model workflows | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A07 | JSON & structured schema enforcement | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A08 | Native provider function calling | Bounded native Ollama/OpenAI loop implemented; fix/verify actual local-model continuation and unsupported-provider gates before full acceptance. |
| A09 | Streaming text generation | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A10 | Provider-specific reasoning controls | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A11 | Complete model parameter configuration | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A12 | Retries, timeouts, cancellation & fallback | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A13 | Externally fine-tuned models & adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A14 | Token tracking, cost budgets & request limits | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| A15 | Prompt caching where supported | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B01 | PDF, TXT, CSV, JSON, DOCX, Markdown, HTML ingestion | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B02 | File, folder, website, API, database sources | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B03 | OCR for scanned documents | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B04 | Fixed, recursive, sentence, semantic, parent-child chunking | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B05 | Local & cloud embedding providers | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B06 | FAISS, Chroma, Qdrant, pgvector adapters | All four Python engines passed actual PostgreSQL/pgvector restart/concurrency; verify Unity end-to-end against each real service. |
| B07 | Dense, sparse, lexical & hybrid retrieval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B08 | Cross-encoder & provider-based reranking | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B09 | Query rewriting, expansion & decomposition | Bounded lexical query expansion integrated; implement/accept actual provider query rewriting and decomposition where required. |
| B10 | Context compression | Evidence character budgets integrated with citation identity preservation; verify real-provider context compression and token budgeting. |
| B11 | Metadata & permission filtering | Local lexical/semantic and server-side vector filters tested; complete authoritative caller permissions beyond client selection filters. |
| B12 | Agentic RAG | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B13 | Graph RAG | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B14 | KB import, update, delete, versioning, reindexing | Verify Unity inspector deletion/reindex live with all engines and implement remaining import/versioning acceptance; deletion/upsert is not atomic document replacement. |
| B15 | Citations, evidence grounding & abstention | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| B16 | Retrieval relevance, recall & faithfulness evaluation | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C01 | Goal-driven single agents | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C02 | Specialized multi-agent systems | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C03 | Supervisor agents | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C04 | Bounded multi-step planning | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C05 | Registered tool calling | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C06 | Agent-specific memory | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C07 | Human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C08 | Structured agent communication | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C09 | Iteration, time, token & cost limits | Validate strict orchestration step/time limits with live providers plus token/cost enforcement and ignored-cancellation behavior. |
| C10 | Agent execution tracing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C11 | Real MCP integration | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| C12 | Reusable agent templates | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D01 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D02 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D03 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D04 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D05 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D06 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D07 | VLM, Camera, Texture2D, YOLO, Classification, Segmentation, OCR | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D08 | Spatial grounding | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D09 | Gesture, Image Generation, Video frame understanding | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D10 | Gesture, Image Generation, Video frame understanding | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| D11 | Gesture, Image Generation, Video frame understanding | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E01 | Local/cloud STT & TTS | Real CPU Whisper HTTP transcriptions passed at three input formats; complete Unity/multilingual/streaming/hardware/sustained acceptance. |
| E02 | Local/cloud STT & TTS | Real CPU Kokoro synthesis/readiness/restart passed; complete Unity output lifecycle/hardware/GPU/streaming acceptance. |
| E03 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E04 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E05 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E06 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E07 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E08 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E09 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E10 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E11 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| E12 | Streaming, VAD, wake-word, noise reduction, interruption, PTT, multilingual, spatial audio, lip-sync, events | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F01 | Registered scene objects, selection, highlighting | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F02 | Registered scene objects, selection, highlighting | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F03 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F04 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F05 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F06 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F07 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F08 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F09 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F10 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| F11 | Spatial relations, grabbed/pointed context, NPC, NavMesh, training, hints, animator, events, VR Builder/XRIT | Optional XRIT adapter implemented; finish clean dependency/lifecycle tests and authorized VR Builder compatibility; device acceptance separate. |
| G01 | Short-term & persistent memory | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G02 | Short-term & persistent memory | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G03 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G04 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G05 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G06 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Validate isolation across sessions/users and persistent stores; component default-session regression covers only part of this grouped specification. |
| G07 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G08 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G09 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| G10 | Semantic, episodic, user profiles, isolation, summarization, budgeting, inspect/edit/export, adapters | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H01 | REST API, C# functions, Unity Events, DB, Webhooks, MCP | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H02 | REST API, C# functions, Unity Events, DB, Webhooks, MCP | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H03 | REST API, C# functions, Unity Events, DB, Webhooks, MCP | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H04 | REST API, C# functions, Unity Events, DB, Webhooks, MCP | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H05 | REST API, C# functions, Unity Events, DB, Webhooks, MCP | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H06 | REST API, C# functions, Unity Events, DB, Webhooks, MCP | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H07 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H08 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H09 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H10 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H11 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H12 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| H13 | Triggers, branches, switches, loops, parallel, subworkflows, human approval | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I01 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | New workflow tool and token-bound action permission regressions added; execute current packaged security tests and broader security acceptance. |
| I02 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I03 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I04 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I05 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I06 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I07 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I08 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I09 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I10 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I11 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| I12 | Validation, allowlists, auth tokens, credentials, audit log, grounding, fail-safe, sandboxing | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J01 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J02 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J03 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J04 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J05 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J06 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J07 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J08 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J09 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J10 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J11 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |
| J12 | Datasets, prompt/model/RAG/agent/tool eval, traces, latency, tokens, cost, versioning, deployment profiles | Inspect exact per-ID specification and runtime/editor integration; execute real-provider success, failure and recovery acceptance. |

## Interruption checkpoint — 2026-12-28 current session

Parallel workers hit usage limit. Latest core archive SHA256:2f443c3d9aa1a07f4e22f28c392320d3a89ab68e57b74d8c426ff8e80241ce06. Fresh packaged EditMode236/236 passed, zero skips (EditMode-validation.json). PlayMode→Windows→Android serial runner was started and remains in progress at interruption; inspect processes and current evidence before starting another Unity run. Original exec session87468 may remain pollable. Preserve it and collect its result.

All22 Python service tests passed with real isolated pgvector and zero skips; source/log hashes in evidence/python-live-all/pgvector-live-acceptance.json. Actual native Ollama tool/continuation passed; standalone protocol43/43. XRIT10/10 PlayMode passed against an earlier core snapshot; rerun Tools/xrit_validation.py prepare --refresh and Tools/run_xrit_validation.ps1 after the main Unity run releases the slot. Core/source package unchanged after the current passing EditMode snapshot.

Unfinished worker tasks: (1) checkpoint-bundle implementation staged by release_gates but NOT confirmed applied/tested; inspect .codex-work/ReleaseGates and latest Tools/release_validation.py before continuing; (2) Unity live four-vector/voice end-to-end orchestration staged by voice_validation but NOT confirmed integrated/run; inspect .codex-work and do not count it as accepted; (3) original17-management-interface/four-approach/template functional audit assigned but worker ended before delivering findings. Existing outstanding mandatory gates still apply. Native tools limited to Ollama/OpenAI-compatible, cloud live credentials unavailable. Main-thread dispatch and uncooperative callbacks in general workflow paths remain to review. No final source commit or bundle has been created yet; preserve user prefab changes and commit only appropriate source. No remote push/release authorized until every mandatory gate passes.

Next executable action: inspect current PlayMode/Windows/Android process and evidence; collect result and fix any failures. Then finish independent live Unity service acceptance and current-core XRIT run, update current evidence/trackers, make meaningful local checkpoint commit excluding the two protected prefab modifications, and validate source/services/build artifact bundling. Continue remaining124/13/17/4 queue; do not claim full completion from suite totals.

## Latest user-reconciled acceptance and current work

The user supplied the final17interface baseline and authorized deriving individual capability acceptance from A01–J12. FRAMEWORK_ACCEPTANCE_SPECIFICATION.md and Documentation/CURRENT_ACCEPTANCE.json now persist all124 obligations,13template demonstrations,17interfaces and4approaches. This supersedes prior uncertainty about missing interface definitions; it does not mark any new functionality accepted.

Collected existing core snapshot2f443c3d tests/builds without restart:236/236 EditMode,8/8PlayMode,Windows passed,Android ARM64 IL2CPP passed; current-core XRIT10/10passed with source snapshots matching. Preserve their evidence. Subsequent functional gaps now changed core, so only affected tests are being run first; final release must validate the later artifact identity.

Implemented optional real processing-service DOCX/HTML/PDF parsing through workflow/vector ingestion,explicit credentials/editor controls and bounded upload/response/deadline; new HttpDocumentParser tests. Added template failure/budget/evidence wiring fixes and PCM16 WAVvalidation through cloud worker. Current packaged core9349c5b77bf9d104674577a9cb8b1d75181c2849f3a21a4ea6a08815b31545fa undergoing focused tests in evidence/focused-ingestion-templates. Independent live service validation prepared9actual cases including document processing; wait focused Unityslot before starting. Voice worker owns orchestrator/run; cloud worker stages17interface operations only until snapshot completes.

Checkpoint-bundle command implemented with23passing focused packaging tests; requires committedsource and current validated4Unitygates, excludes protected userprefab edits,credentials,environments/models and validates all payload checksums. Final release remains blocked by124/13/17/4mandatory work; no push performed.

## Active continuation 2026-12-29

Protected unrelated UnityPID2988 belongs to C:/AC_Remote_XR; do not interfere. Actual independent Unity live services acceptance completed9/9,0fail0skip against9349c5b7 core: all4realvectorSDK/workflow/component+realOllama,DOCX/HTML/PDFprocessingworkflow,Kokoro/Whisper error/cancel/recovery. Evidence ReleaseValidation/current/LiveServiceAcceptanceFinal/evidence/live-service-acceptance.json. Owned services stopped. Focused parser/template/budget42tests41pass1fail; missingVRtestexpectednode trace but validator correctly rejects absentadapter beforeexecution; cloudfixedassertion only, rerunaffectedcasepending.

ActualGPUYOLOservice checks passed on existinglocalmodel+installedimage,auth/malformed/busy/recovery measured cold930ms,warm10ms,59.8MiBpeakVRAM; evidence/evidence/vision-yolo/yolo-live-acceptance.json. Unity vision clientcredential/lowercasetask fixes nowapplied; voiceworker prepares separate ownedvisionacceptanceproject/snapshot (do not repeat9servicebaseline). Model-basedqueryrewrite/decomposition integrated into ConfiguredKnowledgeProvider/workflow/editor; interrupted7case XraiModelQueryTransformTests now applied including actualOllama case; tests pending.

Cloudworker applied exact17management surfaces in existingHub, profiles/sharedruntimeoperations,QuickBuildertoolcostconnections,KBprofilebindings,NPCmemory; currentstage only PARTIALacceptance until affectedfixturevalidation. Cloudworker owns targetedmanagement/modelquery/visioncredential/VRfixcompile+tests AFTER voiceUnityslot. Releaseworker owns actualoptionalcrossencoderB08service/model/livevalidation (not yet verified), checkpointbundle23tests previouslypassed. No newproductioncompletionclaim. Latestcommit62bb454 docsreconciledspec; mostimplementation remainsuncommittedpendingcurrentvalidation. Main/v0.1.0 untouched; noGitHubpush.

## Collected and implemented 2026-12-29 latest continuation

Existing focused management31tests collected:30passed,1actualqueryplannerfailed. Directsame-modelrequest reproducedOllama tokenrepeat abort; explicitplannerdefault/testmodel setllama3.2:3b (no silentfallback). Singleaffectedactualplanner recheck1/1passed evidence/focused-management-20261229-065233. Other30successfulchecks preserved.

Crossencoder stagedclient integrated into ConfiguredKnowledgeProvider/workflow/editor beforecontextbudget,expandscandidates,preservesfilters/citations,authanderrorsfailclosed. FirstprivateUnitytestasmdefhadduplicatereferencesandfailedcompile; fixedtestharnessonly, retainedattempt. CorrectedactualUnityrerankeracceptance1/1passed RerankUnityAcceptanceCorrected/evidence/acceptance.json (core74fd637c snapshot); realCPUmodel auth/filter/metadata/budget/cancel checks. Serviceactualacceptance alreadypassed evidence/rerank/live-acceptance.json,modelqualityweakness documented.

AddedGraphKnowledgeProvider with explicit source-attributed facts,JSONimport,bounded1–4hop/10000facttraversal,filtersbeforetraversal,workflowgraphmode/existingInspector. NewGraph5/5targetedchecksPASSED evidence/focused-management-20261229-070045,core971b6626f202dcad20c27b346de613b9cff452b8358629ff93db04943cd8a3b0. ThisislocalneighborhoodRAG,notautomaticgraph extraction/completeB13acceptance.

AddedtrustedserverXRAI_VECTOR_ACCESS_POLICY perprincipalcredential-env/collections/documentIDs/readwrite; filterscannotgrantaccess,legacysharedtokencannotbypassscopedmode,invalidconfigfailsstartup. Affectedactual4engine6/6testsPASSEDzero skips,plusownedPGconcurrency/outage/restart,preserved20records; evidence/vector-permissions/pgvector-live-acceptance.json. Ownedcluster stopped; existingPostgreSQLserviceuntouched. Services/PgvectorValidation supports --test-pattern toavoidunrelatedbaseline repeats andreports partialscope honestly.

Allthreeworkers currentlyhitusage limit again. Their outstandingnexttasks: full13realtemplate/4approach acceptance runner(notimplemented),M07editing/semantic/episodic/userprofile andP04SDK/NLsavedapplicationbinding(notimplemented),complete17managerfunctionalacceptance(notachieved). Rootstillmustimplement/integrateAgenticRAGandremaining124gaps,documentatomicreplacement/versioning,OCR/classification/segmentation/etc,andproductionhardening. Currentactualfullsourcebuildsareolderthannewsource; finalartifactgatesmustmatchlatercommit. NoGitHubpush/no productionreadyclaim. Checkpointbundletoolimplementedbutcurrentallmandatorygatesnotpassed; do notbypass it.


## Continuation update 2026-12-29 11:00 local

Collected process state: no Unity test/build validation process remained active; Ollama is the local model service. The newer SDK, agentic retrieval, memory edit, and REST executor changes were present as uncommitted development-branch work. Preserved both user-modified prefab files.

Packaged the current core to `ReleaseValidation/current/packages/com.xrai.toolkit.core-0.1.0.tgz`. First focused Unity run executed five REST hardening tests: four passed and the only failure was NUnit exact-type matching for `TaskCanceledException` in the test assertion. Changed that assertion to accept the cancellation subtype. Corrected clean-package run passed 5/5, zero skips; archive SHA256 `c930d074a470ab98805fe4eaff328ca24499494c8cb3b83ec5438dd307e0409e`. Evidence is `ReleaseValidation/current/evidence/rest-hardening-recheck-20261229-105858`. The failed first assertion run remains preserved and is explicitly superseded in `Documentation/CURRENT_ACCEPTANCE.json`.

The 124 capabilities, 13 templates, 17 named management interfaces and four approaches remain globally pending full functional acceptance; this targeted test does not change their accepted count. Outstanding implementation/acceptance includes per-template real-service executions, event-trigger runtime binding/lifecycle, broad interface operations, all required security/service/device/deployment gates, current-source PlayMode and Windows/Android IL2CPP builds, final package validation and release bundle. No push or release was performed. Existing `main`, `v0.1.0`, and protected projects remain untouched.


Final staged-source verification: after removing a trailing blank line from the REST acceptance test, the core UPM package was rebuilt (SHA256 `73e14a2006530cb9e0318e5dd77bb7706e5eb24c0d43d41a34d598db73eff66d`) and its clean-project focused Unity run passed 5/5, zero skips. Final evidence: `ReleaseValidation/current/evidence/rest-hardening-final-20261229-110214`. This verifies only the bounded REST executor cases and compilation of the packaged source; it is not a full framework acceptance or release gate.


## Trigger runtime and templates continuation 2026-12-29 11:15 local

Added `WorkflowNode.TriggerEventName`, assigned the event-driven automation template the named event `xrai.automation.run`, and made EventTriggerRouter thread-safe with disposable subscriptions. RuntimeWorkflowRunner now binds template trigger nodes to host events, posts execution to Unity's captured synchronization context, cancels superseded runs, clears IsRunning in a finally path, reports sanitized errors, and unsubscribes when the workflow changes or component is destroyed.

Clean packaged EditMode focused suite `XraiEventTriggerRouterTests` passed 3/3 with zero skips, including all 13 registry templates available and graph-valid plus named event routing. Evidence `ReleaseValidation/current/evidence/event-template-20261229-110602`, archive SHA256 `fd3899e88d210b008bc4078793bcee78ebc56b81e737621c20ad895fdcd4e8e1`.

A packaged PlayMode trigger-to-saved-workflow test passed 1/1 (`event-runner-playmode-20261229-110744`). The full current PlayMode suite then passed 9/9, zero skips (`current-playmode-20261229-110841`), archive SHA256 `b49c1377d2d3299d1d09031bfe621106dd5b8eedf2af5ee3d71e879db7080fcf`.

A full EditMode suite attempt did not produce NUnit XML. Unity exited during asset refresh/test assembly startup. A second direct invocation also exited during assembly reload without XML/usable exit code. Both attempts are preserved as INCONCLUSIVE; do not count as pass or failure. Focused edited-source EditMode checks passed. The next full EditMode attempt should use a fresh isolated project/library or diagnose Unity's startup exit, after first collecting any currently running process/log.

This completes graph construction/validation and one actual runtime lifecycle check for each registered template only as a shared plumbing check; it does not fully exercise all 13 templates against their real feature services. It does not finish the 124 capabilities, 17 management interfaces, or four approaches. Production package acceptance, full EditMode, current-source Windows/Android builds, service/security gates and clean release bundle remain pending. No push/release.


## Full-suite diagnosis and acceptance rechecks 2026-12-29

A fresh isolated project full core EditMode run completed on archive `b49c1377d2d3299d1d09031bfe621106dd5b8eedf2af5ee3d71e879db7080fcf`: 310 tests, 303 passed, 7 failed, zero skipped (557.9 seconds), evidence `ReleaseValidation/current/FullEditModeIsolated-20261229-1116`. One failure was a stale audio test expecting audio playback status `Succeeded` even though runtime reports bytes `Ready`, plus it omitted explicit TtsOptional for the text-preserving failure scenario. The test was corrected to assert byte readiness with no speaker claim and opt into optional TTS. Current-package AudioOutputAcceptanceTests passed 2/2, zero skips, archive `703bff8b19732822f339d31605186a1c73939206362227fb83b57631d21be870`.

The other six failures were real Ollama model request timeouts/deadlines. The isolated Qwen3 test also failed its 60-second deadline by itself. A targeted SDK suite passed its three non-live cases and the actual llama3.2 natural-language generation timed out at 90 seconds. Prior direct live model tests passed under lower service load, but do not override this current failed evidence. Do not swap provider/model in a test or extend runtime deadlines to turn a failed gate green. Confirm local-service availability/capacity and protected project usage before another actual-model run; never stop unrelated `ACRemoteXR_FinalMR` Unity or shared Ollama processes. Evidence is recorded in CURRENT_ACCEPTANCE validation_runs.

Current package from event changes passed full PlayMode 9/9 and focused event/template EditMode 3/3. The most recent package changed only the audio acceptance test assertions; runtime implementation bytes remain the same. Full release EditMode is still blocked by unresolved local model capacity/timeouts; earlier pre-run wrapper attempts without XML remain inconclusive. A current Windows/Android build is still required after all release gates, and no GitHub push/release has occurred.


## Quick Builder and manager surface update 2026-12-29 11:58 local

Added public `XraiQuickBuilderWindow.CreateApplicationAssetAtPath` with registered-template/availability checks, Assets-relative path validation, existing-file protection and reusable `XraiApplicationAsset` creation. The existing file dialog delegates to the same method. Current package test `XraiQuickBuilderApplicationTests` creates a template-backed app, persists/reloads provider/model/system-prompt configuration, validates its workflow, and rejects duplicate/traversal paths. Alongside the 17 manager navigation test, current clean-package run passed 2/2, zero skips. Evidence `ReleaseValidation/current/evidence/builder-manager-recheck-20261229-115814`, archive SHA256 `a26cc9004f9281522f1080a5be87b43280d68538e0132adba66e70b4266c71a2`.

This verifies Quick Builder asset/configuration persistence and the presence/opening of all 17 named management surfaces, not complete CRUD/operations for every manager, execution of the Quick Builder app through a live provider, or all four approaches. P01 is marked partially implemented/verified; the management interfaces retain functional acceptance pending. Current edit/build evidence and model capacity blockers remain as recorded above.


Final Quick Builder source verification: after correcting the missing `System.IO` import and normalizing the new test file, the exact current core UPM package SHA256 `d046947c838bd07a6e2a78c9d8ab67cb7e5751ec935d12b8c8766d659355c483` passed both focused builder/manager tests (2/2, zero skips), evidence `ReleaseValidation/current/evidence/builder-manager-final-20261229-115954`. The prior compile failure is preserved and superseded. This is not a provider execution or full P01 acceptance.

The preceding Windows/Android outputs were validated against package `703bff8b19732822f339d31605186a1c73939206362227fb83b57631d21be870`; they predate the final Quick Builder editor/test changes and are not final-artifact gates. Repackage after the next commit and rebuild/verify both platforms against the final archive. Full EditMode model timeout evidence remains a release blocker. The two prefab edits remain preserved locally and uncommitted.


## Final package and platform builds 2026-12-29

Committed source `279dae02ff8aec9cf134d732edae0b304c2d539f` was packaged and refreshed in the isolated clean Unity project. Core UPM SHA256: `d046947c838bd07a6e2a78c9d8ab67cb7e5751ec935d12b8c8766d659355c483`. The two pre-existing user prefab edits were preserved and package from committed HEAD contents.

Fresh Windows x64 standalone build passed the release validator with a current artifact timestamp and complete player: `ReleaseValidation/current/evidence/Windows-validation.json`, run `eb152565-c6df-4f5c-871b-62f738183634`. Fresh Android ARM64 IL2CPP APK passed archive CRC, Android manifest and ARM64 native library checks: `ReleaseValidation/current/evidence/Android-validation.json`, run `dde6482f-1ae3-4668-aa65-f6c7aa4de6fd`, APK SHA256 `cfe645f32faaeb8c4ee03ff46393bcbc6fcc889fe862cd082378d9365efc8830`. No physical headset/device run was performed.

The final clean install, Windows and Android package gates are validated for this archive. Full EditMode acceptance remains failed on the earlier exact-runtime source snapshot with six local Ollama deadlines and one stale audio assertion; that audio assertion was corrected and focused cases passed. The two added non-live Quick Builder/manager tests pass on the final archive, but the full EditMode suite has not been rerun after these Editor/test-only changes. The model deadlines remain unresolved. Full capability/template/interface/approach acceptance is incomplete, so checkpoint release bundle and GitHub push are still forbidden by the mandatory gate. No push occurred. `main`, `v0.1.0`, protected projects and the two local user prefab edits remain preserved.


Final exact-package PlayMode result: on source commit `279dae02ff8aec9cf134d732edae0b304c2d539f`, core UPM SHA `d046947c838bd07a6e2a78c9d8ab67cb7e5751ec935d12b8c8766d659355c483`, the clean-project full PlayMode suite passed 9/9 with zero skips. Evidence `ReleaseValidation/current/evidence/playmode-final-package-20261229-120624`.

## Current execution update 2026-12-29 — live Ollama diagnosis and candidate regression

The live timeout investigation ran against the installed local Ollama service without changing model choice or timeout values. Direct cold qwen3:4b `/api/chat` completed in 12.58 s: Ollama reported 9.12 s model load, 0.114 s prompt evaluation, and 3.25 s generation (313 tokens). The exact previously failing two-request Qwen Unity test then passed in isolation (1/1). A separate protected Unity test process targeting `C:\AC_Remote_XR\Unity` was observed during this investigation; it was left untouched.

`OllamaLlmProvider` now parses Ollama load, prompt-evaluation, and generation durations for streaming and non-streaming responses. `WorkflowRunner` exposes them in `WorkflowExecutionResult`; token/latency records and Monitoring & Diagnostics display the component durations. A local HTTP contract test verifies ns-to-ms conversion. The live Qwen test asserts telemetry propagation in both modes. Deadlines and model settings were not increased or replaced.

Exact candidate core UPM archive: `ReleaseValidation/current/packages/com.xrai.toolkit.core-0.1.0-telemetry-live-20261229.tgz`, SHA256 `282967b6cb11a96d4cead6ac61b6b25e4cd19fa9aaddf27cf2d4171e6c73d895`. In isolated project `CleanUnityProject-TelemetryLive`, full EditMode passed 312/312, zero failures/skips (52.24 s); full PlayMode passed 9/9, zero failures/skips. Live Qwen passed 1/1 with first call 4.624 s load, 0.124 s prompt evaluation, 2.475 s generation and second call 0.029 s load, 0.042 s prompt evaluation, 2.196 s generation. The prior seven failures did not reproduce with this run; their exact cause is not established, so keep the prior failure evidence and do not claim a proven root cause.

The same archive produced a Windows x64 player (Unity exit 0, 42.51 s) and an Android ARM64 IL2CPP APK (Unity exit 0, 155.89 s, 28,364,678 bytes, SHA256 `89ae9e6a62a76d78d473d1e7f29dd635341d92404fc594d63dff6b6aa557f2d9`; six ARM64 native libraries and APK CRC verified). No physical Android/XR device execution. Python tooling tests passed 23/23. Detailed entries are in `Documentation/CURRENT_ACCEPTANCE.json`.

These are fresh package regression and platform results, not completion of the 124/13/17/4 functional acceptance. The ledger remains at zero fully accepted capabilities and production-ready remains false. The candidate source edits are uncommitted; both user prefab edits remain untouched. No package release or GitHub push occurred.

## Post-commit continuation 2026-12-29

Committed the tested inference timing change as `57e040ab7078173fce15ae9d2926475e3771a2de` (`feat: expose Ollama inference phase timings`). Only the ten intended source/test/spec/ledger files were committed; `Chat_Panel.prefab` and `Floating_Assistant.prefab` remain the two untouched uncommitted user edits.

The repository packager regenerated the core, VR Builder, and XRIT archives from this commit. Core archive SHA256 remains `282967b6cb11a96d4cead6ac61b6b25e4cd19fa9aaddf27cf2d4171e6c73d895`, byte-identical to the tested candidate. XRIT adapter package SHA256 `6b0af805172ec4612a6f7c2317b2a986b8d3882a653bb39b9eb4c6a1449da0ab` passed 10/10 PlayMode integration tests with the current core; no physical XR device was used. `Documentation/CURRENT_ACCEPTANCE.json` now has 24 run records and uses the five requested status values; current counts: 74 PARTIAL, 49 IMPLEMENTED_UNVERIFIED, 1 NOT_IMPLEMENTED, 0 VERIFIED, 0/124 fully accepted. It also records that 13 templates, 17 managers and four approaches are not yet fully accepted.

External acceptance limitations recorded: credentialed cloud-provider tests; licensed Mindport VR Builder dependencies in the isolated project; and physical XR device execution. These do not excuse unfinished local implementation. No GitHub push or production release has occurred because functional release gates remain unmet.

The machine-readable ledger now has distinct rows for all 124 requirements, all 13 templates, all 17 management interfaces, all four approaches, and ten release gates. It attaches exact passing method names to individually covered partial capabilities, including prompt-prefix caching TTL, retrieval precision/recall, multi-hop graph retrieval, supervisor per-agent memory, gesture thresholds, wake-word matching, audio normalization, lip sync, tool/rate limiting, and retention. These focused checks do not expand the fully accepted count. The three named application workflows and other templates remain PARTIAL because template graph validity is not template feature execution. Current requirement status counts are 74 PARTIAL, 49 IMPLEMENTED_UNVERIFIED, 1 NOT_IMPLEMENTED (D10 image generation provider), 0 VERIFIED; accepted capabilities/templates/managers/approaches remain 0/124, 0/13, 0/17, 0/4.
## Agent Manager template integration 2026-12-29

The Agent Manager now displays the runtime `AgentTemplateRegistry`, adds the selected reusable role to a saved `XraiAgentManagerProfileAsset`, saves it through Unity AssetDatabase, and rejects duplicate or unknown template IDs. Candidate core archive SHA256 `183337759698b3c8b4a440600f18c579d0afb64a81a39bbb16e929374303c661` passed the clean-project full EditMode suite 313/313 and PlayMode 9/9; the focused profile create/reload/duplicate test passed 1/1. Ledger rows C12 and M04 now reference this specific test.

The previous Windows/Android player and XRIT adapter evidence used the prior core archive SHA `282967b6cb11a96d4cead6ac61b6b25e4cd19fa9aaddf27cf2d4171e6c73d895`. The runtime code was unchanged by this Editor-only change, but final release evidence must be regenerated against the new archive hash before it can be used as final-artifact evidence. The new Agent Manager code and ledger update are not yet committed in this checkpoint.
## Semantic RAG acceptance refresh — 2026-12-29

Packaged current development source to core UPM archive SHA256 `c54d371bc68eeb04ac9b04ad3b50574ba664b774c483bebc61e03a39f5f1a4d5` and refreshed the isolated clean Unity project. Focused `RagSemanticAnswerEvaluatorTests` passed 7/7, including wrong-answer rejection, missing numeric fact, failed retrieval status, unresolved citation, actual workflow dataset execution, and embedding outage. The single live local Ollama qwen3:4b + all-minilm:22m hybrid RAG acceptance test passed 1/1. Evidence: `ReleaseValidation/current/evidence/focused-rag-semantic-recheck-20261229` and `focused-live-rag-semantic-recheck-20261229`.

This verifies semantic answer and grounding evaluation behavior. It does not close the broader B16/J04 metric scope, the 124/13/17/4 acceptance queue, release gates, or manual interactive Unity editor acceptance. No full baseline suite was repeated.

The existing live RAG case now executes through `XraiAdvancedManagementOperations.EvaluateRagWorkflowAsync` with a serialized `WorkflowAsset` and an `EmbeddingProviderProfileAsset`. This replaces the lower-level direct evaluator call; the focused manager integration passed 1/1 on archive SHA256 `1478b68db191f8e08189e1e4945de7e6ff8d6eeaa329e2e4208c1c4629ce92e1`, evidence `ReleaseValidation/current/evidence/evaluation-manager-live-rag-20261229/results.xml`. No extra LLM call was added.

## Exact-package RAG and management evidence refresh — 2026-12-29

The final focused acceptance archive SHA256 is `46bb53462df80e5056e843520174c843d949db49ebeaef2de8c1145c2b3613a6`. Its semantic evaluator tests passed 7/7, its saved WorkflowAsset Evaluation Manager path passed against live qwen3:4b/all-minilm:22m 1/1, and `XraiAdvancedManagementOperationsTests` passed 9/9. Results are recorded under `ReleaseValidation/current/evidence/rag-semantic-evaluator-final-20261229`, `evaluation-manager-live-rag-clean-20261229`, and `advanced-management-operations-clean-20261229`. A transient test-source `\\n` artifact was removed; the final source archive was rebuilt and these results came from that corrected archive. Full release acceptance remains 0; criterion-level verified count remains 6/124.

## Focused functional acceptance continuation — 2026-12-29

Continued from the current package without rerunning baseline suites. The exact core archive remained `1b0240d70f53e07584e3fa182464b99c7f5fe847f8c6ca16d58c14c9a94b560a` while tests ran from the isolated `CleanUnityProject` PackageCache:

- `XraiThreeTemplatesE2ETests`: 5/5. The suite includes seven distinct local Ollama template workflows with local lexical RAG evidence checks, vision/multi-agent/API feature execution paths, and industrial/event structured action execution with per-request human approval.
- Voice assistant unavailable-speech boundary: 4/4; fallback must be explicit. No credentialed TTS or physical audio hardware was claimed.
- `RagSemanticAnswerEvaluatorTests`: 7/7, including wrong-answer and retrieval-failure rejection.
- Saved workflow Evaluation Manager semantic RAG: 1/1 against local qwen3:4b and all-minilm:22m. Answer semantics, required critical fact, evidence support and source citations passed.
- `XraiAdvancedManagementOperationsTests`: 9/9.
- Quick Builder persisted application asset: 1/1.
- SDK + natural-language-assisted workflow proposal/save/reload/live local execution: 4/4.
- Packaged scene/GameObject PlayMode execution: 2/2, including the local Ollama path.
- Template registry and event routing: 3/3, including all 13 registered graphs validating.

Evidence is in `ReleaseValidation/current/evidence/templates-complete-20261229/` and is indexed in `Documentation/CURRENT_ACCEPTANCE.json` against the exact archive hash above. This is stronger functional evidence but it does not close all 124 capabilities, all 13 templates’ full scope, 17 complete management interfaces, or all four approaches. Partial rows remain partial; fully accepted requirement count remains 0. Manual interactive Unity editor UI verification, licensed VR Builder package verification, physical XR/audio device execution, credentialed cloud services, broad sustained-load security/performance and final GitHub release installation remain incomplete. No publication was made.

Additional exact-package functional checks also passed: `XraiManagementOperationsTests` 15/15, `XraiProfilePersistenceTests` 11/11, and `XraiServiceManagerLifecycleTests` 5/5. These exercised memory inspect/export/delete/redaction, provider discovery and honest failure states, profile asset save/reload, service readiness and launch safety. Their XML evidence and scoped notes are now in the ledger under the same current package hash. They do not complete provider-wide recovery, every manager UI, interactive manual editor flow, or physical device/service acceptance.

Production hardening was continued on the same package: workflow security/approval boundaries passed 6/6, unified dispatcher integration 1/1, and architecture hardening 4/4. These check allowlists, request-bound approval, cancellation, untrusted vision context, typed ports, explicit fallback, and duplicate-action prevention. The full security gate remains PARTIAL because the wider injection/privacy/retention and sustained-load matrix is not covered.

Capability reconciliation corrected current evidence: OpenAI image-generation adapter/service protocol tests passed 8/8 (mock HTTP handler, no credentialed live generation claim), persistent memory mutation/reload tests passed 4/4, and workflow usage/PII integration passed 2/2. G09 now meets its full stated inspect/edit/export/delete, persistence, redaction and isolation obligation and is marked VERIFIED on the exact package; criterion-level verified capabilities are 7/124. D10 remains PARTIAL pending live credentialed generation and editor/workflow asset persistence.

## OCR and image-service implementation continuation — 2026-12-29

Added a bounded shared image-generation service boundary (accepted image MIME types, nonempty payload, 32 MiB cap), with focused regressions. Implemented reusable OCR provider registry/service, Vision-provider adapter and source-attributed scanned PDF/raster ingestion. Knowledge profiles serialize OCR provider IDs; the existing Vision Manager persists endpoint/task/credential-variable configuration; a scene-owned `OcrProviderRuntimeBinding` recreates and releases the runtime service across Unity lifecycle; RAG workflow execution uses it for configured scanned images and falls back to OCR for scanned PDFs after native text extraction fails.

Exact current core UPM archive: `69f2f7d07c34dbd04c6adeef5dbbe772ba59aef9124b6b7079c293be69c2f893`. Clean-package OCR-to-RAG tests passed 5/5, image service 3/3, OpenAI image adapter 6/6, advanced profile/manager operations 9/9, and packaged scene/GameObject PlayMode 2/2. Windows x64 and Android ARM64 IL2CPP build stages passed against this package. Android physical device execution remains unverified.

The OCR functional tests use an injected vision provider. No OpenAI/OCR credentials are present, so live image generation and external OCR recognition remain separate blocked checks. All capability/template/manager/approach release criteria remain incomplete except criterion-level verified capabilities now 7/124 (G09); full-release acceptance remains 0. The current exact package has not had the full EditMode and PlayMode suites rerun after this runtime change. The candidate is not published.

## Current exact-package regression and template execution — 2026-12-29

The refreshed core UPM package SHA256 is `38669d2dd8944731f60582c77dbbe76c2cbc6e22c807c1982a2649a3871c04ae`. Its isolated clean-project EditMode suite passed 337/337 and PlayMode passed 11/11. The added `voice_assistant` template test executes both explicit text fallback and the registered speech workflow through local STT/TTS HTTP fixtures, verifies the transcript, synthesized WAV, and audio-ready trace. All 13 registered templates now have exact-package runtime evidence recorded in the acceptance ledger, including the documented test-provider or optional-speech scope for each.

The same exact package passed Windows x64 standalone and Android ARM64 IL2CPP APK builds. Android device execution remains unverified. This closes the clean UPM install/test gate only; it does not promote templates or capabilities based on aggregate test success. The acceptance ledger remains 7/124 verified capabilities and 0 fully accepted requirements. Security/performance breadth, editor GUI operation through a human-visible desktop session, some credentialed providers, licensed VR Builder dependencies, physical-device execution, and public GitHub installation remain outstanding. No release was published.

## Exact-package model routing and live acceptance — 2026-12-29

Added request-level provider route hints and provider route profiles. The router now filters hard capability/task/quality/cost/latency constraints, ranks by balanced/quality/latency/cost objective, updates expected latency from observed requests and falls back in ranked order. Saved `WorkflowNode` graphs can enable the shared router, set their route objectives and expose selection/fallback in runtime results and traces. The visual node inspector surfaces these settings and states that the host must register providers before Play. No provider is silently injected when the chain is empty.

Exact core UPM archive SHA256 `36bceecda496cf8192799b665e5de1bab76b9cbbf2a66548afaa3a3c0c806dc9`: clean-install EditMode 348/348, PlayMode 12/12, Windows x64 build passed, Android ARM64 IL2CPP APK passed (28,420,634 bytes; SHA256 `af18aa39fceca3ae36cecb749821ac9b95af7fb69ec3917172fd2f6f6b8872b2`), XRIT software adapter 10/10. The saved-workflow routing test selects the configured low-cost provider through `WorkflowRunner` and checks result/trace telemetry.

Fresh exact-package live Unity acceptance passed 9/9 with local Ollama qwen3:4b and all-minilm:22m, all four live FAISS/Chroma/Qdrant/pgvector services, local CPU Kokoro/Faster Whisper, and real DOCX/HTML/PDF parser workflows. All Python service tests also passed 35/35 with zero skips under a fresh isolated pgvector cluster, including 20 concurrent upserts, database outage and restart persistence. Unit Python service tests passed 35 with one optional-vector skip when run without a pgvector DSN.

Semantic RAG remains strict. The same exact evidence prompt made `llama3.2:3b` falsely abstain on the directly retrieved blue lantern fact; a direct Ollama request reproduced the limitation. qwen3:4b answered the fact correctly, and the full live workflow/component tests passed with qwen. The llama abstention remains a recorded model-quality failure, not a passing result.

Latest evidence and release-gate hashes are recorded in `Documentation/CURRENT_ACCEPTANCE.json`. Criterion statuses remain unchanged unless their full derived obligation is met: verified capabilities 7/124; accepted templates 0/13, management interfaces 0/17, approaches 0/4; production readiness false. The `LlmProviderRouteProfile` currently requires host registration; saved provider-chain persistence in Provider Manager remains open. Other mandatory gaps include broad prompt-injection/privacy/rate/retention and sustained-load acceptance, licensed VR Builder integration, credentialed cloud-provider runs, actual microphone/speaker/headset/Android-device execution, visible interactive Unity editor acceptance and all remaining per-ID/template/interface/approach obligations. No GitHub publication occurred.
