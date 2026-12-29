using System;
using System.Collections.Generic;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [Serializable]
    public sealed class ManagedAgentRole
    {
        public string agentId = "worker";
        public string role = "Worker";
        [TextArea] public string instructions = "Answer using the provided facts.";
        public LlmProviderProfileAsset provider;
    }
    [CreateAssetMenu(fileName = "AgentManagerProfile", menuName = "XR AI Toolkit/Profiles/Agent Manager Profile")]
    public sealed class XraiAgentManagerProfileAsset : XraiVersionedProfileAsset
    {
        public List<ManagedAgentRole> roles = new List<ManagedAgentRole>();
        public int maxSteps = 6;
        public float timeBudgetSeconds = 60;
    }
}
