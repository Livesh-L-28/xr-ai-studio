using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Tools
{
    /// <summary>
    /// Controlled read-only database query tool wrapper with allowlisted query validation (H04).
    /// Rejects mutating SQL keywords (DROP, DELETE, UPDATE, INSERT, ALTER, TRUNCATE).
    /// </summary>
    public sealed class SafeReadOnlyDatabaseTool : IXraiToolHandler
    {
        private static readonly string[] ForbiddenKeywords = { "DROP ", "DELETE ", "UPDATE ", "INSERT ", "ALTER ", "TRUNCATE " };
        private readonly Func<string, CancellationToken, Task<string>> _queryExecutor;

        public XraiToolDescriptor Descriptor { get; }

        public SafeReadOnlyDatabaseTool(string toolId, string displayName, Func<string, CancellationToken, Task<string>> queryExecutor)
        {
            _queryExecutor = queryExecutor ?? throw new ArgumentNullException(nameof(queryExecutor));
            Descriptor = new XraiToolDescriptor
            {
                ToolId = toolId,
                DisplayName = displayName,
                Kind = XraiToolKind.CSharpFunction,
                RequiresHumanConfirmation = true
            };
        }

        public async Task<XraiToolExecutionResult> ExecuteAsync(
            IReadOnlyDictionary<string, string> parameters,
            bool dryRun,
            CancellationToken cancellationToken)
        {
            string sql = string.Empty;
            if (parameters != null) parameters.TryGetValue("sql", out sql);
            string upper = (sql ?? string.Empty).Trim().ToUpperInvariant();

            if (!upper.StartsWith("SELECT ", StringComparison.Ordinal))
                return new XraiToolExecutionResult { Rejected = true, ErrorMessage = "Only read-only SELECT queries are permitted." };

            foreach (var kw in ForbiddenKeywords)
            {
                if (upper.Contains(kw))
                    return new XraiToolExecutionResult { Rejected = true, ErrorMessage = $"Forbidden SQL keyword detected: {kw.Trim()}" };
            }

            if (dryRun)
                return new XraiToolExecutionResult { Succeeded = true, DryRun = true, Output = $"DRY_RUN SQL: {sql}" };

            string output = await _queryExecutor(sql, cancellationToken).ConfigureAwait(false);
            return new XraiToolExecutionResult { Succeeded = true, Output = output ?? string.Empty };
        }
    }
}
