using System;
using System.Collections.Generic;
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

        public WorkflowGraph ResolveWorkflowGraph()
        {
            if (Workflow != null)
            {
                return Workflow.LoadGraph();
            }
            if (!string.IsNullOrWhiteSpace(EmbeddedWorkflowJson))
                return WorkflowGraph.FromJson(EmbeddedWorkflowJson);
            return null;
        }
    }
}
