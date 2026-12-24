using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Safety
{
    public sealed class GroundingCheckResult
    {
        public bool IsGrounded;
        public string Reason = string.Empty;
    }

    /// <summary>
    /// Verifies that an assistant response cites or reflects provided evidence IDs,
    /// flagging ungrounded answers for abstention (I09).
    /// </summary>
    public static class EvidenceGroundingChecker
    {
        public static GroundingCheckResult Verify(string answer, IReadOnlyList<string> requiredEvidenceIds)
        {
            if (string.IsNullOrWhiteSpace(answer))
                return new GroundingCheckResult { IsGrounded = false, Reason = "Answer is empty." };

            if (requiredEvidenceIds == null || requiredEvidenceIds.Count == 0)
                return new GroundingCheckResult { IsGrounded = true, Reason = "No mandatory evidence IDs specified." };

            for (int i = 0; i < requiredEvidenceIds.Count; i++)
            {
                string id = requiredEvidenceIds[i];
                if (!string.IsNullOrWhiteSpace(id) && answer.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0)
                    return new GroundingCheckResult { IsGrounded = true, Reason = $"Cited evidence '{id}'." };
            }
            return new GroundingCheckResult { IsGrounded = false, Reason = "Response did not reference any required evidence ID." };
        }
    }
}
