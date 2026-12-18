using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    public enum WelcomePresetKind
    {
        AiChatAssistant,
        KnowledgeAssistant,
        ContextAwareAi,
        AiGuidedTraining,
        VoiceAssistant,
        CustomWorkflow
    }

    public readonly struct NodeStatusInfo
    {
        public bool IsConfigured { get; }
        public bool IsConnected { get; }
        public string BadgeText { get; }

        public NodeStatusInfo(bool isConfigured, bool isConnected, string badgeText)
        {
            IsConfigured = isConfigured;
            IsConnected = isConnected;
            BadgeText = badgeText;
        }
    }

    /// <summary>
    /// Pure UX helpers for category styling, collision-free placement, connection suggestions,
    /// Simple/Advanced Inspector field filtering, and Welcome Screen presets.
    /// </summary>
    public static class WorkflowStudioUxHelpers
    {
        public const float DefaultNodeWidth = 280f;
        public const float DefaultNodeHeight = 160f;
        public const float DefaultCollisionPadding = 40f;

        public static string GetCategoryIcon(NodeCategory cat) => cat switch
        {
            NodeCategory.Input => "[IN]",
            NodeCategory.LLM => "[AI]",
            NodeCategory.RAG => "[KB]",
            NodeCategory.Context => "[XR]",
            NodeCategory.Memory => "[MEM]",
            NodeCategory.Evaluation => "[EVAL]",
            NodeCategory.SOP => "[SOP]",
            NodeCategory.Logic => "[IF]",
            NodeCategory.Voice => "[VOX]",
            _ => "[OUT]"
        };

        public static Color GetCategoryColor(NodeCategory cat) => cat switch
        {
            NodeCategory.Input => new Color(0.20f, 0.48f, 0.78f),
            NodeCategory.LLM => new Color(0.45f, 0.30f, 0.78f),
            NodeCategory.RAG => new Color(0.16f, 0.56f, 0.52f),
            NodeCategory.Context => new Color(0.22f, 0.58f, 0.32f),
            NodeCategory.Memory => new Color(0.55f, 0.45f, 0.18f),
            NodeCategory.Evaluation => new Color(0.75f, 0.42f, 0.15f),
            NodeCategory.SOP => new Color(0.72f, 0.28f, 0.24f),
            NodeCategory.Logic => new Color(0.38f, 0.42f, 0.48f),
            NodeCategory.Voice => new Color(0.65f, 0.28f, 0.58f),
            _ => new Color(0.25f, 0.50f, 0.40f)
        };

        public static IReadOnlyList<string> GetSuggestedNextNodeTypes(string nodeType) => nodeType switch
        {
            "user_question" or "scene_event" => new[] { "ask_ai", "capture_context", "grounded_guidance" },
            "capture_context" => new[] { "ask_ai", "grounded_guidance" },
            "ask_ai" => new[] { "display_answer", "speak_response", "evaluate_response" },
            "grounded_guidance" => new[] { "validate_citation", "display_answer", "evaluate_response" },
            "validate_citation" => new[] { "display_answer", "evaluate_response" },
            "evaluate_response" => new[] { "validate_action", "evaluate_sop", "evaluation_results" },
            "validate_action" or "evaluate_sop" => new[] { "verify_observed_state" },
            "verify_observed_state" => new[] { "procedure_complete" },
            _ => Array.Empty<string>()
        };

        public static HashSet<string> GetVisibleFieldsForNode(string nodeType, bool advancedMode)
        {
            var fields = new HashSet<string>(StringComparer.Ordinal) { "Title" };
            if (advancedMode) fields.Add("SessionId");

            switch (nodeType)
            {
                case "user_question":
                case "scene_event":
                    fields.Add("Question");
                    break;
                case "ask_ai":
                    fields.Add("ProviderMode");
                    fields.Add("Model");
                    fields.Add("SystemPrompt");
                    fields.Add("Question");
                    fields.Add("TestModel");
                    if (advancedMode)
                    {
                        fields.Add("EndpointUrl");
                        fields.Add("BearerEnvVarName");
                        fields.Add("Temperature");
                        fields.Add("MaxTokens");
                        fields.Add("TimeoutSeconds");
                        fields.Add("StructuredJsonOutput");
                    }
                    break;
                case "grounded_guidance":
                    fields.Add("KnowledgeBaseId");
                    fields.Add("ProviderMode");
                    fields.Add("Model");
                    fields.Add("TestRetrieval");
                    fields.Add("TestModel");
                    if (advancedMode)
                    {
                        fields.Add("EndpointUrl");
                        fields.Add("BearerEnvVarName");
                        fields.Add("TopK");
                        fields.Add("Temperature");
                        fields.Add("MaxTokens");
                        fields.Add("SystemPrompt");
                    }
                    break;
                case "validate_citation":
                    fields.Add("KnowledgeBaseId");
                    break;
                case "capture_context":
                    fields.Add("BindSceneObject");
                    fields.Add("TargetObjectId");
                    fields.Add("PreviewContext");
                    if (advancedMode) fields.Add("Domain");
                    break;
                case "update_context":
                    fields.Add("TargetObjectId");
                    fields.Add("EnableMemory");
                    if (advancedMode) fields.Add("MaxRetainedEvents");
                    break;
                case "evaluate_response":
                case "validate_action":
                    fields.Add("EvaluationProfileId");
                    fields.Add("ProposedActionId");
                    fields.Add("TargetObjectId");
                    fields.Add("TestEvaluation");
                    break;
                case "evaluate_sop":
                    fields.Add("EvaluationProfileId");
                    break;
                case "verify_observed_state":
                    fields.Add("BindSceneObject");
                    fields.Add("TargetObjectId");
                    fields.Add("ObservedStateKey");
                    fields.Add("ObservedStateExpectedValue");
                    break;
                case "speak_response":
                    fields.Add("VoiceLanguage");
                    fields.Add("BindAudioSource");
                    break;
            }
            return fields;
        }

        public static Vector2 FindNonOverlappingPosition(
            WorkflowGraph graph,
            Vector2 desired,
            float nodeWidth = DefaultNodeWidth,
            float nodeHeight = DefaultNodeHeight,
            float padding = DefaultCollisionPadding)
        {
            if (graph == null || graph.Nodes == null || graph.Nodes.Count == 0)
            {
                return desired;
            }

            float stepX = nodeWidth + padding;
            float stepY = nodeHeight + padding;

            for (int ring = 0; ring < 20; ring++)
            {
                for (int dy = 0; dy <= ring; dy++)
                {
                    for (int dx = 0; dx <= ring; dx++)
                    {
                        if (ring > 0 && dx < ring && dy < ring) continue;
                        var candidate = new Vector2(desired.x + dx * stepX, desired.y + dy * stepY);
                        if (!OverlapsAny(graph, candidate, nodeWidth, nodeHeight, padding))
                        {
                            return candidate;
                        }
                    }
                }
            }

            return new Vector2(desired.x + stepX, desired.y + stepY);
        }

        public static bool OverlapsAny(WorkflowGraph graph, Vector2 pos, float nodeWidth = DefaultNodeWidth, float nodeHeight = DefaultNodeHeight, float padding = 20f)
        {
            var rectA = new Rect(pos.x - padding * 0.5f, pos.y - padding * 0.5f, nodeWidth + padding, nodeHeight + padding);
            foreach (WorkflowNode n in graph.Nodes)
            {
                if (n == null) continue;
                var rectB = new Rect(n.PositionX, n.PositionY, nodeWidth, nodeHeight);
                if (rectA.Overlaps(rectB)) return true;
            }
            return false;
        }

        public static NodeStatusInfo GetNodeStatus(WorkflowNode node, WorkflowGraph graph)
        {
            if (node == null) return new NodeStatusInfo(false, false, "Invalid");
            bool connected = graph != null && graph.Edges.Any(e => e.FromNodeId == node.NodeId || e.ToNodeId == node.NodeId);
            bool configured = true;
            if (node.NodeType == "grounded_guidance" && string.IsNullOrWhiteSpace(node.KnowledgeBaseId)) configured = false;
            if (node.NodeType == "verify_observed_state" && (string.IsNullOrWhiteSpace(node.TargetObjectId) || string.IsNullOrWhiteSpace(node.ObservedStateKey))) configured = false;
            if ((node.NodeType == "ask_ai" || node.NodeType == "grounded_guidance") &&
                (node.ProviderMode == "ollama" || node.ProviderMode == "openai_compatible") &&
                string.IsNullOrWhiteSpace(node.Model)) configured = false;

            string badge = $"{(configured ? "Configured" : "Needs Config")} | {(connected ? "Connected" : "Unlinked")}";
            return new NodeStatusInfo(configured, connected, badge);
        }

        public static WorkflowGraph CreatePreset(WelcomePresetKind kind)
        {
            switch (kind)
            {
                case WelcomePresetKind.AiChatAssistant:
                    return VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.BasicAiAssistant);
                case WelcomePresetKind.KnowledgeAssistant:
                    return VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.KnowledgeGroundedAssistant);
                case WelcomePresetKind.ContextAwareAi:
                    return VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.ContextAwareAssistant);
                case WelcomePresetKind.AiGuidedTraining:
                    return VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.AiGuidedProcedureWithEvaluation);
                case WelcomePresetKind.VoiceAssistant:
                    return VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.VoiceOutputAssistant);
                default:
                    var custom = new WorkflowGraph { WorkflowName = "Custom XR AI Workflow", ProcessName = "XRAI_Custom_Workflow" };
                    custom.Nodes.Add(new WorkflowNode { NodeType = "user_question", Title = "User Question", PositionX = 60, PositionY = 180 });
                    return custom;
            }
        }
    }
}
