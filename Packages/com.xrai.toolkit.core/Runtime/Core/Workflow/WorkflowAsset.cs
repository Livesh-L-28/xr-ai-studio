using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;

namespace XRAI.Toolkit.Runtime.Workflow
{
    /// <summary>
    /// Persistent Unity ScriptableObject asset storing a serialized XR AI WorkflowGraph
    /// and its referenced reusable configuration profiles for runtime builds.
    /// </summary>
    [CreateAssetMenu(fileName = "NewAiWorkflow", menuName = "XR AI Toolkit/Workflow Asset", order = 10)]
    public sealed class WorkflowAsset : ScriptableObject
    {
        [TextArea(6, 20)]
        [SerializeField] private string graphJson = string.Empty;

        [SerializeField] private List<XraiVersionedProfileAsset> assignedProfiles = new List<XraiVersionedProfileAsset>();
        [SerializeField] private DeploymentProfileAsset deploymentProfile;

        public string GraphJson
        {
            get => graphJson;
            set => graphJson = value ?? string.Empty;
        }

        public List<XraiVersionedProfileAsset> AssignedProfiles => assignedProfiles;
        public DeploymentProfileAsset DeploymentProfile
        {
            get => deploymentProfile;
            set => deploymentProfile = value;
        }

        public void RegisterProfile(XraiVersionedProfileAsset profile)
        {
            if (profile == null) return;
            if (!assignedProfiles.Contains(profile)) assignedProfiles.Add(profile);
        }

        public T ResolveProfile<T>(string profileName) where T : XraiVersionedProfileAsset
        {
            if (string.IsNullOrWhiteSpace(profileName)) return null;
            for (int i = 0; i < assignedProfiles.Count; i++)
            {
                if (assignedProfiles[i] is T typed &&
                    string.Equals(typed.name, profileName, StringComparison.OrdinalIgnoreCase))
                {
                    return typed;
                }
            }
            return null;
        }

        public WorkflowGraph LoadGraph()
        {
            return WorkflowGraph.FromJson(graphJson) ?? new WorkflowGraph { WorkflowName = name };
        }

        public void SaveGraph(WorkflowGraph graph)
        {
            if (graph == null) return;
            graphJson = graph.ToJson();
        }
    }
}
