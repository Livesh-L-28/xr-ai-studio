using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Runtime.Configuration
{
    /// <summary>
    /// Versioned, reusable XR AI Studio 2.0 application asset.
    /// References workflow, provider profile ID, knowledge base IDs, prompts, memory,
    /// voice, vision, tool permissions, and deployment settings.
    /// Raw API credentials MUST NEVER be stored in this asset.
    /// </summary>
    [CreateAssetMenu(fileName = "XraiApplication", menuName = "XR AI Studio/Application Asset")]
    public sealed class XraiApplicationAsset : ScriptableObject
    {
        public string SchemaVersion = "2.0.0";
        public string ApplicationId = Guid.NewGuid().ToString("N");
        public string DisplayName = "New AI Application";
        [TextArea(2, 4)]
        public string Description = string.Empty;
        public string TemplateId = "ai_chatbot";

        [Header("Workflow")]
        public WorkflowAsset Workflow;
        public bool ApplyApplicationConfiguration;
        [TextArea(2, 8)]
        public string EmbeddedWorkflowJson = string.Empty;

        [Header("Provider & Prompt (No Raw Credentials)")]
        public string ProviderId = "mock";
        public string Model = "mock";
        public string EndpointUrl = "http://127.0.0.1:11434";
        public string CredentialEnvVarName = "XRAI_AI_BEARER_TOKEN";
        [TextArea(2, 6)]
        public string SystemPrompt = "You are a helpful, concise XR AI assistant.";

        [Header("Knowledge, Memory & Agents")]
        public List<string> KnowledgeBaseIds = new List<string>();
        public string MemorySessionId = "default-session";
        public int MaxMemoryTurns = 10;
        public bool EnablePersistentMemory;
        public string AgentProfileId = string.Empty;

        [Header("Voice, Vision & Scene")]
        public bool EnableVoice;
        public bool EnableVision;
        public string SceneContextProfileId = string.Empty;

        [Header("Permissions & Deployment")]
        public List<string> AllowedActionIds = new List<string>();
        public bool RequireHumanConfirmationForActions = true;
        public string DeploymentProfile = "development";

        public WorkflowGraph ResolveWorkflowGraph() => ResolveWorkflowGraph(ApplyApplicationConfiguration);

        /// <summary>Returns a detached graph. Configuration override is explicit to preserve existing authored workflows.
        /// Application permission fields can constrain host policy, never grant registry permission.</summary>
        public WorkflowGraph ResolveWorkflowGraph(bool applyApplicationConfiguration)
        {
            var source = Workflow != null ? Workflow.LoadGraph() :
                string.IsNullOrWhiteSpace(EmbeddedWorkflowJson) ? null : WorkflowGraph.FromJson(EmbeddedWorkflowJson);
            if (source == null) return null;
            var graph = WorkflowGraph.FromJson(source.ToJson());
            if (!applyApplicationConfiguration) return graph;
            string provider = (ProviderId ?? string.Empty).Trim().ToLowerInvariant();
            var builtins = new[] { "mock", "ollama", "openai_compatible", "rest", "gemini", "claude", "azure_openai" };
            if (!builtins.Contains(provider) && !XRAI.Toolkit.Runtime.Extensibility.XraiProviderRegistry.RegisteredLlmProviderIds.Contains(provider, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Application provider is not registered.");
            if (string.IsNullOrWhiteSpace(Model)) throw new InvalidOperationException("Application model is required.");
            if (EnableVoice && !graph.Nodes.Any(node => node.NodeType == "text_to_speech" || node.NodeType == "speech_to_text"))
                throw new InvalidOperationException("Application requests voice but its workflow has no voice nodes.");
            if (EnableVision && !graph.Nodes.Any(node => node.NodeType == "vision_input"))
                throw new InvalidOperationException("Application requests vision but its workflow has no vision node.");
            foreach (var node in graph.Nodes)
            {
                if (node.NodeType == "llm")
                {
                    node.ProviderMode = provider;
                    node.Model = Model;
                    node.EndpointUrl = EndpointUrl;
                    node.BearerEnvVarName = CredentialEnvVarName;
                    node.SystemPrompt = SystemPrompt;
                    node.OverrideModel = true;
                    node.OverrideEndpointUrl = true;
                }
                if (node.NodeType == "system_prompt") node.SystemPrompt = SystemPrompt;
                if (node.NodeType == "memory")
                {
                    node.MaxRetainedTurns = Math.Max(1, MaxMemoryTurns);
                    node.PersistToDisk = EnablePersistentMemory;
                    node.SessionId = string.IsNullOrWhiteSpace(MemorySessionId) || MemorySessionId == "default-session"
                        ? "application-" + ApplicationId + "-" + node.NodeId : MemorySessionId;
                }
                if ((node.NodeType == "rag" || node.NodeType == "llm") && KnowledgeBaseIds != null && KnowledgeBaseIds.Count > 0)
                {
                    if (KnowledgeBaseIds.Count == 1) node.KnowledgeBaseId = KnowledgeBaseIds[0];
                    else if (!KnowledgeBaseIds.Contains(node.KnowledgeBaseId))
                        throw new InvalidOperationException("Assign each workflow knowledge node to one of the application's explicit knowledge bases.");
                }
            }
            graph.EnforceApplicationActionPolicy = true;
            graph.ApplicationAllowedActionIds = new List<string>(AllowedActionIds ?? new List<string>());
            graph.ApplicationRequiresActionApproval = RequireHumanConfirmationForActions;
            return graph;
        }
    }
}
