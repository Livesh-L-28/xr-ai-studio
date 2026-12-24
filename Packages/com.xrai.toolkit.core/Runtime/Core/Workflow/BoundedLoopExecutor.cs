using System;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Workflow
{
    public sealed class BoundedLoopResult
    {
        public int IterationsExecuted;
        public bool StoppedEarly;
        public bool HitIterationLimit;
    }

    /// <summary>
    /// Safe bounded loop executor preventing unrestricted cycles in automation workflows (H10).
    /// </summary>
    public static class BoundedLoopExecutor
    {
        public static async Task<BoundedLoopResult> RunAsync(
            int maxIterations,
            Func<int, CancellationToken, Task<bool>> shouldContinueBody,
            CancellationToken cancellationToken = default)
        {
            if (shouldContinueBody == null) throw new ArgumentNullException(nameof(shouldContinueBody));
            int limit = Math.Max(1, maxIterations);
            var res = new BoundedLoopResult();

            for (int i = 0; i < limit; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                res.IterationsExecuted++;
                bool keepGoing = await shouldContinueBody(i, cancellationToken).ConfigureAwait(false);
                if (!keepGoing)
                {
                    res.StoppedEarly = true;
                    return res;
                }
            }
            res.HitIterationLimit = true;
            return res;
        }
    }
}
