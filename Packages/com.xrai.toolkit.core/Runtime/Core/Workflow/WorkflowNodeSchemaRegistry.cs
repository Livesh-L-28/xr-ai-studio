using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Workflow
{
    public sealed class SchemaValidationIssue
    {
        public string Severity = "Error"; // Error, Warning
        public string NodeId = string.Empty;
        public string Code = string.Empty;
        public string Message = string.Empty;
    }

    public sealed class SchemaValidationReport
    {
        public bool IsValid => ErrorCount == 0;
        public int ErrorCount
        {
            get
            {
                int c = 0;
                foreach (var i in Issues)
                    if (string.Equals(i.Severity, "Error", StringComparison.OrdinalIgnoreCase)) c++;
                return c;
            }
        }
        public List<SchemaValidationIssue> Issues = new List<SchemaValidationIssue>();
    }

    /// <summary>
    /// Validates workflow graphs strictly against the authoritative WorkflowComponentRegistry.
    /// Single source of truth: no duplicate node/port definitions.
    /// Enforces typed port compatibility, node availability, and human-confirmation gating
    /// for sensitive action nodes.
    /// </summary>
    public static class WorkflowNodeSchemaRegistry
    {
        public static bool IsRegistered(string nodeType) => WorkflowComponentRegistry.Find(nodeType) != null;

        public static bool IsNodeAvailable(string nodeType, out string unavailableReason)
        {
            unavailableReason = string.Empty;
            var def = WorkflowComponentRegistry.Find(nodeType);
            if (def == null)
            {
                unavailableReason = $"Node type '{nodeType}' is not registered in WorkflowComponentRegistry.";
                return false;
            }
            if (!def.IsAvailable)
            {
                unavailableReason = string.IsNullOrWhiteSpace(def.UnavailableReason)
                    ? $"Node type '{nodeType}' is currently unavailable."
                    : def.UnavailableReason;
                return false;
            }
            return true;
        }

        public static bool ArePortsCompatible(string fromNodeType, string fromPortId, string toNodeType, string toPortId)
        {
            return WorkflowComponentRegistry.ArePortsCompatible(fromNodeType, fromPortId, toNodeType, toPortId);
        }

        public static SchemaValidationReport ValidateGraph(WorkflowGraph graph, bool requireHumanConfirmationForActions = true)
        {
            var report = new SchemaValidationReport();
            if (graph == null)
            {
                report.Issues.Add(new SchemaValidationIssue { Code = "NULL_GRAPH", Message = "Workflow graph is null." });
                return report;
            }
            if (graph.Nodes == null || graph.Nodes.Count == 0)
            {
                report.Issues.Add(new SchemaValidationIssue { Code = "EMPTY_GRAPH", Message = "Workflow contains no nodes." });
                return report;
            }

            var nodeMap = new Dictionary<string, WorkflowNode>(StringComparer.Ordinal);
            foreach (var n in graph.Nodes)
            {
                if (string.IsNullOrWhiteSpace(n.NodeId))
                {
                    report.Issues.Add(new SchemaValidationIssue { Code = "MISSING_NODE_ID", Message = $"Node '{n.Title}' is missing a NodeId." });
                    continue;
                }
                if (nodeMap.ContainsKey(n.NodeId))
                {
                    report.Issues.Add(new SchemaValidationIssue { NodeId = n.NodeId, Code = "DUPLICATE_NODE_ID", Message = $"Duplicate NodeId '{n.NodeId}'." });
                    continue;
                }
                nodeMap[n.NodeId] = n;

                var def = WorkflowComponentRegistry.Find(n.NodeType);
                if (def == null)
                {
                    report.Issues.Add(new SchemaValidationIssue
                    {
                        NodeId = n.NodeId,
                        Code = "UNKNOWN_NODE_TYPE",
                        Message = $"Node type '{n.NodeType}' is not registered in WorkflowComponentRegistry."
                    });
                }
                else if (!def.IsAvailable)
                {
                    report.Issues.Add(new SchemaValidationIssue
                    {
                        NodeId = n.NodeId,
                        Code = "NODE_UNAVAILABLE",
                        Message = $"Node '{n.Title}' ({n.NodeType}) is unavailable: {def.UnavailableReason}"
                    });
                }
            }

            var confirmedActionInputs = new HashSet<string>(StringComparer.Ordinal);

            if (graph.Edges != null)
            {
                foreach (var e in graph.Edges)
                {
                    if (!nodeMap.TryGetValue(e.FromNodeId ?? string.Empty, out var fromNode) ||
                        !nodeMap.TryGetValue(e.ToNodeId ?? string.Empty, out var toNode))
                    {
                        report.Issues.Add(new SchemaValidationIssue
                        {
                            Code = "DANGLING_EDGE",
                            Message = $"Edge '{e.FromNodeId}:{e.FromPortId} -> {e.ToNodeId}:{e.ToPortId}' references a missing node."
                        });
                        continue;
                    }

                    if (string.Equals(fromNode.NodeType, "human_confirmation", StringComparison.Ordinal) &&
                        string.Equals(toNode.NodeType, "approved_action", StringComparison.Ordinal))
                    {
                        confirmedActionInputs.Add(toNode.NodeId);
                    }

                    if (IsRegistered(fromNode.NodeType) && IsRegistered(toNode.NodeType) &&
                        !ArePortsCompatible(fromNode.NodeType, e.FromPortId, toNode.NodeType, e.ToPortId))
                    {
                        report.Issues.Add(new SchemaValidationIssue
                        {
                            Code = "INCOMPATIBLE_PORTS",
                            Message = $"Incompatible connection '{fromNode.NodeType}.{e.FromPortId} -> {toNode.NodeType}.{e.ToPortId}'."
                        });
                    }
                }
            }

            // Strict authorization enforcement: approved_action MUST be gated by human_confirmation
            if (requireHumanConfirmationForActions)
            {
                foreach (var n in graph.Nodes)
                {
                    if (string.Equals(n.NodeType, "approved_action", StringComparison.Ordinal) &&
                        !confirmedActionInputs.Contains(n.NodeId))
                    {
                        report.Issues.Add(new SchemaValidationIssue
                        {
                            Severity = "Error",
                            NodeId = n.NodeId,
                            Code = "UNCONFIRMED_SENSITIVE_ACTION",
                            Message = $"Sensitive action node '{n.Title}' ({n.NodeId}) must be gated by a 'human_confirmation' node."
                        });
                    }
                }
            }

            return report;
        }
    }
}
