using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Prompts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Safety;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Runtime.Workflow
{
    public sealed class WorkflowTraceEntry
    {
        public string NodeId { get; set; } = string.Empty;
        public string NodeTitle { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty; // Succeeded | Failed | Skipped
        public double DurationMs { get; set; }
        public string Details { get; set; } = string.Empty;
    }

    public sealed class WorkflowExecutionResult
    {
        public string RequestId { get; set; } = string.Empty;
        public string SubmittedQuestion { get; set; } = string.Empty;
        public string QuestionSource { get; set; } = string.Empty;
        public string ProviderMode { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string SceneIdentity { get; set; } = string.Empty;
        public WorkflowLifecycleState LifecycleState { get; set; } = WorkflowLifecycleState.Idle;
        public WorkflowErrorCategory ErrorCategory { get; set; } = WorkflowErrorCategory.None;
        public bool Succeeded { get; set; }
        public string Answer { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
        public string RawResponseJson { get; set; } = string.Empty;
        public string CapturedContextSummary { get; set; } = string.Empty;
        public string MemorySummary { get; set; } = string.Empty;
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public double TotalDurationMs { get; set; }
        public StructuredAiPayload StructuredPayload { get; set; }
        public byte[] SynthesizedAudioWav { get; set; }
        public List<WorkflowTraceEntry> Traces { get; } = new List<WorkflowTraceEntry>();
        public List<KnowledgeEvidence> Citations { get; } = new List<KnowledgeEvidence>();
    }

    public static class WorkflowValidator
    {
        public static WorkflowValidationReport Validate(WorkflowGraph graph)
        {
            var report = new WorkflowValidationReport();
            if (graph == null)
            {
                report.Errors.Add("Workflow graph is null.");
                return report;
            }
            if (graph.Nodes == null || graph.Nodes.Count == 0)
            {
                report.Errors.Add("Workflow has no components. Drag at least an LLM component onto the canvas.");
                return report;
            }

            var nodeMap = new Dictionary<string, WorkflowNode>(StringComparer.Ordinal);
            foreach (WorkflowNode n in graph.Nodes)
            {
                if (n == null || string.IsNullOrWhiteSpace(n.NodeId))
                {
                    report.Errors.Add("Encountered a node without a valid NodeId.");
                    continue;
                }
                nodeMap[n.NodeId] = n;
                ComponentNodeDefinition def = WorkflowComponentRegistry.Find(n.NodeType);
                if (def == null)
                {
                    report.Errors.Add($"Unknown component type '{n.NodeType}'.");
                    continue;
                }
                if (!def.IsAvailable)
                {
                    report.Errors.Add($"'{def.DisplayName}' is currently unavailable: {def.UnavailableReason}");
                }
                if (n.NodeType == "llm")
                {
                    if (string.IsNullOrWhiteSpace(n.Model) && !string.Equals(n.ProviderMode, "mock", StringComparison.OrdinalIgnoreCase))
                        report.Errors.Add("LLM node requires a Model name.");
                    if (!string.Equals(n.ProviderMode, "mock", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(n.EndpointUrl))
                        report.Errors.Add("LLM node requires an Endpoint URL.");
                }
                if (n.NodeType == "rag" && n.RetrievalMode != "external_rag" && !string.IsNullOrWhiteSpace(n.DocumentPath) && !File.Exists(n.DocumentPath))
                {
                    report.Errors.Add($"RAG document not found: '{n.DocumentPath}'.");
                }
                if (n.NodeType == "rag" && n.RetrievalMode == "external_rag" && !string.IsNullOrWhiteSpace(n.VectorServiceUrl))
                {
                    if (!Uri.TryCreate(n.VectorServiceUrl, UriKind.Absolute, out var vectorUri) ||
                        (vectorUri.Scheme != Uri.UriSchemeHttp && vectorUri.Scheme != Uri.UriSchemeHttps))
                        report.Errors.Add("External RAG needs an HTTP(S) vector service URL.");
                    if (string.IsNullOrWhiteSpace(n.KnowledgeBaseId) || string.IsNullOrWhiteSpace(n.EmbeddingModel) ||
                        string.IsNullOrWhiteSpace(n.EmbeddingEndpointUrl))
                        report.Errors.Add("External RAG needs a collection, embedding endpoint and model.");
                }
                if (n.NodeType == "input_router")
                {
                    string rMode = (n.InputRoutingMode ?? "automatic").Trim().ToLowerInvariant();
                    if (rMode != "automatic" && rMode != "text_only" && rMode != "voice_only")
                    {
                        report.Errors.Add($"Input Router has invalid routing mode '{n.InputRoutingMode}'.");
                    }
                    bool hasText = graph.Edges.Any(e => e.ToNodeId == n.NodeId && e.ToPortId == "text_query_in");
                    bool hasVoice = graph.Edges.Any(e => e.ToNodeId == n.NodeId && e.ToPortId == "voice_query_in");
                    if (rMode == "voice_only" && !hasVoice)
                    {
                        report.Errors.Add("Input Router in Voice Only mode requires a Speech to Text node connected to Voice Query.");
                    }
                    if (!hasText && !hasVoice)
                    {
                        report.Warnings.Add("Input Router has no connected Text Query or Voice Query input.");
                    }
                }
            }

            if (!graph.Nodes.Any(n => n != null && (n.NodeType == "llm" || n.NodeType == "multi_agent")))
            {
                report.Errors.Add("Workflow must include at least one LLM or Multi-Agent component to execute.");
            }

            foreach (WorkflowEdge e in graph.Edges ?? Enumerable.Empty<WorkflowEdge>())
            {
                if (!nodeMap.TryGetValue(e.FromNodeId, out WorkflowNode from) ||
                    !nodeMap.TryGetValue(e.ToNodeId, out WorkflowNode to))
                {
                    report.Errors.Add($"Edge '{e.EdgeId}' references a missing node.");
                    continue;
                }
                if (!WorkflowComponentRegistry.ArePortsCompatible(from.NodeType, e.FromPortId, to.NodeType, e.ToPortId))
                {
                    report.Errors.Add($"Incompatible connection from '{from.Title}.{e.FromPortId}' to '{to.Title}.{e.ToPortId}'.");
                }
            }

            // Enforce single-value input port cardinality
            foreach (var grp in (graph.Edges ?? Enumerable.Empty<WorkflowEdge>()).GroupBy(e => (e.ToNodeId, e.ToPortId)))
            {
                if (grp.Count() <= 1) continue;
                if (nodeMap.TryGetValue(grp.Key.ToNodeId, out WorkflowNode toNode))
                {
                    PortDefinition portDef = WorkflowComponentRegistry.FindPort(toNode.NodeType, grp.Key.ToPortId);
                    if (portDef != null && !portDef.AllowMultiple)
                    {
                        report.Errors.Add($"Single-value input port '{toNode.Title}.{portDef.DisplayName}' has {grp.Count()} conflicting connections. Use an Input Router or remove extra edges.");
                    }
                }
            }

            if (HasCycle(graph))
            {
                report.Errors.Add("Workflow graph contains a cycle. Remove circular connections before running.");
            }

            return report;
        }

        private static bool HasCycle(WorkflowGraph graph)
        {
            var nodeMap = graph.Nodes.ToDictionary(n => n.NodeId, n => n, StringComparer.Ordinal);
            var adj = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (WorkflowNode n in graph.Nodes) adj[n.NodeId] = new List<string>();
            foreach (WorkflowEdge e in graph.Edges ?? Enumerable.Empty<WorkflowEdge>())
            {
                // Memory.response_in is a post-response commit edge, not a pre-inference data dependency
                if (nodeMap.TryGetValue(e.ToNodeId, out WorkflowNode toNode) &&
                    toNode.NodeType == "memory" && e.ToPortId == "response_in")
                {
                    continue;
                }
                if (adj.ContainsKey(e.FromNodeId) && adj.ContainsKey(e.ToNodeId))
                    adj[e.FromNodeId].Add(e.ToNodeId);
            }

            var state = new Dictionary<string, int>(StringComparer.Ordinal); // 0=unvisited, 1=visiting, 2=done
            foreach (string id in adj.Keys)
            {
                if (DfsCycle(id, adj, state)) return true;
            }
            return false;
        }

        private static bool DfsCycle(string nodeId, Dictionary<string, List<string>> adj, Dictionary<string, int> state)
        {
            state.TryGetValue(nodeId, out int s);
            if (s == 1) return true;
            if (s == 2) return false;
            state[nodeId] = 1;
            foreach (string next in adj[nodeId])
            {
                if (DfsCycle(next, adj, state)) return true;
            }
            state[nodeId] = 2;
            return false;
        }
    }

    public static class WorkflowRunner
    {
        /// <summary>
        /// Optional VR Builder adapter hook registered by com.xrai.vrbuilder.toolkit without core dependency.
        /// </summary>
        public static Func<WorkflowNode, WorkflowExecutionResult, CancellationToken, Task<bool>> VrProcedureHook { get; set; }

        /// <summary>Single unified runtime service dispatcher shared by WorkflowRunner and RuntimeWorkflowRunner.</summary>
        public static WorkflowRuntimeServiceDispatcher Dispatcher { get; set; } = new WorkflowRuntimeServiceDispatcher();

        /// <summary>Shared runtime token usage and cost tracker updated on every LLM workflow execution.</summary>
        public static TokenUsageAndCostTracker GlobalCostTracker { get; set; } = Dispatcher.CostTracker;

        /// <summary>Shared runtime action authorization service for single-use expiring approval tokens.</summary>
        public static ActionAuthorizationService GlobalAuthorizationService { get; set; } = Dispatcher.AuthorizationService;

        /// <summary>Shared runtime tool & MCP registry for authorized tool execution.</summary>
        public static XraiToolRegistry GlobalToolRegistry { get; set; } = Dispatcher.ToolRegistry;

        /// <summary>Optional global LLM router/fallback service.</summary>
        public static LlmRouterAndFallbackService GlobalLlmRouter { get; set; } = Dispatcher.LlmRouter;

        /// <summary>Shared semantic and episodic memory store for workflow sessions.</summary>
        public static SemanticEpisodicMemoryStore GlobalSemanticMemory { get; set; } = Dispatcher.Memory;

        /// <summary>When true, trace details recorded by WorkflowRunner are redacted via PiiRedactionService.</summary>
        public static bool EnablePiiRedaction { get; set; } = Dispatcher.EnablePiiRedaction;

        /// <summary>Optional handler for vision_input nodes invoking HttpVisionProviderClient or another IVisionProvider.</summary>
        public static Func<WorkflowNode, string, CancellationToken, Task<string>> VisionHandler { get; set; }

        /// <summary>Optional tool ID override executed by api_connected nodes via Dispatcher.ToolRegistry.</summary>
        public static string DefaultApiToolId { get; set; } = string.Empty;

        public static async Task<WorkflowExecutionResult> ExecuteAsync(
            WorkflowGraph graph,
            string promptOverride = null,
            Action<string> onTokenDelta = null,
            Action<WorkflowTraceEntry> onTrace = null,
            CancellationToken cancellationToken = default,
            byte[] audioOverrideWav = null)
        {
            string requestId = Guid.NewGuid().ToString("N");
            var result = new WorkflowExecutionResult
            {
                RequestId = requestId,
                SceneIdentity = WorkflowExecutionContext.CaptureActiveSceneIdentity(),
                LifecycleState = WorkflowLifecycleState.Validating
            };
            var totalSw = Stopwatch.StartNew();

            WorkflowValidationReport validation = WorkflowValidator.Validate(graph);
            if (!validation.IsValid)
            {
                result.LifecycleState = WorkflowLifecycleState.Failed;
                result.ErrorCategory = WorkflowErrorCategory.InvalidGraph;
                result.ErrorMessage = string.Join(" | ", validation.Errors);
                ToolkitDiagnosticRegistry.RecordEvent("WorkflowRunner", $"Validation failed: {result.ErrorMessage}");
                return result;
            }

            // Immutable configuration snapshot for the active request
            WorkflowNode multiAgentNode = graph.Nodes.FirstOrDefault(n => n.NodeType == "multi_agent");
            WorkflowNode visionNode = graph.Nodes.FirstOrDefault(n => n.NodeType == "vision_input");
            WorkflowNode apiNode = graph.Nodes.FirstOrDefault(n => n.NodeType == "api_connected");
            WorkflowNode anyLlmNode = graph.Nodes.FirstOrDefault(n => n.NodeType == "llm");

            if (multiAgentNode != null && anyLlmNode == null)
            {
                var maSw = Stopwatch.StartNew();
                string maQuery = !string.IsNullOrWhiteSpace(promptOverride)
                    ? promptOverride
                    : (graph.Nodes.FirstOrDefault(n => n.NodeType == "text_input")?.SampleInputText ?? string.Empty);
                result.SubmittedQuestion = maQuery;
                result.ProviderMode = "multi_agent";
                result.Model = "orchestrator";
                var maRes = await Dispatcher.ExecuteMultiAgentAsync(maQuery, $"ma-{requestId}", cancellationToken).ConfigureAwait(false);
                maSw.Stop();
                result.Succeeded = maRes.Succeeded;
                result.Answer = maRes.FinalOutput;
                result.ErrorMessage = maRes.FailureReason;
                result.LifecycleState = maRes.Succeeded ? WorkflowLifecycleState.Completed : WorkflowLifecycleState.Failed;
                RecordTrace(result, onTrace, multiAgentNode, maRes.Succeeded ? "Succeeded" : "Failed", maSw.Elapsed.TotalMilliseconds,
                    SanitizeTraceMessage($"Steps={maRes.Trace.Count}, Succeeded={maRes.Succeeded}"));
                totalSw.Stop();
                result.TotalDurationMs = totalSw.Elapsed.TotalMilliseconds;
                return result;
            }

            if (visionNode != null && VisionHandler != null)
            {
                var visSw = Stopwatch.StartNew();
                string obs = await VisionHandler(visionNode, promptOverride ?? string.Empty, cancellationToken).ConfigureAwait(false);
                visSw.Stop();
                RecordTrace(result, onTrace, visionNode, "Succeeded", visSw.Elapsed.TotalMilliseconds,
                    SanitizeTraceMessage($"ObservationChars={obs?.Length ?? 0}"));
                if (!string.IsNullOrWhiteSpace(obs))
                    result.CapturedContextSummary = string.IsNullOrWhiteSpace(result.CapturedContextSummary)
                        ? obs
                        : (result.CapturedContextSummary + "\n" + obs);
            }
            graph = WorkflowGraph.FromJson(graph.ToJson());
            result.LifecycleState = WorkflowLifecycleState.Running;

            WorkflowNode llmNode = graph.Nodes.First(n => n.NodeType == "llm");
            result.ProviderMode = llmNode.ProviderMode ?? string.Empty;
            result.Model = llmNode.Model ?? string.Empty;

            // 1. Authoritative Question Source (Input Router > Text Template > Playground > Voice/STT > Text Input)
            string queryText = null;
            WorkflowNode templateNode = FindConnectedUpstream(graph, llmNode.NodeId, "query_in", "text_template");
            string queryConsumerId = templateNode != null ? templateNode.NodeId : llmNode.NodeId;
            WorkflowNode routerNode = FindConnectedUpstream(graph, queryConsumerId, "query_in", "input_router");
            if (routerNode != null)
            {
                var rSw = Stopwatch.StartNew();
                string rMode = (routerNode.InputRoutingMode ?? "automatic").Trim().ToLowerInvariant();
                WorkflowNode routerTextNode = FindConnectedUpstream(graph, routerNode.NodeId, "text_query_in", "text_input");
                WorkflowNode routerSttNode = FindConnectedUpstream(graph, routerNode.NodeId, "voice_query_in", "speech_to_text");

                bool hasAudio = audioOverrideWav != null && audioOverrideWav.Length > 0;
                bool useVoiceBranch = rMode == "voice_only" || (rMode == "automatic" && hasAudio);

                if (useVoiceBranch)
                {
                    if (routerSttNode == null)
                    {
                        rSw.Stop();
                        RecordTrace(result, onTrace, routerNode, "Failed", rSw.Elapsed.TotalMilliseconds, "No Speech to Text node connected to Voice Query.");
                        result.ErrorMessage = "Input Router: Voice Query is not connected to a Speech to Text node.";
                        return result;
                    }
                    if (!hasAudio)
                    {
                        rSw.Stop();
                        RecordTrace(result, onTrace, routerNode, "Failed", rSw.Elapsed.TotalMilliseconds, "Voice Only mode requires recorded audio.");
                        result.ErrorMessage = "Input Router (Voice Only): No recorded voice audio provided.";
                        return result;
                    }

                    var sttSw = Stopwatch.StartNew();
                    var sttProvider = new RestSpeechToTextProvider(routerSttNode.SttEndpointUrl);
                    VoiceResult sttRes = await sttProvider.TranscribeAsync(new VoiceRequest
                    {
                        RequestId = requestId,
                        SessionId = llmNode.SessionId,
                        Language = routerSttNode.Language,
                        AudioWavBytes = audioOverrideWav
                    }, cancellationToken).ConfigureAwait(false);
                    sttSw.Stop();

                    if (!sttRes.Succeeded || string.IsNullOrWhiteSpace(sttRes.Transcript))
                    {
                        string sttErr = sttRes.Error?.Message ?? "Speech-to-Text returned empty transcript.";
                        RecordTrace(result, onTrace, routerSttNode, "Failed", sttSw.Elapsed.TotalMilliseconds, sttErr);
                        RecordTrace(result, onTrace, routerNode, "Failed", rSw.Elapsed.TotalMilliseconds, $"Voice branch failed: {sttErr}");
                        result.ErrorMessage = sttErr;
                        return result;
                    }

                    queryText = sttRes.Transcript.Trim();
                    result.QuestionSource = "Input Router (Voice)";
                    RecordTrace(result, onTrace, routerSttNode, "Succeeded", sttSw.Elapsed.TotalMilliseconds, $"Transcript: {queryText}");
                    rSw.Stop();
                    RecordTrace(result, onTrace, routerNode, "Succeeded", rSw.Elapsed.TotalMilliseconds, $"Mode={rMode} -> Voice Branch");
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(promptOverride))
                    {
                        queryText = promptOverride.Trim();
                        result.QuestionSource = "Input Router (Playground Text)";
                    }
                    else if (routerTextNode != null && !string.IsNullOrWhiteSpace(routerTextNode.SampleInputText))
                    {
                        var tSw = Stopwatch.StartNew();
                        queryText = routerTextNode.SampleInputText.Trim();
                        result.QuestionSource = "Input Router (Text Input)";
                        tSw.Stop();
                        RecordTrace(result, onTrace, routerTextNode, "Succeeded", tSw.Elapsed.TotalMilliseconds, $"Query: {queryText}");
                    }
                    else
                    {
                        rSw.Stop();
                        RecordTrace(result, onTrace, routerNode, "Failed", rSw.Elapsed.TotalMilliseconds, "No text query provided.");
                        result.ErrorMessage = "Input Router: No text query provided on Text Query or Playground.";
                        return result;
                    }

                    rSw.Stop();
                    RecordTrace(result, onTrace, routerNode, "Succeeded", rSw.Elapsed.TotalMilliseconds, $"Mode={rMode} -> Text Branch");
                }
            }
            else
            {
                WorkflowNode textInputNode = FindConnectedUpstream(graph, queryConsumerId, "query_in", "text_input");
                WorkflowNode sttNode = FindConnectedUpstream(graph, queryConsumerId, "query_in", "speech_to_text");

                if (!string.IsNullOrWhiteSpace(promptOverride))
                {
                    queryText = promptOverride.Trim();
                    result.QuestionSource = "Playground Input";
                    if (textInputNode != null)
                        RecordTrace(result, onTrace, textInputNode, "Skipped", 0, "Overridden by Playground Input.");
                }
                else if (sttNode != null && audioOverrideWav != null && audioOverrideWav.Length > 0)
                {
                    var sttSw = Stopwatch.StartNew();
                    var sttProvider = new RestSpeechToTextProvider(sttNode.SttEndpointUrl);
                    VoiceResult sttRes = await sttProvider.TranscribeAsync(new VoiceRequest
                    {
                        RequestId = requestId,
                        SessionId = llmNode.SessionId,
                        Language = sttNode.Language,
                        AudioWavBytes = audioOverrideWav
                    }, cancellationToken).ConfigureAwait(false);
                    sttSw.Stop();
                    if (!sttRes.Succeeded)
                    {
                        RecordTrace(result, onTrace, sttNode, "Failed", sttSw.Elapsed.TotalMilliseconds, sttRes.Error?.Message ?? "STT failed");
                        result.ErrorMessage = sttRes.Error?.Message ?? "Speech-to-Text failed.";
                        return result;
                    }
                    queryText = sttRes.Transcript.Trim();
                    result.QuestionSource = "Speech to Text";
                    RecordTrace(result, onTrace, sttNode, "Succeeded", sttSw.Elapsed.TotalMilliseconds, $"Transcript: {queryText}");
                }
                else if (textInputNode != null && !string.IsNullOrWhiteSpace(textInputNode.SampleInputText))
                {
                    var sw = Stopwatch.StartNew();
                    queryText = textInputNode.SampleInputText.Trim();
                    result.QuestionSource = "Text Input Node";
                    sw.Stop();
                    RecordTrace(result, onTrace, textInputNode, "Succeeded", sw.Elapsed.TotalMilliseconds, $"Query: {queryText}");
                }
                else
                {
                    result.ErrorMessage = "No input query provided. Enter a prompt in Playground or connect a Text Input / STT node.";
                    return result;
                }
            }
            if (templateNode != null)
            {
                var tSw = Stopwatch.StartNew();
                string fmt = string.IsNullOrWhiteSpace(templateNode.TextTemplateFormat) ? "{query}" : templateNode.TextTemplateFormat;
                queryText = fmt.Replace("{query}", queryText);
                tSw.Stop();
                RecordTrace(result, onTrace, templateNode, "Succeeded", tSw.Elapsed.TotalMilliseconds, $"Formatted: {queryText}");
            }
            result.SubmittedQuestion = queryText;

            // 2. System Prompt Assembly (connected node only)
            string systemPrompt = llmNode.SystemPrompt;
            WorkflowNode sysPromptNode = FindConnectedUpstream(graph, llmNode.NodeId, "prompt_in", "system_prompt");
            if (sysPromptNode != null)
            {
                var sw = Stopwatch.StartNew();
                systemPrompt = SystemPromptAssembler.BuildSystemPrompt(new SystemPromptConfig
                {
                    Role = sysPromptNode.SystemRole,
                    Instructions = sysPromptNode.SystemPrompt,
                    Template = sysPromptNode.PromptTemplate
                });
                sw.Stop();
                RecordTrace(result, onTrace, sysPromptNode, "Succeeded", sw.Elapsed.TotalMilliseconds, $"Chars={systemPrompt.Length}");
            }

            // 3. Scene Context (connected node only)
            WorkflowNode memoryNode = FindConnectedUpstream(graph, llmNode.NodeId, "memory_in", "memory");
            string sessionId = memoryNode != null ? memoryNode.SessionId : llmNode.SessionId;
            XrContextSnapshot contextSnapshot = new XrContextSnapshot { SessionId = sessionId, KnowledgeBaseId = llmNode.KnowledgeBaseId };

            WorkflowNode contextNode = FindConnectedUpstream(graph, llmNode.NodeId, "context_in", "scene_context");
            if (contextNode != null)
            {
                var sw = Stopwatch.StartNew();
                var cm = new ContextManager { ScopeKey = contextNode.SceneScopeFilter, SelectedTargetId = contextNode.TargetObjectId };
                contextSnapshot = cm.CaptureContext(sessionId, contextNode.TargetObjectId, "workflow_run");
                result.CapturedContextSummary = SystemPromptAssembler.FormatUntrustedSceneContext(contextSnapshot);
                sw.Stop();
                RecordTrace(result, onTrace, contextNode, "Succeeded", sw.Elapsed.TotalMilliseconds,
                    $"Session={contextSnapshot.SessionId}, Properties={contextSnapshot.Properties.Count}");
            }

            // 4. RAG Retrieval (connected node only — Lexical / Semantic / Hybrid / External)
            WorkflowNode ragNode = FindConnectedUpstream(graph, llmNode.NodeId, "evidence_in", "rag");
            if (ragNode != null)
            {
                var sw = Stopwatch.StartNew();
                KnowledgeRetrievalResult ret;
                try
                {
                    ret = await ExecuteRagNodeAsync(ragNode, queryText, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    result.LifecycleState = WorkflowLifecycleState.Cancelled;
                    result.ErrorMessage = "RAG retrieval cancelled or timed out.";
                    return result;
                }
                catch (Exception)
                {
                    RecordTrace(result, onTrace, ragNode, "Failed", sw.Elapsed.TotalMilliseconds, "RAG backend failed; verify endpoint, credentials, and embedding configuration.");
                    result.LifecycleState = WorkflowLifecycleState.Failed;
                    result.ErrorMessage = "RAG backend failed. Check the vector and embedding service settings.";
                    return result;
                }
                sw.Stop();
                if (ret == null || !ret.Supported ||
                    (ret.Status != KnowledgeRetrievalStatus.Succeeded && ret.Status != KnowledgeRetrievalStatus.Empty))
                {
                    RecordTrace(result, onTrace, ragNode, "Failed", sw.Elapsed.TotalMilliseconds, "RAG provider unavailable or document missing.");
                    result.ErrorMessage = "RAG retrieval failed: configure a valid DocumentPath or IKnowledgeProvider.";
                    return result;
                }
                if (ret.Evidence != null && ret.Evidence.Count > 0)
                {
                    result.Citations.AddRange(ret.Evidence);
                    contextSnapshot.Properties["retrieved_evidence"] = SystemPromptAssembler.FormatUntrustedEvidenceBlock(ret.Evidence);
                }
                if (ragNode.RetrievalMode == "external_rag" && (ret.Evidence == null || ret.Evidence.Count == 0))
                {
                    RecordTrace(result, onTrace, ragNode, "Failed", sw.Elapsed.TotalMilliseconds, "No grounded evidence available.");
                    result.LifecycleState = WorkflowLifecycleState.Failed;
                    result.ErrorMessage = "No relevant evidence was retrieved from the configured knowledge base.";
                    return result;
                }
                RecordTrace(result, onTrace, ragNode, "Succeeded", sw.Elapsed.TotalMilliseconds,
                    $"Mode={ragNode.RetrievalMode}, Chunks={ret.Evidence?.Count ?? 0}");
            }

            // 5. Conversation Memory (connected node only, if enabled)
            string effectiveMemSessionId = memoryNode != null
                ? (string.IsNullOrWhiteSpace(memoryNode.SessionId) ? $"sess-{memoryNode.NodeId}" : memoryNode.SessionId)
                : (string.IsNullOrWhiteSpace(llmNode.SessionId) ? $"sess-{llmNode.NodeId}" : llmNode.SessionId);
            if (memoryNode != null && memoryNode.MemoryEnabled)
            {
                var sw = Stopwatch.StartNew();
                IReadOnlyList<ConversationTurn> turns = SessionMemoryStore.GetTurns(effectiveMemSessionId);
                if (turns.Count > 0)
                {
                    contextSnapshot.Properties["conversation_history"] = JsonConvert.SerializeObject(turns);
                }
                result.MemorySummary = $"Session '{effectiveMemSessionId}': {turns.Count} prior turn(s).";
                sw.Stop();
                RecordTrace(result, onTrace, memoryNode, "Succeeded", sw.Elapsed.TotalMilliseconds, $"LoadedTurns={turns.Count}");
            }

            // 6. Execute LLM
            var llmSw = Stopwatch.StartNew();
            IAiAssistantProvider provider = CreateProvider(llmNode, systemPrompt);
            if (provider == null)
            {
                llmSw.Stop();
                result.Succeeded = false;
                result.ErrorMessage = $"Unsupported LLM provider mode '{llmNode.ProviderMode}'.";
                RecordTrace(result, onTrace, llmNode, "Failed", llmSw.Elapsed.TotalMilliseconds, result.ErrorMessage);
                return result;
            }

            var req = new AiQueryRequest
            {
                RequestId = requestId,
                SessionId = sessionId,
                KnowledgeBaseId = ragNode?.KnowledgeBaseId ?? llmNode.KnowledgeBaseId,
                Question = queryText,
                Context = contextSnapshot
            };

            AiQueryResponse resp = llmNode.Streaming && provider is IStreamingAiProvider streamingProvider
                ? await streamingProvider.QueryStreamingAsync(req, onTokenDelta, cancellationToken).ConfigureAwait(false)
                : await provider.QueryAsync(req, cancellationToken).ConfigureAwait(false);
            llmSw.Stop();

            if (provider is OllamaLlmProvider ol)
            {
                result.PromptTokens = ol.LastPromptTokens;
                result.CompletionTokens = ol.LastCompletionTokens;
            }
            else if (provider is OpenAiCompatibleLlmProvider oa)
            {
                result.CompletionTokens = oa.LastTotalTokens;
            }

            GlobalCostTracker?.Record(
                requestId,
                llmNode.ProviderMode ?? "unknown",
                llmNode.Model ?? "unknown",
                result.PromptTokens,
                result.CompletionTokens,
                llmSw.Elapsed.TotalMilliseconds);

            if (resp != null && !string.IsNullOrEmpty(resp.RequestId) && !string.Equals(resp.RequestId, requestId, StringComparison.Ordinal))
            {
                result.Succeeded = false;
                result.ErrorMessage = $"Response correlation mismatch: expected RequestId '{requestId}', got '{resp.RequestId}'.";
                RecordTrace(result, onTrace, llmNode, "Failed", llmSw.Elapsed.TotalMilliseconds, result.ErrorMessage);
                return result;
            }

            result.RawResponseJson = resp != null ? JsonConvert.SerializeObject(resp, Formatting.Indented) : string.Empty;

            if (resp == null || resp.Status != AiRequestStatus.Succeeded)
            {
                result.Succeeded = false;
                result.ErrorMessage = resp?.Error?.Message ?? "LLM request failed.";
                result.LifecycleState = resp?.Status == AiRequestStatus.Cancelled ? WorkflowLifecycleState.Cancelled : WorkflowLifecycleState.Failed;
                result.ErrorCategory = ClassifyError(resp);

                // Explicit Fallback node support (only when explicitly wired to llm.text_out)
                WorkflowNode fallbackNode = FindConnectedDownstream(graph, llmNode.NodeId, "text_out", "fallback");
                if (fallbackNode != null && !string.IsNullOrWhiteSpace(fallbackNode.FallbackText))
                {
                    result.Succeeded = true;
                    result.LifecycleState = WorkflowLifecycleState.Completed;
                    result.Answer = fallbackNode.FallbackText;
                    RecordTrace(result, onTrace, fallbackNode, "Succeeded", 0, "Explicit fallback text applied.");
                    totalSw.Stop();
                    result.TotalDurationMs = totalSw.Elapsed.TotalMilliseconds;
                    return result;
                }

                RecordTrace(result, onTrace, llmNode, "Failed", llmSw.Elapsed.TotalMilliseconds, result.ErrorMessage);
                ToolkitDiagnosticRegistry.RecordEvent("WorkflowRunner", $"Workflow '{graph.WorkflowName}' failed ({result.ErrorCategory}): {result.ErrorMessage}");
                totalSw.Stop();
                result.TotalDurationMs = totalSw.Elapsed.TotalMilliseconds;
                return result;
            }

            result.Succeeded = true;
            result.LifecycleState = WorkflowLifecycleState.Completed;
            result.Answer = ThinkingTagStreamFilter.Strip(resp.Answer ?? string.Empty);
            string details = $"Provider={llmNode.ProviderMode}, Model={llmNode.Model}, Chars={result.Answer.Length}";
            string safeDetails = SanitizeTraceMessage(details);
            RecordTrace(result, onTrace, llmNode, "Succeeded", llmSw.Elapsed.TotalMilliseconds, safeDetails);

            string resolvedToolId = apiNode != null
                ? (!string.IsNullOrWhiteSpace(apiNode.ApiToolId) ? apiNode.ApiToolId : DefaultApiToolId)
                : string.Empty;
            if (apiNode != null && !string.IsNullOrWhiteSpace(resolvedToolId))
            {
                var apiSw = Stopwatch.StartNew();
                var toolRes = await Dispatcher.ExecuteToolAsync(
                    resolvedToolId,
                    requestId,
                    new Dictionary<string, string> { { "query", result.Answer ?? string.Empty } },
                    humanConfirmed: true,
                    dryRun: false,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                apiSw.Stop();
                RecordTrace(result, onTrace, apiNode, toolRes.Succeeded ? "Succeeded" : "Failed", apiSw.Elapsed.TotalMilliseconds,
                    SanitizeTraceMessage($"Tool={resolvedToolId}, Succeeded={toolRes.Succeeded}"));
                if (toolRes.Succeeded && !string.IsNullOrWhiteSpace(toolRes.Output))
                    result.Answer = toolRes.Output;
            }

            // Commit memory only on success
            if (memoryNode != null && memoryNode.MemoryEnabled)
            {
                SessionMemoryStore.AppendTurn(effectiveMemSessionId, "user", queryText, memoryNode.MaxRetainedTurns);
                SessionMemoryStore.AppendTurn(effectiveMemSessionId, "assistant", result.Answer, memoryNode.MaxRetainedTurns);
                if (memoryNode.PersistToDisk)
                {
                    PersistentMemoryStore.SaveSession(effectiveMemSessionId, SessionMemoryStore.GetTurns(effectiveMemSessionId), "", true, memoryNode.MaxRetainedTurns);
                }
                result.MemorySummary = $"Session '{effectiveMemSessionId}': {SessionMemoryStore.GetTurns(effectiveMemSessionId).Count} turn(s).";
            }

            // 7. Downstream connected nodes (Structured Validation, TTS, Highlight, VR Procedure)
            WorkflowNode structNode = FindConnectedDownstream(graph, llmNode.NodeId, "response_out", "structured_validation");
            if (structNode != null)
            {
                var sw = Stopwatch.StartNew();
                StructuredValidationResult valRes = StructuredResponseValidator.Validate(result.Answer);
                sw.Stop();
                if (!valRes.IsValid)
                {
                    RecordTrace(result, onTrace, structNode, "Failed", sw.Elapsed.TotalMilliseconds, valRes.ErrorMessage);
                    result.Succeeded = false;
                    result.ErrorMessage = valRes.ErrorMessage;
                    totalSw.Stop();
                    result.TotalDurationMs = totalSw.Elapsed.TotalMilliseconds;
                    return result;
                }
                result.StructuredPayload = valRes.Payload;
                RecordTrace(result, onTrace, structNode, "Succeeded", sw.Elapsed.TotalMilliseconds, "Structured JSON validated.");

                WorkflowNode confirmNode = FindConnectedDownstream(graph, structNode.NodeId, "structured_out", "human_confirmation");
                WorkflowNode actionNode = confirmNode != null
                    ? FindConnectedDownstream(graph, confirmNode.NodeId, "approved_out", "approved_action")
                    : FindConnectedDownstream(graph, structNode.NodeId, "structured_out", "approved_action");

                if (confirmNode != null)
                {
                    RecordTrace(result, onTrace, confirmNode, confirmNode.HumanConfirmationGranted ? "Succeeded" : "Skipped", 0,
                        confirmNode.HumanConfirmationGranted ? "Human confirmation granted." : "Awaiting human confirmation.");
                }

                bool confirmed = confirmNode == null || confirmNode.HumanConfirmationGranted;
                if (actionNode != null && confirmed && XraiToolkitServices.ActionRegistry != null && !string.IsNullOrWhiteSpace(valRes.Payload.RequestedAction))
                {
                    var aSw = Stopwatch.StartNew();
                    AiActionExecutionResult actRes = XraiToolkitServices.ActionRegistry.ExecuteOnceForRequest(
                        requestId,
                        new ProposedAction
                        {
                            ActionId = valRes.Payload.RequestedAction,
                            TargetObjectId = valRes.Payload.TargetObjectId,
                            Parameters = valRes.Payload.Parameters
                        },
                        XraiToolkitServices.ActiveEvaluationProfile,
                        contextSnapshot.Properties,
                        userConfirmed: confirmed);
                    aSw.Stop();
                    RecordTrace(result, onTrace, actionNode, actRes.Executed ? "Succeeded" : "Failed", aSw.Elapsed.TotalMilliseconds, actRes.Reason);
                }
            }

            WorkflowNode chatOutNode = FindConnectedDownstream(graph, llmNode.NodeId, "text_out", "chat_output");
            if (chatOutNode != null)
            {
                RecordTrace(result, onTrace, chatOutNode, "Succeeded", 0, $"Delivered {result.Answer.Length} chars.");
            }

            WorkflowNode ttsNode = FindConnectedDownstream(graph, llmNode.NodeId, "text_out", "text_to_speech");
            if (ttsNode != null)
            {
                WorkflowNode audioOutNode = FindConnectedDownstream(graph, ttsNode.NodeId, "audio_out", "audio_output");
                if (string.IsNullOrWhiteSpace(ttsNode.TtsEndpointUrl))
                {
                    RecordTrace(result, onTrace, ttsNode, "Failed", 0, "TTS Endpoint URL is not configured.");
                    if (audioOutNode != null) RecordTrace(result, onTrace, audioOutNode, "Skipped", 0, "Skipped due to missing TTS Endpoint URL.");
                }
                else
                {
                    var sw = Stopwatch.StartNew();
                    var tts = new RestTextToSpeechProvider(ttsNode.TtsEndpointUrl, new VoiceConfiguration { VoiceId = ttsNode.VoiceId, Language = ttsNode.Language, SpeechRate = ttsNode.SpeechRate });
                    VoiceResult ttsRes = await tts.SynthesizeAsync(new VoiceRequest { RequestId = requestId, SessionId = sessionId, Text = result.Answer }, cancellationToken).ConfigureAwait(false);
                    sw.Stop();
                    if (ttsRes.Succeeded)
                    {
                        result.SynthesizedAudioWav = ttsRes.SynthesizedAudioWav;
                        RecordTrace(result, onTrace, ttsNode, "Succeeded", sw.Elapsed.TotalMilliseconds, $"WAV bytes={ttsRes.SynthesizedAudioWav?.Length ?? 0}");
                        if (audioOutNode != null)
                        {
                            RecordTrace(result, onTrace, audioOutNode, "Succeeded", 0,
                                $"Audio ready (AutoPlay={audioOutNode.AudioAutoPlay}, Target={(string.IsNullOrWhiteSpace(audioOutNode.AudioSourceObjectName) ? "Default" : audioOutNode.AudioSourceObjectName)})");
                        }
                    }
                    else
                    {
                        // Preserve text answer even when TTS fails
                        RecordTrace(result, onTrace, ttsNode, "Failed", sw.Elapsed.TotalMilliseconds, ttsRes.Error?.Message ?? "TTS failed");
                        if (audioOutNode != null)
                        {
                            RecordTrace(result, onTrace, audioOutNode, "Skipped", 0, "Skipped because TTS synthesis failed.");
                        }
                    }
                }
            }

            WorkflowNode vrNode = FindConnectedDownstream(graph, llmNode.NodeId, "response_out", "vr_procedure");
            if (vrNode != null && VrProcedureHook != null)
            {
                var sw = Stopwatch.StartNew();
                bool ok = await VrProcedureHook(vrNode, result, cancellationToken).ConfigureAwait(false);
                sw.Stop();
                RecordTrace(result, onTrace, vrNode, ok ? "Succeeded" : "Failed", sw.Elapsed.TotalMilliseconds, "VR Builder procedure hook executed.");
            }

            // Control-flow downstream: JSON Parser & Branch
            WorkflowNode jsonNode = FindConnectedDownstream(graph, llmNode.NodeId, "text_out", "json_parser");
            if (jsonNode != null)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    var obj = Newtonsoft.Json.Linq.JObject.Parse(result.Answer.Trim());
                    string key = string.IsNullOrWhiteSpace(jsonNode.JsonExtractKey) ? "answer" : jsonNode.JsonExtractKey;
                    string extracted = obj[key]?.ToString() ?? string.Empty;
                    result.Answer = extracted;
                    sw.Stop();
                    RecordTrace(result, onTrace, jsonNode, "Succeeded", sw.Elapsed.TotalMilliseconds, $"Extracted '{key}'");
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    result.Succeeded = false;
                    result.LifecycleState = WorkflowLifecycleState.Failed;
                    result.ErrorCategory = WorkflowErrorCategory.InvalidResponse;
                    result.ErrorMessage = $"JSON Parser failed: {ex.Message}";
                    RecordTrace(result, onTrace, jsonNode, "Failed", sw.Elapsed.TotalMilliseconds, result.ErrorMessage);
                    totalSw.Stop();
                    result.TotalDurationMs = totalSw.Elapsed.TotalMilliseconds;
                    return result;
                }
            }

            WorkflowNode branchNode = FindConnectedDownstream(graph, llmNode.NodeId, "text_out", "branch");
            if (branchNode != null)
            {
                var sw = Stopwatch.StartNew();
                bool matched = EvaluateBranch(branchNode, result.Answer);
                sw.Stop();
                RecordTrace(result, onTrace, branchNode, "Succeeded", sw.Elapsed.TotalMilliseconds, $"Branch -> {(matched ? "True" : "False")}");
            }

            ToolkitDiagnosticRegistry.RecordEvent("WorkflowRunner", $"Workflow '{graph.WorkflowName}' succeeded in {llmSw.Elapsed.TotalMilliseconds:F0} ms.");
            totalSw.Stop();
            result.TotalDurationMs = totalSw.Elapsed.TotalMilliseconds;
            return result;
        }

        private static bool EvaluateBranch(WorkflowNode branchNode, string value)
        {
            string val = value ?? string.Empty;
            string op = (branchNode.ConditionOperator ?? "not_empty").Trim().ToLowerInvariant();
            string operand = branchNode.ConditionOperand ?? string.Empty;
            switch (op)
            {
                case "contains": return val.IndexOf(operand, StringComparison.OrdinalIgnoreCase) >= 0;
                case "equals": return string.Equals(val.Trim(), operand.Trim(), StringComparison.OrdinalIgnoreCase);
                default: return !string.IsNullOrWhiteSpace(val);
            }
        }

        private static WorkflowErrorCategory ClassifyError(AiQueryResponse resp)
        {
            if (resp == null) return WorkflowErrorCategory.ProviderUnavailable;
            if (resp.Status == AiRequestStatus.Cancelled) return WorkflowErrorCategory.Cancellation;
            if (resp.Status == AiRequestStatus.TimedOut) return WorkflowErrorCategory.Timeout;
            if (resp.Status == AiRequestStatus.ValidationFailed) return WorkflowErrorCategory.InvalidResponse;
            string code = resp.Error?.Code ?? string.Empty;
            if (code == "HTTP_401" || code == "HTTP_403") return WorkflowErrorCategory.AuthenticationFailure;
            if (code == "MISSING_MODEL") return WorkflowErrorCategory.ModelUnavailable;
            if (code == "TRANSPORT_ERROR" || code == "INVALID_URL") return WorkflowErrorCategory.ProviderUnavailable;
            return WorkflowErrorCategory.ProviderUnavailable;
        }

        public static async Task<int> IndexExternalRagDocumentAsync(WorkflowNode ragNode, CancellationToken ct = default)
        {
            var ingested = IngestRagDocument(ragNode);
            if (!ingested.Success) throw new InvalidOperationException(ingested.ErrorMessage);
            using (var adapter = CreateVectorAdapter(ragNode))
            {
                var provider = new ExternalVectorKnowledgeProvider(adapter,
                    new OllamaEmbeddingProvider(ragNode.EmbeddingEndpointUrl, ragNode.EmbeddingModel), ragNode.RetrievalThreshold);
                return await provider.IndexChunksAsync(ragNode.KnowledgeBaseId, ingested.Chunks, ct).ConfigureAwait(false);
            }
        }

        private static HttpFaissVectorAdapter CreateVectorAdapter(WorkflowNode node) =>
            new HttpFaissVectorAdapter(node.VectorServiceUrl, timeout: TimeSpan.FromSeconds(Math.Max(1f, node.TimeoutSeconds)),
                backend: node.VectorBackend, tokenEnvVar: node.VectorTokenEnvVarName);

        private static DocumentIngestionResult IngestRagDocument(WorkflowNode node)
        {
            ChunkingStrategy strategy = ChunkingStrategy.FixedSize;
            if (string.Equals(node.ChunkingMode, "sentence", StringComparison.OrdinalIgnoreCase)) strategy = ChunkingStrategy.Sentence;
            else if (string.Equals(node.ChunkingMode, "paragraph", StringComparison.OrdinalIgnoreCase)) strategy = ChunkingStrategy.Paragraph;
            return DocumentIngestionService.IngestFile(node.DocumentPath, node.KnowledgeBaseId, node.ChunkSize, node.ChunkOverlap, strategy);
        }

        public static async Task<KnowledgeRetrievalResult> ExecuteRagNodeAsync(WorkflowNode ragNode, string queryText, CancellationToken ct)
        {
            IKnowledgeProvider kp = XraiToolkitServices.KnowledgeProvider;
            string mode = (ragNode.RetrievalMode ?? "lexical").Trim().ToLowerInvariant();
            if (mode == "external_rag")
            {
                var query = new KnowledgeQuery { KnowledgeBaseId = ragNode.KnowledgeBaseId, QueryText = queryText, TopK = ragNode.TopK };
                if (string.IsNullOrWhiteSpace(ragNode.VectorServiceUrl))
                    return kp != null && kp.SupportsDirectRetrieval ? await kp.RetrieveAsync(query, ct).ConfigureAwait(false) : null;
                using (var adapter = CreateVectorAdapter(ragNode))
                {
                    var provider = new ExternalVectorKnowledgeProvider(adapter,
                        new OllamaEmbeddingProvider(ragNode.EmbeddingEndpointUrl, ragNode.EmbeddingModel), ragNode.RetrievalThreshold);
                    return await provider.RetrieveAsync(query, ct).ConfigureAwait(false);
                }
            }
            List<KnowledgeEvidence> localChunks = null;

            if (!string.IsNullOrWhiteSpace(ragNode.DocumentPath) && File.Exists(ragNode.DocumentPath))
            {
                DocumentIngestionResult ingested = IngestRagDocument(ragNode);
                if (!ingested.Success) return null;
                localChunks = ingested.Chunks;
            }

            if (mode == "semantic" || mode == "hybrid")
            {
                if (localChunks == null) return kp != null ? await kp.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = ragNode.KnowledgeBaseId, QueryText = queryText, TopK = ragNode.TopK }, ct).ConfigureAwait(false) : null;
                var embedder = new OllamaEmbeddingProvider(ragNode.EmbeddingEndpointUrl, ragNode.EmbeddingModel);
                var vecIndex = new VectorKnowledgeIndex(embedder, ragNode.RetrievalThreshold);
                await vecIndex.IndexChunksAsync(localChunks, ct).ConfigureAwait(false);
                if (mode == "semantic")
                {
                    return await vecIndex.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = ragNode.KnowledgeBaseId, QueryText = queryText, TopK = ragNode.TopK }, ct).ConfigureAwait(false);
                }
                var hybrid = new HybridKnowledgeProvider(new InMemoryKnowledgeProvider(localChunks), vecIndex);
                return await hybrid.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = ragNode.KnowledgeBaseId, QueryText = queryText, TopK = ragNode.TopK }, ct).ConfigureAwait(false);
            }

            if (localChunks != null) kp = new InMemoryKnowledgeProvider(localChunks);
            if (kp == null) return null;
            return await kp.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = ragNode.KnowledgeBaseId, QueryText = queryText, TopK = ragNode.TopK }, ct).ConfigureAwait(false);
        }

        public static async Task<WorkflowExecutionResult> ExecuteSubworkflowAsync(
            WorkflowNode subNode,
            string inputQuery,
            int currentDepth = 0,
            CancellationToken cancellationToken = default)
        {
            const int MaxSubworkflowDepth = 4;
            if (currentDepth >= MaxSubworkflowDepth)
            {
                return new WorkflowExecutionResult
                {
                    Succeeded = false,
                    LifecycleState = WorkflowLifecycleState.Failed,
                    ErrorCategory = WorkflowErrorCategory.InvalidGraph,
                    ErrorMessage = $"Subworkflow recursion depth limit ({MaxSubworkflowDepth}) exceeded."
                };
            }
            if (subNode == null || string.IsNullOrWhiteSpace(subNode.SubworkflowJson))
            {
                return new WorkflowExecutionResult
                {
                    Succeeded = false,
                    LifecycleState = WorkflowLifecycleState.Failed,
                    ErrorCategory = WorkflowErrorCategory.InvalidConfiguration,
                    ErrorMessage = "Subworkflow node has no serialized WorkflowGraph."
                };
            }
            WorkflowGraph subGraph = WorkflowGraph.FromJson(subNode.SubworkflowJson);
            if (subGraph == null)
            {
                return new WorkflowExecutionResult
                {
                    Succeeded = false,
                    LifecycleState = WorkflowLifecycleState.Failed,
                    ErrorCategory = WorkflowErrorCategory.InvalidConfiguration,
                    ErrorMessage = "Subworkflow JSON is invalid."
                };
            }
            return await ExecuteAsync(subGraph, inputQuery, null, null, cancellationToken).ConfigureAwait(false);
        }

        public static IAiAssistantProvider CreateProvider(
            WorkflowNode llmNode,
            string systemPromptOverride = null,
            Configuration.LlmProviderProfileAsset profile = null,
            Configuration.DeploymentProfileAsset deployment = null)
        {
            string mode = (llmNode.ProviderMode ?? string.Empty).Trim().ToLowerInvariant();
            LlmGenerationOptions opts = Configuration.XraiConfigResolver.ResolveLlmOptions(llmNode, profile, deployment, systemPromptOverride);

            if (XRAI.Toolkit.Runtime.Extensibility.XraiProviderRegistry.TryCreateLlmProvider(mode, opts, out IAiAssistantProvider custom))
            {
                return custom;
            }

            LlmProviderKind kind;
            switch (mode)
            {
                case "ollama": kind = LlmProviderKind.Ollama; break;
                case "openai_compatible": kind = LlmProviderKind.OpenAiCompatible; break;
                case "rest": kind = LlmProviderKind.GenericRest; break;
                case "mock": kind = LlmProviderKind.Mock; break;
                default: return null;
            }
            opts.ProviderKind = kind;
            ICredentialProvider creds = new EnvCredentialProvider(llmNode.BearerEnvVarName);

            switch (kind)
            {
                case LlmProviderKind.Ollama:
                    return new OllamaLlmProvider(opts);
                case LlmProviderKind.OpenAiCompatible:
                    return new OpenAiCompatibleLlmProvider(opts, creds);
                case LlmProviderKind.GenericRest:
                    return new RestAiAssistantProvider(new AiRuntimeConfiguration
                    {
                        EndpointUrl = llmNode.EndpointUrl,
                        TimeoutSeconds = llmNode.TimeoutSeconds,
                        KnowledgeBaseId = llmNode.KnowledgeBaseId
                    }, creds);
                default:
                    return new MockAiAssistantProvider();
            }
        }

        private sealed class EnvCredentialProvider : ICredentialProvider
        {
            private readonly string _envVar;
            public EnvCredentialProvider(string envVar) => _envVar = envVar;
            public string GetBearerToken() => string.IsNullOrWhiteSpace(_envVar) ? null : Environment.GetEnvironmentVariable(_envVar);
        }

        private static WorkflowNode FindConnectedUpstream(WorkflowGraph graph, string targetNodeId, string targetPortId, string expectedNodeType)
        {
            foreach (WorkflowEdge edge in graph.Edges)
            {
                if (!string.Equals(edge.ToNodeId, targetNodeId, StringComparison.Ordinal) ||
                    !string.Equals(edge.ToPortId, targetPortId, StringComparison.Ordinal)) continue;
                WorkflowNode match = graph.Nodes.FirstOrDefault(n =>
                    string.Equals(n.NodeId, edge.FromNodeId, StringComparison.Ordinal) &&
                    string.Equals(n.NodeType, expectedNodeType, StringComparison.Ordinal));
                if (match != null) return match;
            }
            return null;
        }

        private static WorkflowNode FindConnectedDownstream(WorkflowGraph graph, string sourceNodeId, string sourcePortId, string expectedNodeType)
        {
            foreach (WorkflowEdge edge in graph.Edges)
            {
                if (!string.Equals(edge.FromNodeId, sourceNodeId, StringComparison.Ordinal) ||
                    !string.Equals(edge.FromPortId, sourcePortId, StringComparison.Ordinal)) continue;
                WorkflowNode match = graph.Nodes.FirstOrDefault(n =>
                    string.Equals(n.NodeId, edge.ToNodeId, StringComparison.Ordinal) &&
                    string.Equals(n.NodeType, expectedNodeType, StringComparison.Ordinal));
                if (match != null) return match;
            }
            return null;
        }

        private static string SanitizeTraceMessage(string raw)
        {
            return EnablePiiRedaction ? PiiRedactionService.Redact(raw ?? string.Empty) : (raw ?? string.Empty);
        }

        private static void RecordTrace(WorkflowExecutionResult result, Action<WorkflowTraceEntry> onTrace, WorkflowNode node, string status, double ms, string details)
        {
            var entry = new WorkflowTraceEntry
            {
                NodeId = node.NodeId,
                NodeTitle = string.IsNullOrWhiteSpace(node.Title) ? node.NodeType : node.Title,
                Status = status,
                DurationMs = ms,
                Details = details
            };
            result.Traces.Add(entry);
            onTrace?.Invoke(entry);
        }
    }
}
