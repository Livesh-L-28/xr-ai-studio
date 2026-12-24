using System;

namespace XRAI.Toolkit.Runtime.Workflow
{
    public sealed class WorkflowMigrationResult
    {
        public bool Migrated;
        public string SourceVersion = "0.1.0";
        public string TargetVersion = "2.0.0";
        public WorkflowGraph Graph;
        public string Summary = string.Empty;
    }

    /// <summary>
    /// Upgrades legacy v0.1.0 workflow JSON payloads to v2.0 schemas without mutating source assets.
    /// </summary>
    public static class WorkflowMigrationService
    {
        public const string CurrentSchemaVersion = "2.0.0";

        public static WorkflowMigrationResult MigrateFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("Workflow JSON cannot be empty.");

            var graph = WorkflowGraph.FromJson(json);
            if (graph == null)
                throw new InvalidOperationException("Failed to deserialize WorkflowGraph JSON.");

            int normalizedNodes = 0;
            if (graph.Nodes != null)
            {
                foreach (var node in graph.Nodes)
                {
                    if (string.IsNullOrWhiteSpace(node.NodeId))
                    {
                        node.NodeId = Guid.NewGuid().ToString("N");
                        normalizedNodes++;
                    }
                    if (string.IsNullOrWhiteSpace(node.Title))
                    {
                        node.Title = node.NodeType;
                        normalizedNodes++;
                    }
                }
            }

            return new WorkflowMigrationResult
            {
                Migrated = true,
                SourceVersion = "0.1.0",
                TargetVersion = CurrentSchemaVersion,
                Graph = graph,
                Summary = $"Migrated workflow '{graph.WorkflowName}' ({graph.Nodes?.Count ?? 0} nodes, {graph.Edges?.Count ?? 0} edges, {normalizedNodes} normalized fields)."
            };
        }
    }
}
