using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.SceneManagement;

namespace XRAI.Toolkit.Runtime.Workflow
{
    public enum WorkflowLifecycleState
    {
        Idle,
        Validating,
        Running,
        Completed,
        Failed,
        Cancelled
    }

    public enum WorkflowErrorCategory
    {
        None,
        InvalidConfiguration,
        InvalidGraph,
        ProviderUnavailable,
        AuthenticationFailure,
        ModelUnavailable,
        Timeout,
        Cancellation,
        InvalidResponse,
        MissingKnowledge,
        MissingSceneReference,
        AudioFailure,
        ResourceExhaustion
    }

    public sealed class WorkflowExecutionContext
    {
        public string RequestId { get; set; } = string.Empty;
        public string WorkflowName { get; set; } = string.Empty;
        public string SessionId { get; set; } = string.Empty;
        public string ActiveInputSource { get; set; } = string.Empty;
        public string AuthoritativeQuestion { get; set; } = string.Empty;
        public string SceneIdentity { get; set; } = string.Empty;
        public WorkflowGraph ImmutableSnapshot { get; set; }
        public WorkflowLifecycleState LifecycleState { get; set; } = WorkflowLifecycleState.Idle;
        public WorkflowErrorCategory ErrorCategory { get; set; } = WorkflowErrorCategory.None;
        public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;

        public static string CaptureActiveSceneIdentity()
        {
            try
            {
                Scene s = SceneManager.GetActiveScene();
                return s.IsValid() ? $"{s.name}#{s.handle}" : "editor_global";
            }
            catch
            {
                return "async_worker_context";
            }
        }
    }

    public enum DoctorItemSeverity
    {
        Passed,
        Warning,
        BlockingError
    }

    public sealed class DoctorCheckItem
    {
        public DoctorItemSeverity Severity { get; set; }
        public string AffectedNodeId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
        public string Recommendation { get; set; } = string.Empty;
        public string QuickFixId { get; set; } = string.Empty; // e.g. "insert_input_router" | "remove_broken_edges"
    }

    public sealed class WorkflowDoctorReport
    {
        public List<DoctorCheckItem> Items { get; } = new List<DoctorCheckItem>();
        public bool CanRun => Items.All(i => i.Severity != DoctorItemSeverity.BlockingError);
        public int ErrorCount => Items.Count(i => i.Severity == DoctorItemSeverity.BlockingError);
        public int WarningCount => Items.Count(i => i.Severity == DoctorItemSeverity.Warning);
        public int PassedCount => Items.Count(i => i.Severity == DoctorItemSeverity.Passed);
    }

    /// <summary>
    /// Diagnostic Workflow Doctor inspecting port cardinality, cycles, branch-aware readiness,
    /// and offering safe deterministic quick-fixes.
    /// </summary>
    public static class WorkflowDoctorService
    {
        public static WorkflowDoctorReport Diagnose(WorkflowGraph graph)
        {
            var report = new WorkflowDoctorReport();
            WorkflowValidationReport val = WorkflowValidator.Validate(graph);

            foreach (string err in val.Errors)
            {
                string fixId = string.Empty;
                if (err.Contains("single-value input port", StringComparison.OrdinalIgnoreCase) &&
                    err.Contains("Query", StringComparison.OrdinalIgnoreCase))
                {
                    fixId = "insert_input_router";
                }
                else if (err.Contains("missing node", StringComparison.OrdinalIgnoreCase) ||
                         err.Contains("Incompatible connection", StringComparison.OrdinalIgnoreCase))
                {
                    fixId = "remove_broken_edges";
                }

                report.Items.Add(new DoctorCheckItem
                {
                    Severity = DoctorItemSeverity.BlockingError,
                    Title = "Blocking Validation Error",
                    Explanation = err,
                    Recommendation = string.IsNullOrEmpty(fixId) ? "Correct the affected node or edge." : "Apply Quick Fix.",
                    QuickFixId = fixId
                });
            }

            foreach (string warn in val.Warnings)
            {
                report.Items.Add(new DoctorCheckItem
                {
                    Severity = DoctorItemSeverity.Warning,
                    Title = "Workflow Warning",
                    Explanation = warn,
                    Recommendation = "Review optional connections."
                });
            }

            // Audio & TTS completeness checks
            foreach (WorkflowNode tts in graph?.Nodes.Where(n => n.NodeType == "text_to_speech") ?? Enumerable.Empty<WorkflowNode>())
            {
                if (string.IsNullOrWhiteSpace(tts.TtsEndpointUrl))
                {
                    report.Items.Add(new DoctorCheckItem
                    {
                        Severity = DoctorItemSeverity.BlockingError,
                        AffectedNodeId = tts.NodeId,
                        Title = "Unconfigured TTS Endpoint",
                        Explanation = $"'{tts.Title}' requires a valid TTS Endpoint URL.",
                        Recommendation = "Select the Text to Speech node and enter its HTTP/HTTPS TTS Endpoint URL."
                    });
                }
                bool hasAudioOutConsumer = graph.Edges.Any(e => e.FromNodeId == tts.NodeId && e.FromPortId == "audio_out");
                if (!hasAudioOutConsumer)
                {
                    report.Items.Add(new DoctorCheckItem
                    {
                        Severity = DoctorItemSeverity.Warning,
                        AffectedNodeId = tts.NodeId,
                        Title = "TTS Audio Output Unconnected",
                        Explanation = $"'{tts.Title}' generates Audio that is not connected to an Audio Output node.",
                        Recommendation = "Connect TTS.Audio to an Audio Output node.",
                        QuickFixId = "insert_audio_output"
                    });
                }
            }

            foreach (WorkflowNode ao in graph?.Nodes.Where(n => n.NodeType == "audio_output") ?? Enumerable.Empty<WorkflowNode>())
            {
                if (string.IsNullOrWhiteSpace(ao.AudioSourceObjectName))
                {
                    report.Items.Add(new DoctorCheckItem
                    {
                        Severity = DoctorItemSeverity.Warning,
                        AffectedNodeId = ao.NodeId,
                        Title = "Missing AudioSource Binding",
                        Explanation = $"'{ao.Title}' has no target AudioSource bound.",
                        Recommendation = "Drag an AudioSource into the Audio Output Inspector or click Create AudioSource."
                    });
                }
            }

            foreach (WorkflowNode stt in graph?.Nodes.Where(n => n.NodeType == "speech_to_text") ?? Enumerable.Empty<WorkflowNode>())
            {
                if (string.IsNullOrWhiteSpace(stt.SttEndpointUrl))
                {
                    report.Items.Add(new DoctorCheckItem
                    {
                        Severity = DoctorItemSeverity.Warning,
                        AffectedNodeId = stt.NodeId,
                        Title = "Missing STT Endpoint",
                        Explanation = $"'{stt.Title}' has no STT Endpoint URL configured.",
                        Recommendation = "Configure an HTTP/HTTPS STT endpoint URL."
                    });
                }
            }

            foreach (WorkflowNode llm in graph?.Nodes.Where(n => n.NodeType == "llm") ?? Enumerable.Empty<WorkflowNode>())
            {
                if (!string.Equals(llm.ProviderMode, "mock", StringComparison.OrdinalIgnoreCase) &&
                    (llm.EndpointUrl ?? string.Empty).Contains("127.0.0.1"))
                {
                    report.Items.Add(new DoctorCheckItem
                    {
                        Severity = DoctorItemSeverity.Passed,
                        AffectedNodeId = llm.NodeId,
                        Title = "Localhost Endpoint Info",
                        Explanation = "Endpoint uses 127.0.0.1 (works in Editor/Windows; use DeploymentProfile LAN IP for Meta Quest)."
                    });
                }
            }

            if (val.IsValid)
            {
                report.Items.Add(new DoctorCheckItem
                {
                    Severity = DoctorItemSeverity.Passed,
                    Title = "Graph & Port Contracts Valid",
                    Explanation = $"Validated {graph.Nodes.Count} node(s) and {graph.Edges.Count} edge(s) with zero blocking errors."
                });
            }

            return report;
        }

        public static bool ApplyQuickFix(WorkflowGraph graph, string quickFixId)
        {
            if (graph == null || string.IsNullOrWhiteSpace(quickFixId)) return false;

            if (quickFixId == "remove_broken_edges")
            {
                var nodeIds = new HashSet<string>(graph.Nodes.Select(n => n.NodeId), StringComparer.Ordinal);
                int removed = graph.Edges.RemoveAll(e =>
                    !nodeIds.Contains(e.FromNodeId) ||
                    !nodeIds.Contains(e.ToNodeId) ||
                    !WorkflowComponentRegistry.ArePortsCompatible(
                        graph.Nodes.First(n => n.NodeId == e.FromNodeId).NodeType, e.FromPortId,
                        graph.Nodes.First(n => n.NodeId == e.ToNodeId).NodeType, e.ToPortId));
                return removed > 0;
            }

            if (quickFixId == "insert_input_router")
            {
                WorkflowNode llm = graph.Nodes.FirstOrDefault(n => n.NodeType == "llm");
                if (llm == null) return false;
                List<WorkflowEdge> queryEdges = graph.Edges
                    .Where(e => e.ToNodeId == llm.NodeId && e.ToPortId == "query_in")
                    .ToList();
                if (queryEdges.Count <= 1) return false;

                var router = new WorkflowNode
                {
                    NodeType = "input_router",
                    Title = "Input Router",
                    InputRoutingMode = "automatic",
                    PositionX = llm.PositionX - 280f,
                    PositionY = llm.PositionY
                };
                graph.Nodes.Add(router);

                foreach (WorkflowEdge e in queryEdges)
                {
                    WorkflowNode src = graph.Nodes.FirstOrDefault(n => n.NodeId == e.FromNodeId);
                    e.ToNodeId = router.NodeId;
                    e.ToPortId = src != null && src.NodeType == "speech_to_text" ? "voice_query_in" : "text_query_in";
                }
                graph.Edges.Add(new WorkflowEdge
                {
                    FromNodeId = router.NodeId,
                    FromPortId = "active_query_out",
                    ToNodeId = llm.NodeId,
                    ToPortId = "query_in"
                });
                return true;
            }

            if (quickFixId == "insert_audio_output")
            {
                WorkflowNode tts = graph.Nodes.FirstOrDefault(n =>
                    n.NodeType == "text_to_speech" &&
                    !graph.Edges.Any(e => e.FromNodeId == n.NodeId && e.FromPortId == "audio_out"));
                if (tts == null) return false;

                var ao = new WorkflowNode
                {
                    NodeType = "audio_output",
                    Title = "Audio Output",
                    PositionX = tts.PositionX + 290f,
                    PositionY = tts.PositionY
                };
                graph.Nodes.Add(ao);
                graph.Edges.Add(new WorkflowEdge
                {
                    FromNodeId = tts.NodeId,
                    FromPortId = "audio_out",
                    ToNodeId = ao.NodeId,
                    ToPortId = "audio_in"
                });
                return true;
            }

            return false;
        }
    }
}
