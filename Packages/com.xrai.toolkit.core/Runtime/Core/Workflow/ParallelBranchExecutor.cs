using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Workflow
{
    /// <summary>
    /// Bounded parallel branch executor for workflow automation (H11).
    /// Caps concurrency via SemaphoreSlim and propagates CancellationToken safely.
    /// </summary>
    public static class ParallelBranchExecutor
    {
        public static async Task<IReadOnlyList<T>> ExecuteAllAsync<T>(
            IReadOnlyList<Func<CancellationToken, Task<T>>> branches,
            int maxConcurrency = 4,
            CancellationToken cancellationToken = default)
        {
            if (branches == null || branches.Count == 0) return Array.Empty<T>();
            int limit = Math.Max(1, maxConcurrency);
            var results = new T[branches.Count];

            using (var gate = new SemaphoreSlim(limit, limit))
            {
                var tasks = new List<Task>(branches.Count);
                for (int i = 0; i < branches.Count; i++)
                {
                    int idx = i;
                    var branch = branches[idx];
                    tasks.Add(Task.Run(async () =>
                    {
                        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                        try
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            results[idx] = await branch(cancellationToken).ConfigureAwait(false);
                        }
                        finally
                        {
                            gate.Release();
                        }
                    }, cancellationToken));
                }
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            return results;
        }
    }
}
