using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace XRAI.Toolkit.Runtime.Actions
{
    /// <summary>
    /// Single-use, expiring runtime approval token bound to a specific request ID,
    /// action ID, target object ID, and canonical parameter hash.
    /// Prevents model-generated text, replayed approvals, expired approvals, or
    /// mismatched parameters from authorizing sensitive action execution.
    /// </summary>
    public sealed class ActionApprovalToken
    {
        public string TokenId { get; }
        public string RequestId { get; }
        public string ActionId { get; }
        public string TargetObjectId { get; }
        public string ParameterHash { get; }
        public DateTime ExpiresUtc { get; }
        public bool Consumed { get; internal set; }

        internal ActionApprovalToken(
            string tokenId,
            string requestId,
            string actionId,
            string targetObjectId,
            string parameterHash,
            DateTime expiresUtc)
        {
            TokenId = tokenId;
            RequestId = requestId;
            ActionId = actionId;
            TargetObjectId = targetObjectId ?? string.Empty;
            ParameterHash = parameterHash;
            ExpiresUtc = expiresUtc;
        }
    }

    public sealed class ActionAuthorizationResult
    {
        public bool Authorized { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class ActionAuthorizationService
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, ActionApprovalToken> _issued =
            new Dictionary<string, ActionApprovalToken>(StringComparer.Ordinal);

        public ActionApprovalToken IssueApproval(
            string requestId,
            string actionId,
            string targetObjectId,
            IReadOnlyDictionary<string, string> parameters,
            TimeSpan? ttl = null)
        {
            if (string.IsNullOrWhiteSpace(requestId)) throw new ArgumentException("requestId is required.");
            if (string.IsNullOrWhiteSpace(actionId)) throw new ArgumentException("actionId is required.");

            string tokenId = Guid.NewGuid().ToString("N");
            string paramHash = ComputeParameterHash(parameters);
            DateTime expires = DateTime.UtcNow.Add(ttl ?? TimeSpan.FromMinutes(2));

            var token = new ActionApprovalToken(tokenId, requestId, actionId, targetObjectId, paramHash, expires);
            lock (_lock)
            {
                _issued[tokenId] = token;
            }
            return token;
        }

        public ActionAuthorizationResult ConsumeAndValidate(
            string tokenId,
            string requestId,
            string actionId,
            string targetObjectId,
            IReadOnlyDictionary<string, string> parameters,
            DateTime? nowUtc = null)
        {
            if (string.IsNullOrWhiteSpace(tokenId))
                return Deny("MISSING_TOKEN", "No runtime approval token was provided.");

            lock (_lock)
            {
                if (!_issued.TryGetValue(tokenId, out var token))
                    return Deny("UNKNOWN_TOKEN", "Approval token was not issued by the authorization service.");

                if (token.Consumed)
                    return Deny("REPLAYED_TOKEN", "Approval token has already been consumed.");

                DateTime now = nowUtc ?? DateTime.UtcNow;
                if (now > token.ExpiresUtc)
                    return Deny("EXPIRED_TOKEN", "Approval token has expired.");

                if (!string.Equals(token.RequestId, requestId, StringComparison.Ordinal))
                    return Deny("REQUEST_MISMATCH", $"Token request ID mismatch.");

                if (!string.Equals(token.ActionId, actionId, StringComparison.Ordinal))
                    return Deny("ACTION_MISMATCH", $"Token action ID mismatch.");

                if (!string.Equals(token.TargetObjectId, targetObjectId ?? string.Empty, StringComparison.Ordinal))
                    return Deny("TARGET_MISMATCH", $"Token target object ID mismatch.");

                string currentHash = ComputeParameterHash(parameters);
                if (!string.Equals(token.ParameterHash, currentHash, StringComparison.Ordinal))
                    return Deny("PARAMETER_MISMATCH", "Action parameters do not match the approved parameter hash.");

                token.Consumed = true;
                return new ActionAuthorizationResult
                {
                    Authorized = true,
                    Code = "AUTHORIZED",
                    Reason = "Approval token verified and consumed."
                };
            }
        }

        public static string ComputeParameterHash(IReadOnlyDictionary<string, string> parameters)
        {
            var sb = new StringBuilder();
            if (parameters != null)
            {
                var keys = new List<string>(parameters.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys)
                {
                    parameters.TryGetValue(k, out string v);
                    sb.Append(k).Append('=').Append(v ?? string.Empty).Append(';');
                }
            }
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                return Convert.ToBase64String(bytes);
            }
        }

        private static ActionAuthorizationResult Deny(string code, string reason) =>
            new ActionAuthorizationResult { Authorized = false, Code = code, Reason = reason };
    }
}
