using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Workflow
{
    [Serializable]
    public sealed class WorkflowSnapshot
    {
        public string VersionTag = string.Empty;
        public string GraphJson = string.Empty;
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// In-memory workflow version history supporting snapshot creation, diff count, and rollback (J11).
    /// </summary>
    public sealed class WorkflowVersionHistory
    {
        private readonly List<WorkflowSnapshot> _snapshots = new List<WorkflowSnapshot>();

        public void SaveSnapshot(string versionTag, WorkflowGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            _snapshots.Add(new WorkflowSnapshot
            {
                VersionTag = string.IsNullOrWhiteSpace(versionTag) ? $"v{_snapshots.Count + 1}" : versionTag.Trim(),
                GraphJson = graph.ToJson(),
                CreatedUtc = DateTime.UtcNow
            });
        }

        public IReadOnlyList<WorkflowSnapshot> GetSnapshots() => _snapshots.ToArray();

        public WorkflowGraph Restore(string versionTag)
        {
            for (int i = _snapshots.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_snapshots[i].VersionTag, versionTag, StringComparison.OrdinalIgnoreCase))
                    return WorkflowGraph.FromJson(_snapshots[i].GraphJson);
            }
            return null;
        }
    }
}
