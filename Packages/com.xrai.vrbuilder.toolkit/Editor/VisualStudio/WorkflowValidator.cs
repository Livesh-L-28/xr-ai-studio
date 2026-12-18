using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    public sealed class WorkflowValidationReport
    {
        public bool IsValid => Errors.Count == 0;
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Validates visual AI workflows: entry nodes, required properties, port compatibility,
    /// disconnected nodes, controlled clarification loops, and safe completion paths.
    /// </summary>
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
            if (string.IsNullOrWhiteSpace(graph.ProcessName))
            {
                report.Errors.Add("Process Name is required.");
            }
            if (graph.Nodes == null || graph.Nodes.Count == 0)
            {
                report.Errors.Add("Workflow has no nodes.");
                return report;
            }

            var nodesById = new Dictionary<string, WorkflowNode>(StringComparer.Ordinal);
            foreach (WorkflowNode n in graph.Nodes)
            {
                if (n == null || string.IsNullOrWhiteSpace(n.NodeId))
                {
                    report.Errors.Add("Encountered node with missing NodeId.");
                    continue;
                }
                if (!nodesById.TryAdd(n.NodeId, n))
                {
                    report.Errors.Add($"Duplicate NodeId '{n.NodeId}'.");
                }

                NodeDefinition def = NodeRegistry.GetByType(n.NodeType);
                if (def == null)
                {
                    report.Errors.Add($"Unknown node type '{n.NodeType}' on node '{n.Title}'.");
                    continue;
                }

                ValidateNodeProperties(n, report);
            }

            List<WorkflowNode> entries = graph.Nodes.Where(n => n.NodeType == "user_question" || n.NodeType == "scene_event").ToList();
            if (entries.Count == 0)
            {
                report.Errors.Add("Workflow requires at least one Input entry node (User Question or Scene Event).");
            }
            if (!graph.Nodes.Any(n => n.NodeType == "ask_ai" || n.NodeType == "grounded_guidance"))
            {
                report.Errors.Add("Workflow requires at least one AI node (Ask AI Assistant or Request Grounded Guidance).");
            }

            // Validate edges and port compatibility
            var outgoing = new Dictionary<string, List<WorkflowEdge>>(StringComparer.Ordinal);
            foreach (WorkflowEdge e in graph.Edges)
            {
                if (!nodesById.TryGetValue(e.FromNodeId, out WorkflowNode fromNode) ||
                    !nodesById.TryGetValue(e.ToNodeId, out WorkflowNode toNode))
                {
                    report.Errors.Add($"Edge '{e.EdgeId}' references missing node(s).");
                    continue;
                }
                if (fromNode.NodeId == toNode.NodeId)
                {
                    report.Errors.Add($"Self-loop on node '{fromNode.Title}' is not supported.");
                    continue;
                }

                NodeDefinition fromDef = NodeRegistry.GetByType(fromNode.NodeType);
                NodeDefinition toDef = NodeRegistry.GetByType(toNode.NodeType);
                PortDefinition fromPort = fromDef?.Ports.FirstOrDefault(p => p.PortId == e.FromPortId && p.Direction == PortDirection.Output);
                PortDefinition toPort = toDef?.Ports.FirstOrDefault(p => p.PortId == e.ToPortId && p.Direction == PortDirection.Input);

                if (fromPort == null || toPort == null)
                {
                    report.Errors.Add($"Incompatible or missing port on edge '{fromNode.Title}.{e.FromPortId} -> {toNode.Title}.{e.ToPortId}'.");
                    continue;
                }
                if (fromPort.DataType != PortDataType.Flow && toPort.DataType != PortDataType.Flow && fromPort.DataType != toPort.DataType)
                {
                    report.Errors.Add($"Port type mismatch '{fromPort.DataType}' -> '{toPort.DataType}'.");
                    continue;
                }

                // Failure branch cannot route directly to procedure completion
                if ((fromNode.NodeType == "branch_failure" || e.FromPortId == "failure") && toNode.NodeType == "procedure_complete")
                {
                    report.Errors.Add("Failure route cannot connect directly to Procedure Completion.");
                }

                if (!outgoing.TryGetValue(e.FromNodeId, out List<WorkflowEdge> list))
                {
                    list = new List<WorkflowEdge>();
                    outgoing[e.FromNodeId] = list;
                }
                list.Add(e);
            }

            // Reachability from entry nodes
            if (entries.Count > 0)
            {
                var visited = new HashSet<string>(StringComparer.Ordinal);
                var queue = new Queue<string>();
                foreach (WorkflowNode entry in entries)
                {
                    visited.Add(entry.NodeId);
                    queue.Enqueue(entry.NodeId);
                }
                while (queue.Count > 0)
                {
                    string cur = queue.Dequeue();
                    if (!outgoing.TryGetValue(cur, out List<WorkflowEdge> edges)) continue;
                    foreach (WorkflowEdge e in edges)
                    {
                        if (visited.Add(e.ToNodeId)) queue.Enqueue(e.ToNodeId);
                    }
                }

                foreach (WorkflowNode n in graph.Nodes)
                {
                    if (!visited.Contains(n.NodeId))
                    {
                        report.Errors.Add($"Disconnected node '{n.Title}' ({n.NodeType}) is unreachable from entry.");
                    }
                }
            }

            // Cycle detection: allow only controlled clarification loops
            ValidateCycles(nodesById, outgoing, report);
            return report;
        }

        private static void ValidateNodeProperties(WorkflowNode n, WorkflowValidationReport report)
        {
            if (n.NodeType == "ask_ai" || n.NodeType == "grounded_guidance")
            {
                bool isExternal = string.Equals(n.ProviderMode, "rest", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n.ProviderMode, "ollama", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n.ProviderMode, "openai_compatible", StringComparison.OrdinalIgnoreCase);
                if (isExternal)
                {
                    if (string.IsNullOrWhiteSpace(n.EndpointUrl) ||
                        !Uri.TryCreate(n.EndpointUrl, UriKind.Absolute, out Uri uri) ||
                        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    {
                        report.Errors.Add($"Node '{n.Title}' uses '{n.ProviderMode}' mode without a valid http/https EndpointUrl.");
                    }
                }
                if ((string.Equals(n.ProviderMode, "ollama", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(n.ProviderMode, "openai_compatible", StringComparison.OrdinalIgnoreCase)) &&
                    string.IsNullOrWhiteSpace(n.Model))
                {
                    report.Errors.Add($"Node '{n.Title}' requires a Model identifier for '{n.ProviderMode}'.");
                }
                if (n.NodeType == "grounded_guidance" && string.IsNullOrWhiteSpace(n.KnowledgeBaseId))
                {
                    report.Errors.Add($"Node '{n.Title}' requires KnowledgeBaseId.");
                }
            }
            else if (n.NodeType == "verify_observed_state")
            {
                if (string.IsNullOrWhiteSpace(n.TargetObjectId) || string.IsNullOrWhiteSpace(n.ObservedStateKey) || string.IsNullOrWhiteSpace(n.ObservedStateExpectedValue))
                {
                    report.Errors.Add($"Node '{n.Title}' requires TargetObjectId, ObservedStateKey, and ObservedStateExpectedValue.");
                }
            }
            else if (n.NodeType == "validate_action" || n.NodeType == "evaluate_response")
            {
                if (string.IsNullOrWhiteSpace(n.ProposedActionId))
                {
                    report.Warnings.Add($"Node '{n.Title}' has empty ProposedActionId (no action guardrail will run).");
                }
            }
        }

        private static void ValidateCycles(Dictionary<string, WorkflowNode> nodesById, Dictionary<string, List<WorkflowEdge>> outgoing, WorkflowValidationReport report)
        {
            var state = new Dictionary<string, int>(StringComparer.Ordinal); // 0=unvisited, 1=visiting, 2=done
            foreach (string id in nodesById.Keys)
            {
                if (!state.ContainsKey(id))
                {
                    DfsCycle(id, nodesById, outgoing, state, new HashSet<string>(StringComparer.Ordinal), report);
                }
            }
        }

        private static void DfsCycle(string nodeId, Dictionary<string, WorkflowNode> nodesById, Dictionary<string, List<WorkflowEdge>> outgoing, Dictionary<string, int> state, HashSet<string> stackNodes, WorkflowValidationReport report)
        {
            state[nodeId] = 1;
            stackNodes.Add(nodeId);
            if (outgoing.TryGetValue(nodeId, out List<WorkflowEdge> edges))
            {
                foreach (WorkflowEdge e in edges)
                {
                    if (!state.TryGetValue(e.ToNodeId, out int st))
                    {
                        DfsCycle(e.ToNodeId, nodesById, outgoing, state, stackNodes, report);
                    }
                    else if (st == 1)
                    {
                        bool isControlledClarification = stackNodes.Any(id =>
                            nodesById.TryGetValue(id, out WorkflowNode wn) &&
                            (wn.NodeType == "branch_clarification" || wn.NodeType == "update_context"));
                        if (!isControlledClarification)
                        {
                            report.Errors.Add($"Unsupported cycle detected involving '{nodesById[e.ToNodeId].Title}'. Only controlled clarification loops are allowed.");
                        }
                    }
                }
            }
            stackNodes.Remove(nodeId);
            state[nodeId] = 2;
        }
    }
}
