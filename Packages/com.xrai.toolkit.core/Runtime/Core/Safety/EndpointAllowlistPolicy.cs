using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Safety
{
    /// <summary>
    /// Host/scheme allowlist guard for outbound HTTP/REST/MCP/Vision tool calls (I11).
    /// </summary>
    public sealed class EndpointAllowlistPolicy
    {
        private readonly HashSet<string> _allowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void AllowHost(string host)
        {
            if (!string.IsNullOrWhiteSpace(host))
                _allowedHosts.Add(host.Trim());
        }

        public bool IsAllowed(string url, out string reason)
        {
            reason = string.Empty;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                reason = "Invalid URL.";
                return false;
            }
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                reason = $"Scheme '{uri.Scheme}' is not permitted.";
                return false;
            }
            if (!_allowedHosts.Contains(uri.Host))
            {
                reason = $"Host '{uri.Host}' is not in the allowlist.";
                return false;
            }
            return true;
        }
    }
}
