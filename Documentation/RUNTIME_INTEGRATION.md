# Current framework runtime integration

This guide describes the development branch. The protected `v0.1.0` tag is an earlier developer preview and does not contain these changes. The development packages remain acceptance pending; use the local package artifacts identified in `ReleaseValidation/current/package-manifest.json` when reproducing validation.

## Install the actual local package

In Unity6000.3.5f2, use Package Manager **Add package from tarball** and select `ReleaseValidation/current/packages/com.xrai.toolkit.core-0.1.0.tgz`. Install into a new project without copying the development project's Assets, Library or ProjectSettings. The core package requires neither Python nor a database. The separate VR Builder adapter needs its documented licensed prerequisites; the XR Interaction Toolkit adapter requires the pinned XRIT dependency. An identical version string does not prove identical package contents: record the manifest SHA256.

## Configure providers

Use `ollama`, `openai_compatible`, `gemini`, `claude` or `azure_openai` as the workflow's provider mode, matching the mode offered by its Inspector. Configure the model/deployment and endpoint explicitly. Cloud credentials come from the environment variable named in configuration; asset files contain the variable name only. Azure also requires the API version. A discovery result only proves the model-list protocol succeeded; it does not prove generation or account access. Live cloud account acceptance is separate from protocol tests.

Direct components use `AiAssistantComponent.ConfigureProvider` and `AskAsync`. Retain the task and handle failed, cancelled and clarification statuses. `CancelActiveRequest` covers both attached knowledge retrieval and generation; superseded or destroyed components suppress late callbacks. Model providers must cooperate with cancellation to release their underlying work.

## Parse and retrieve documents

Local text formats work without an optional backend. For DOCX, HTML and compressed text PDFs, start the optional processing service using its isolated requirements and set a RAG node's **Optional Document Parser URL** to its `/ingest/document` endpoint. Set **Parser Credential Environment Variable** to the name containing its configured token. The service receives only the explicitly selected document, with a12MiB client upload limit. Remote endpoints require HTTPS; loopback HTTP is supported. Parsing errors produce failed ingestion, with no fabricated text. Scanned documents require an actual OCR provider and are not made readable by text parsing alone.

For scanned PNG/JPEG/WebP files and PDFs that the text parser cannot extract, configure an `XraiVisionManagerProfileAsset` for a live vision/OCR endpoint and set its bearer-token environment-variable name if required. In the Knowledge Base & RAG Manager, select that Vision profile, set the Knowledge profile's OCR Provider ID to the same provider ID, and use **Add OCR Runtime Binding to Selected GameObject**. The scene component owns the provider client and recreates the OCR service at runtime; it clears/disposes the service when disabled or destroyed. RAG nodes use OCR only when their saved Knowledge profile has a provider ID. Images go directly through OCR; PDFs try native text extraction first and then use OCR after a failed extraction. Extracted text returns to the normal chunk/source-attribution/retrieval pipeline. No OCR model or credential is bundled. The current automated OCR-to-RAG test uses an injected provider; configure a real endpoint and credential separately for live recognition acceptance.

The workflow routes extracted text through the same chunking and citation pipeline before lexical/semantic/hybrid retrieval or external vector indexing. Empty parser configuration selects the existing local parser. No parsing fallback silently substitutes model-generated content.

## Image generation

The SDK exposes `ImageGenerationProviderRegistry`, `ImageGenerationService`, and `OpenAiImageGenerationProvider`. Register a provider, call `GenerateAsync` with a prompt and supported dimensions, and retain the returned PNG bytes/MIME type in the host's chosen Unity asset workflow. The OpenAI adapter reads `XRAI_OPENAI_API_KEY` at request time; no raw key belongs in a profile or source file. The shared service rejects empty bytes, unsupported image MIME types, and results over 32 MiB. Live credentialed generation and generated-asset persistence are not covered by the current automated protocol tests.

External vector mode configures collection, engine, vector service, embedding endpoint/model and credential variable. Index explicitly before retrieval. Metadata filters constrain selection before top-k; they do not authorize access. Server-side caller/document permissions remain a separate deployment requirement. Lexical query expansion and overlap reranking are deterministic text operations, not cross-encoder inference. Evidence character limits preserve document/chunk citation fields.

## Approve tools and actions

Native tool execution is opt-in for supported Ollama/OpenAI-compatible providers. Register a handler with an argument schema and explicitly allow its execution. Advertising a tool is not authorization. Configure bounded model rounds, calls and deadlines. A trusted host supplies `WorkflowRunner.ToolApprovalHandler` when a handler requires confirmation. The callback must collect actual user approval for the specific call; never approve merely because a model requested the tool. Unity action tools require the trusted host synchronization context documented by native-tool policy.

For structured approved actions, the host's `WorkflowRunner.ActionApprovalHandler` returns a token issued by the active dispatcher's `AuthorizationService` after user confirmation. Tokens bind request, action, target and parameters and are consumed once. Serialized workflow confirmation flags do not authorize execution. Model output must never issue its own token. A handler that times out or fails after beginning a side effect requires state inspection before retry; automatic replay is unsafe.

## Optional local services

Use `Services/VoiceServices/setup_voice.py` with its manifests to create a new owned environment/model directory. Requests never download voice models. The health response distinguishes running service from loaded/ready engines. Use `Services/PgvectorValidation` only for a new isolated validation cluster, preserving existing PostgreSQL services. Keep models, data, credentials and environments outside source distributions.

The current acceptance evidence distinguishes real CPU voice synthesis/recognition, live Python database tests, Unity runtime checks and physical microphone/headset execution. A passing APK build establishes compilation/packaging, not headset compatibility. Consult `AUTONOMOUS_RESUME.md` and `CURRENT_ACCEPTANCE.json` for remaining requirement-level gates.

## Source-attributed graph retrieval and cross-encoder ranking

RAG `graph` mode reads a selected JSON array of `KnowledgeGraphFact` values with required `Subject`,`Predicate`,`Object`,`DocumentId`,`ChunkId` and optional source title/page. Explicit user-provided facts become attributable evidence; no model-created edges are invented. Traversal is bounded to1–4hops/10000facts. Metadata filters apply before seed selection and traversal. This is local neighborhood retrieval, not automatic entity/relation extraction from arbitrary prose. Five targeted runtime/filter/persistence/cancellation tests passed under `evidence/focused-management-20261229-070045`.

An optional cross-encoder base URL and credential variable on the RAG node enable actual pairwise model reranking. Candidate retrieval expands before ranking; identity/citation fields and trusted metadata restrictions are retained, then the context budget is applied. Errors fail rather than substitute lexical overlap. Actual Unity/client/pipeline acceptance against the separately provisioned ONNX service passed under `ReleaseValidation/current/RerankUnityAcceptanceCorrected/evidence/acceptance.json`. Its model logits are not calibrated relevance probabilities. Broad retrieval-quality evaluation and full workload/security gates remain separate.

Model-based query rewriting/decomposition is explicitly configured separately from deterministic lexical expansion. The local planner default is `llama3.2:3b`, verified with bounded JSON output. The tested `qwen3:4b` JSON-planner request failed with the local server's token-repeat error; this is recorded instead of silently substituting another model. Existing saved configurations keep their selected model. The single affected live planner recheck passed under `evidence/focused-management-20261229-065233`.

### Scene camera vision workflow

A saved Vision Assistant can now execute from `RuntimeWorkflowRunner` without a process-wide static callback. In the Vision & Multimodal Manager, select a saved Vision Manager profile and Workflow Asset, then use **Attach Vision Workflow, Provider and Camera to Selected GameObject**. The selected object’s Camera is used when present; otherwise the active scene’s `Camera.main` is assigned. During Play, the runner captures a bounded PNG frame, sends it to the configured HTTPS or loopback HTTP vision endpoint, and adds the returned summary, OCR text, or detections to the model context. Missing camera/provider configuration fails the workflow with a visible error. The image request is capped at 20 MiB. Camera hardware and credentialed third-party service checks remain independent acceptance items.

### Request-level model routing

The shared runtime dispatcher accepts optional `AiQueryRequest.Routing` hints. Register each provider with an `LlmProviderRouteProfile` describing quality (0–5), expected latency in milliseconds, cost per1K tokens, supported task types, and vision/tool-calling capabilities. A request may then set `TaskType`, `Objective` (`balanced`, `highestquality`, `lowestlatency`, or `lowestcost`), capability requirements and maximum cost/latency. The router filters providers that violate hard constraints, ranks the remaining providers, and tries them in ranked order until one succeeds. Failed attempts include provider name, measured latency and error in the returned trace. With no routing hints, providers retain their configured order. These declared quality/cost values are host estimates; configure them from measured provider data and avoid treating them as billing statements.

The visual workflow inspector exposes the same options on an LLM node under **Use Shared Provider Router**. The host must register the enabled providers with `WorkflowRunner.GlobalLlmRouter` before workflow execution. Routed workflow nodes run nonstreaming and report the selected provider and fallback state in `WorkflowExecutionResult` and node traces. If no registered provider satisfies the configured constraints, the node fails visibly.

```csharp
dispatcher.LlmRouter.AddProvider(provider, new LlmProviderRouteProfile
{
    QualityScore = 4.5,
    ExpectedLatencyMs = 900,
    CostPer1KTokens = 0.2,
    SupportsVision = true,
    TaskTypes = new List<string> { "inspection", "chat" }
});

var request = new AiQueryRequest
{
    Question = "Read the gauge value",
    Routing = new AiRoutingHints
    {
        TaskType = "inspection",
        Objective = "lowestlatency",
        RequireVision = true,
        MaximumCostPer1KTokens = 1.0
    }
};
LlmRoutedResponse result = await dispatcher.LlmRouter.ExecuteWithFallbackAsync(request, cancellationToken);
```
