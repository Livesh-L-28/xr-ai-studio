using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Events;

namespace XRAI.Toolkit.Runtime.Tools
{
    /// <summary>
    /// Wraps a UnityEvent&lt;string&gt; as a registered, allowlisted, auditable tool in XraiToolRegistry (H03).
    /// </summary>
    public sealed class UnityEventToolAdapter : IXraiToolHandler
    {
        private readonly UnityEvent<string> _unityEvent;
        public XraiToolDescriptor Descriptor { get; }

        public UnityEventToolAdapter(
            string toolId,
            string displayName,
            UnityEvent<string> unityEvent,
            bool requiresHumanConfirmation = true)
        {
            _unityEvent = unityEvent ?? throw new ArgumentNullException(nameof(unityEvent));
            Descriptor = new XraiToolDescriptor
            {
                ToolId = toolId,
                DisplayName = displayName,
                Kind = XraiToolKind.UnityAction,
                RequiresHumanConfirmation = requiresHumanConfirmation
            };
        }

        public Task<XraiToolExecutionResult> ExecuteAsync(
            IReadOnlyDictionary<string, string> parameters,
            bool dryRun,
            CancellationToken cancellationToken)
        {
            string arg = string.Empty;
            if (parameters != null && parameters.TryGetValue("payload", out string p))
                arg = p ?? string.Empty;

            if (dryRun)
                return Task.FromResult(new XraiToolExecutionResult { Succeeded = true, DryRun = true, Output = $"DRY_RUN UnityEvent:{arg}" });

            _unityEvent.Invoke(arg);
            return Task.FromResult(new XraiToolExecutionResult { Succeeded = true, Output = $"Invoked UnityEvent:{arg}" });
        }
    }
}
