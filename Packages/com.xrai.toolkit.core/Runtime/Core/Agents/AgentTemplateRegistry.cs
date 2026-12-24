using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Agents
{
    [Serializable]
    public sealed class AgentTemplateProfile
    {
        public string TemplateId = string.Empty;
        public string DisplayName = string.Empty;
        public string Role = string.Empty;
        public string SystemInstruction = string.Empty;
        public int DefaultMaxSteps = 4;
    }

    /// <summary>
    /// Registry of reusable agent templates (C12).
    /// </summary>
    public static class AgentTemplateRegistry
    {
        private static readonly Dictionary<string, AgentTemplateProfile> Templates =
            new Dictionary<string, AgentTemplateProfile>(StringComparer.OrdinalIgnoreCase);

        static AgentTemplateRegistry()
        {
            Register(new AgentTemplateProfile { TemplateId = "researcher", DisplayName = "Research Agent", Role = "Researcher", SystemInstruction = "Gather grounded facts and cite sources concisely." });
            Register(new AgentTemplateProfile { TemplateId = "planner", DisplayName = "Planner Agent", Role = "Planner", SystemInstruction = "Break the user goal into safe, bounded, verifiable steps." });
            Register(new AgentTemplateProfile { TemplateId = "reviewer", DisplayName = "Safety Reviewer", Role = "Reviewer", SystemInstruction = "Check proposed outputs for accuracy, evidence grounding, and safety." });
        }

        public static void Register(AgentTemplateProfile profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.TemplateId)) return;
            Templates[profile.TemplateId.Trim()] = profile;
        }

        public static bool TryGet(string id, out AgentTemplateProfile profile) =>
            Templates.TryGetValue(id ?? string.Empty, out profile);

        public static IReadOnlyCollection<AgentTemplateProfile> GetAll() =>
            new List<AgentTemplateProfile>(Templates.Values);
    }
}
