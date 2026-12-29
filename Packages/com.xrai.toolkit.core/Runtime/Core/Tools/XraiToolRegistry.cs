using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Tools
{
    public enum XraiToolKind
    {
        CSharpFunction,
        UnityAction,
        RestApi,
        Webhook,
        McpClientTool
    }

    [Serializable]
    public sealed class XraiToolDescriptor
    {
        public string ToolId = string.Empty;
        public string DisplayName = string.Empty;
        public string Description = string.Empty;
        public XraiToolKind Kind = XraiToolKind.CSharpFunction;
        public string ParametersJsonSchema = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";
        public bool RequiresHumanConfirmation = true;
        public bool IsAllowedByDefault;
        public int TimeoutSeconds = 15;
    }

    public sealed class XraiToolAuditEntry
    {
        public string ToolId = string.Empty;
        public string RequestId = string.Empty;
        public bool DryRun;
        public bool Succeeded;
        public bool Rejected;
        public string Reason = string.Empty;
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    public sealed class XraiToolExecutionResult
    {
        public bool Succeeded;
        public bool Rejected;
        public bool DryRun;
        public string Output = string.Empty;
        public string ErrorMessage = string.Empty;
    }

    public interface IXraiToolHandler
    {
        XraiToolDescriptor Descriptor { get; }
        Task<XraiToolExecutionResult> ExecuteAsync(
            IReadOnlyDictionary<string, string> parameters,
            bool dryRun,
            CancellationToken cancellationToken);
    }

    /// <summary>
    /// Secure tool & MCP-compatible registry with explicit allowlist, dry-run execution,
    /// human-confirmation gating, and immutable audit logging.
    /// Does not permit arbitrary shell execution, unrestricted reflection, or generated C#.
    /// </summary>
    public sealed class XraiToolRegistry
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, IXraiToolHandler> _tools =
            new Dictionary<string, IXraiToolHandler>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _allowedToolIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<XraiToolAuditEntry> _auditLog = new List<XraiToolAuditEntry>();

        public void Register(IXraiToolHandler handler, bool allowExecution = false)
        {
            if (handler?.Descriptor == null || string.IsNullOrWhiteSpace(handler.Descriptor.ToolId))
                throw new ArgumentException("Valid IXraiToolHandler with ToolId is required.");

            string id = handler.Descriptor.ToolId.Trim();
            lock (_lock)
            {
                _tools[id] = handler;
                if (allowExecution || handler.Descriptor.IsAllowedByDefault)
                    _allowedToolIds.Add(id);
            }
        }

        public void SetAllowed(string toolId, bool allowed)
        {
            if (string.IsNullOrWhiteSpace(toolId)) return;
            lock (_lock)
            {
                if (allowed) _allowedToolIds.Add(toolId.Trim());
                else _allowedToolIds.Remove(toolId.Trim());
            }
        }

        public bool IsExecutionAllowed(string toolId)
        {
            if (string.IsNullOrWhiteSpace(toolId)) return false;
            lock (_lock) return _tools.ContainsKey(toolId) && _allowedToolIds.Contains(toolId);
        }

        public IReadOnlyList<XraiToolDescriptor> ListTools()
        {
            var list = new List<XraiToolDescriptor>();
            lock (_lock)
            {
                foreach (var h in _tools.Values) list.Add(h.Descriptor);
            }
            return list;
        }

        public IReadOnlyList<XraiToolAuditEntry> GetAuditLog()
        {
            lock (_lock) { return new List<XraiToolAuditEntry>(_auditLog); }
        }

        public async Task<XraiToolExecutionResult> InvokeAsync(
            string toolId,
            string requestId,
            IReadOnlyDictionary<string, string> parameters,
            bool humanConfirmed = false,
            bool dryRun = false,
            CancellationToken cancellationToken = default)
        {
            IXraiToolHandler handler;
            bool isAllowed;
            lock (_lock)
            {
                _tools.TryGetValue(toolId ?? string.Empty, out handler);
                isAllowed = !string.IsNullOrWhiteSpace(toolId) && _allowedToolIds.Contains(toolId);
            }

            if (handler == null)
                return RecordReject(toolId, requestId, dryRun, $"Tool '{toolId}' is not registered.");

            if (!isAllowed)
                return RecordReject(toolId, requestId, dryRun, $"Tool '{toolId}' is not authorized by allowlist.");

            if (handler.Descriptor.RequiresHumanConfirmation && !humanConfirmed && !dryRun)
                return RecordReject(toolId, requestId, dryRun, $"Tool '{toolId}' requires explicit human confirmation.");

            try
            {
                var res = await handler.ExecuteAsync(parameters ?? new Dictionary<string, string>(), dryRun, cancellationToken);
                if (res != null) res.ErrorMessage = ToolkitDiagnosticRegistry.RedactSensitive(res.ErrorMessage);
                lock (_lock)
                {
                    _auditLog.Add(new XraiToolAuditEntry
                    {
                        ToolId = toolId,
                        RequestId = requestId ?? string.Empty,
                        DryRun = dryRun,
                        Succeeded = res != null && res.Succeeded,
                        Rejected = res != null && res.Rejected,
                        Reason = res?.ErrorMessage ?? "OK"
                    });
                }
                return res ?? new XraiToolExecutionResult { Succeeded = false, ErrorMessage = "Null tool result." };
            }
            catch (Exception ex)
            {
                return RecordReject(toolId, requestId, dryRun, ex.Message);
            }
        }

        private XraiToolExecutionResult RecordReject(string toolId, string requestId, bool dryRun, string reason)
        {
            reason = ToolkitDiagnosticRegistry.RedactSensitive(reason);
            lock (_lock)
            {
                _auditLog.Add(new XraiToolAuditEntry
                {
                    ToolId = toolId ?? string.Empty,
                    RequestId = requestId ?? string.Empty,
                    DryRun = dryRun,
                    Succeeded = false,
                    Rejected = true,
                    Reason = reason
                });
            }
            return new XraiToolExecutionResult { Succeeded = false, Rejected = true, DryRun = dryRun, ErrorMessage = reason };
        }
    }
}
