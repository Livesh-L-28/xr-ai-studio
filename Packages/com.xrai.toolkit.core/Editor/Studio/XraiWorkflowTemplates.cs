using UnityEditor;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum XraiWorkflowTemplateKind
    {
        BasicAiChatbot,
        KnowledgeAssistant,
        SceneAwareAssistant,
        VoiceAssistant,
        InteractiveAiAssistant,
        IntelligentNpc,
        XrTrainingAssistant,
        CustomWorkflow
    }

    public static class XraiWorkflowTemplates
    {
        public static WorkflowGraph BuildTemplate(XraiWorkflowTemplateKind kind)
        {
            var g = new WorkflowGraph { WorkflowName = kind.ToString() };
            if (kind == XraiWorkflowTemplateKind.CustomWorkflow) return g;

            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text Input", PositionX = 60, PositionY = 120, SampleInputText = "How do I get started?" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", PositionX = 420, PositionY = 120, ProviderMode = "ollama", Model = "qwen3:4b" };
            var chat = new WorkflowNode { NodeType = "chat_output", Title = "Chat Output", PositionX = 760, PositionY = 120 };
            g.Nodes.Add(txt);
            g.Nodes.Add(llm);
            g.Nodes.Add(chat);
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = chat.NodeId, ToPortId = "text_in" });

            if (kind == XraiWorkflowTemplateKind.VoiceAssistant)
            {
                var stt = new WorkflowNode { NodeType = "speech_to_text", Title = "Speech to Text", PositionX = 60, PositionY = 300, SttEndpointUrl = "http://127.0.0.1:8000/stt" };
                var router = new WorkflowNode { NodeType = "input_router", Title = "Input Router", PositionX = 240, PositionY = 180, InputRoutingMode = "automatic" };
                var tts = new WorkflowNode { NodeType = "text_to_speech", Title = "Text to Speech", PositionX = 760, PositionY = 280, TtsEndpointUrl = "http://127.0.0.1:8000/tts" };
                var ao = new WorkflowNode { NodeType = "audio_output", Title = "Audio Output", PositionX = 1060, PositionY = 280 };
                g.Nodes.AddRange(new[] { stt, router, tts, ao });
                g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "text_query_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = stt.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "voice_query_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = router.NodeId, FromPortId = "active_query_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tts.NodeId, ToPortId = "text_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = tts.NodeId, FromPortId = "audio_out", ToNodeId = ao.NodeId, ToPortId = "audio_in" });
                return g;
            }

            g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });

            if (kind == XraiWorkflowTemplateKind.KnowledgeAssistant || kind == XraiWorkflowTemplateKind.XrTrainingAssistant)
            {
                var rag = new WorkflowNode { NodeType = "rag", Title = "RAG", PositionX = 140, PositionY = 300, KnowledgeBaseId = "kb-default", RetrievalMode = "lexical" };
                g.Nodes.Add(rag);
                g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });
            }

            if (kind == XraiWorkflowTemplateKind.SceneAwareAssistant || kind == XraiWorkflowTemplateKind.InteractiveAiAssistant || kind == XraiWorkflowTemplateKind.XrTrainingAssistant)
            {
                var ctx = new WorkflowNode { NodeType = "scene_context", Title = "Scene Context", PositionX = 140, PositionY = 440 };
                g.Nodes.Add(ctx);
                g.Edges.Add(new WorkflowEdge { FromNodeId = ctx.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
            }

            if (kind == XraiWorkflowTemplateKind.IntelligentNpc || kind == XraiWorkflowTemplateKind.BasicAiChatbot)
            {
                var sys = new WorkflowNode
                {
                    NodeType = "system_prompt",
                    Title = "System Prompt",
                    PositionX = 140,
                    PositionY = -40,
                    SystemRole = kind == XraiWorkflowTemplateKind.IntelligentNpc ? "Virtual Guide NPC" : "XR AI Assistant",
                    SystemPrompt = kind == XraiWorkflowTemplateKind.IntelligentNpc ? "Stay in character as a helpful guide." : "Be concise and helpful."
                };
                var mem = new WorkflowNode { NodeType = "memory", Title = "Memory", PositionX = 420, PositionY = 340, SessionId = $"sess-{kind}" };
                g.Nodes.AddRange(new[] { sys, mem });
                g.Edges.Add(new WorkflowEdge { FromNodeId = sys.NodeId, FromPortId = "prompt_out", ToNodeId = llm.NodeId, ToPortId = "prompt_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = mem.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = mem.NodeId, ToPortId = "response_in" });
            }

            if (kind == XraiWorkflowTemplateKind.InteractiveAiAssistant || kind == XraiWorkflowTemplateKind.XrTrainingAssistant)
            {
                var sv = new WorkflowNode { NodeType = "structured_validation", Title = "Structured Validation", PositionX = 760, PositionY = 280 };
                var act = new WorkflowNode { NodeType = "approved_action", Title = "Approved Action", PositionX = 1060, PositionY = 280, ApprovedActionId = "toggle_power" };
                g.Nodes.AddRange(new[] { sv, act });
                g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = sv.NodeId, ToPortId = "response_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = sv.NodeId, FromPortId = "structured_out", ToNodeId = act.NodeId, ToPortId = "structured_in" });
            }

            return g;
        }

        [MenuItem("Tools/XR AI Toolkit/Templates/Basic AI Chatbot")]
        public static void OpenBasicChatbot() => OpenTemplate(XraiWorkflowTemplateKind.BasicAiChatbot);
        [MenuItem("Tools/XR AI Toolkit/Templates/Knowledge Assistant")]
        public static void OpenKnowledgeAssistant() => OpenTemplate(XraiWorkflowTemplateKind.KnowledgeAssistant);
        [MenuItem("Tools/XR AI Toolkit/Templates/Scene-Aware Assistant")]
        public static void OpenSceneAware() => OpenTemplate(XraiWorkflowTemplateKind.SceneAwareAssistant);
        [MenuItem("Tools/XR AI Toolkit/Templates/Voice Assistant")]
        public static void OpenVoiceAssistant() => OpenTemplate(XraiWorkflowTemplateKind.VoiceAssistant);
        [MenuItem("Tools/XR AI Toolkit/Templates/Interactive AI Assistant")]
        public static void OpenInteractiveAssistant() => OpenTemplate(XraiWorkflowTemplateKind.InteractiveAiAssistant);
        [MenuItem("Tools/XR AI Toolkit/Templates/Intelligent NPC")]
        public static void OpenIntelligentNpc() => OpenTemplate(XraiWorkflowTemplateKind.IntelligentNpc);
        [MenuItem("Tools/XR AI Toolkit/Templates/XR Training Assistant")]
        public static void OpenXrTraining() => OpenTemplate(XraiWorkflowTemplateKind.XrTrainingAssistant);
        [MenuItem("Tools/XR AI Toolkit/Templates/Custom Workflow")]
        public static void OpenCustomWorkflow() => OpenTemplate(XraiWorkflowTemplateKind.CustomWorkflow);

        private static void OpenTemplate(XraiWorkflowTemplateKind kind)
        {
            XraiMainWorkspaceWindow win = XraiMainWorkspaceWindow.ShowWindow();
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"xrai_tpl_{kind}.json");
            System.IO.File.WriteAllText(tmp, BuildTemplate(kind).ToJson());
            win.LoadWorkflowFromPath(tmp);
            if (System.IO.File.Exists(tmp)) System.IO.File.Delete(tmp);
        }
    }
}
