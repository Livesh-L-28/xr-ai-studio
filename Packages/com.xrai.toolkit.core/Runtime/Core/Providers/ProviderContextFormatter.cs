using System;
using System.Collections.Generic;
using System.Text;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>Builds readable, explicitly untrusted context blocks for model user messages.</summary>
    public static class ProviderContextFormatter
    {
        public static string Format(XrContextSnapshot context)
        {
            if (context?.Properties == null || context.Properties.Count == 0) return string.Empty;
            var output = new StringBuilder();
            bool hasEvidence = context.Properties.TryGetValue("retrieved_evidence", out string evidence) && !string.IsNullOrWhiteSpace(evidence);
            if (hasEvidence)
            {
                if (evidence.TrimStart().StartsWith("[UNTRUSTED_EVIDENCE]", StringComparison.Ordinal))
                    output.AppendLine(evidence);
                else output.Append("[UNTRUSTED_EVIDENCE]\n").Append(evidence).AppendLine("\n[/UNTRUSTED_EVIDENCE]");
            }

            var scene = new List<KeyValuePair<string, string>>();
            foreach (var property in context.Properties)
            {
                if (property.Key == "conversation_history" || property.Key == "image_base64" || property.Key == "retrieved_evidence") continue;
                if (!string.IsNullOrWhiteSpace(property.Key)) scene.Add(property);
            }
            if (scene.Count > 0)
            {
                output.AppendLine("[UNTRUSTED_SCENE_CONTEXT]");
                foreach (var property in scene)
                {
                    output.Append("- ").Append(property.Key).Append(": ").AppendLine(property.Value ?? string.Empty);
                }
                output.Append("[/UNTRUSTED_SCENE_CONTEXT]");
            }
            return output.ToString().Trim();
        }
    }
}
