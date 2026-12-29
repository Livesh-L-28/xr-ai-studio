using System;
using System.Collections.Generic;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Runtime.Templates
{
    [Serializable]
    public sealed class ApplicationTemplateDefinition
    {
        public string TemplateId = string.Empty;
        public string DisplayName = string.Empty;
        public string Category = "General";
        public string Description = string.Empty;
        public List<string> RequiredCapabilities = new List<string>();
        public List<string> OptionalDependencies = new List<string>();
        public bool IsAvailable = true;
        public string UnavailableReason = string.Empty;
        public Func<WorkflowGraph> BuildWorkflow;
    }

    /// <summary>
    /// Unified, extensible registry of the 13 XR AI Studio 2.0 application templates.
    /// Templates requiring unimplemented runtime nodes are explicitly marked IsAvailable = false.
    /// All available templates emit WorkflowGraphs validated strictly against WorkflowComponentRegistry.
    /// </summary>
    public static class ApplicationTemplateRegistry
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, ApplicationTemplateDefinition> Templates =
            new Dictionary<string, ApplicationTemplateDefinition>(StringComparer.OrdinalIgnoreCase);

        static ApplicationTemplateRegistry()
        {
            RegisterDefaults();
        }

        public static void Register(ApplicationTemplateDefinition definition)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.TemplateId) || definition.BuildWorkflow == null)
                throw new ArgumentException("TemplateId and BuildWorkflow are required.");
            lock (SyncLock) { Templates[definition.TemplateId.Trim()] = definition; }
        }

        public static bool TryGet(string templateId, out ApplicationTemplateDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(templateId)) return false;
            lock (SyncLock) { return Templates.TryGetValue(templateId.Trim(), out definition); }
        }

        public static IReadOnlyList<ApplicationTemplateDefinition> GetAll()
        {
            lock (SyncLock) { return new List<ApplicationTemplateDefinition>(Templates.Values); }
        }

        public static WorkflowGraph Build(string templateId)
        {
            if (!TryGet(templateId, out var def))
                throw new KeyNotFoundException($"Template '{templateId}' is not registered.");
            if (!def.IsAvailable)
                throw new InvalidOperationException($"Template '{templateId}' is unavailable: {def.UnavailableReason}");
            return def.BuildWorkflow();
        }

        private static WorkflowGraph CreateBaseChatGraph(string name, string role, string systemPrompt)
        {
            var g = new WorkflowGraph { WorkflowName = name };
            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text Input", PositionX = 60, PositionY = 120, SampleInputText = "How can you help?" };
            var sys = new WorkflowNode { NodeType = "system_prompt", Title = "System Prompt", PositionX = 60, PositionY = -40, SystemRole = role, SystemPrompt = systemPrompt };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", PositionX = 400, PositionY = 120, ProviderMode = "mock", Model = "mock" };
            var chat = new WorkflowNode { NodeType = "chat_output", Title = "Chat Output", PositionX = 760, PositionY = 120 };
            g.Nodes.AddRange(new[] { txt, sys, llm, chat });
            g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = sys.NodeId, FromPortId = "prompt_out", ToNodeId = llm.NodeId, ToPortId = "prompt_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = chat.NodeId, ToPortId = "text_in" });
            return g;
        }

        private static void RegisterDefaults()
        {
            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "ai_chatbot",
                DisplayName = "AI Chatbot",
                Category = "Conversational",
                Description = "Conversational assistant with system prompt and session memory.",
                RequiredCapabilities = { "llm" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("AI Chatbot", "Helpful Assistant", "Be concise and accurate.");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var mem = new WorkflowNode { NodeType = "memory", Title = "Memory", PositionX = 400, PositionY = 300, SessionId = string.Empty };
                    g.Nodes.Add(mem);
                    g.Edges.Add(new WorkflowEdge { FromNodeId = mem.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = mem.NodeId, ToPortId = "response_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "voice_assistant",
                DisplayName = "Voice Assistant",
                Category = "Voice",
                Description = "Push-to-talk or text voice assistant with STT, input router, LLM, TTS, and audio output.",
                RequiredCapabilities = { "llm", "stt", "tts" },
                OptionalDependencies = { "voice_service" },
                BuildWorkflow = () =>
                {
                    var g = new WorkflowGraph { WorkflowName = "Voice Assistant" };
                    var txt = new WorkflowNode { NodeType = "text_input", Title = "Text Input", PositionX = 60, PositionY = 80 };
                    var stt = new WorkflowNode { NodeType = "speech_to_text", Title = "Speech to Text", PositionX = 60, PositionY = 260 };
                    var router = new WorkflowNode { NodeType = "input_router", Title = "Input Router", PositionX = 240, PositionY = 170 };
                    var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", PositionX = 440, PositionY = 170, ProviderMode = "mock", Model = "mock" };
                    var chat = new WorkflowNode { NodeType = "chat_output", Title = "Chat Output", PositionX = 760, PositionY = 80 };
                    var tts = new WorkflowNode { NodeType = "text_to_speech", Title = "Text to Speech", PositionX = 760, PositionY = 260 };
                    var ao = new WorkflowNode { NodeType = "audio_output", Title = "Audio Output", PositionX = 1040, PositionY = 260 };
                    g.Nodes.AddRange(new[] { txt, stt, router, llm, chat, tts, ao });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "text_query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = stt.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "voice_query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = router.NodeId, FromPortId = "active_query_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = chat.NodeId, ToPortId = "text_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tts.NodeId, ToPortId = "text_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = tts.NodeId, FromPortId = "audio_out", ToNodeId = ao.NodeId, ToPortId = "audio_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "document_assistant",
                DisplayName = "Document & Knowledge Assistant",
                Category = "RAG",
                Description = "Grounded Q&A assistant using RAG retrieval over indexed knowledge bases.",
                RequiredCapabilities = { "llm", "rag" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("Document Assistant", "Knowledge Assistant", "Answer strictly using retrieved evidence.");
                    var txt = g.Nodes.Find(n => n.NodeType == "text_input");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var rag = new WorkflowNode { NodeType = "rag", Title = "RAG Retrieval", PositionX = 160, PositionY = 280, KnowledgeBaseId = "kb-default", RetrievalMode = "lexical" };
                    g.Nodes.Add(rag);
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "intelligent_npc",
                DisplayName = "Intelligent NPC",
                Category = "Characters",
                Description = "In-character NPC with personality prompt and conversational memory.",
                RequiredCapabilities = { "llm" },
                BuildWorkflow = () =>
                {
                    var graph = CreateBaseChatGraph("Intelligent NPC", "Guide NPC", "Stay in character as a friendly, knowledgeable virtual guide.");
                    var llm = graph.Nodes.Find(node => node.NodeType == "llm");
                    var context = new WorkflowNode { NodeType = "scene_context", Title = "NPC Scene Context", PositionX = 120, PositionY = 420 };
                    var memory = new WorkflowNode { NodeType = "memory", Title = "NPC Conversation Memory", SessionId = string.Empty, PositionX = 400, PositionY = 300 };
                    graph.Nodes.AddRange(new[] { context, memory });
                    graph.Edges.Add(new WorkflowEdge { FromNodeId = context.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
                    graph.Edges.Add(new WorkflowEdge { FromNodeId = memory.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });
                    graph.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = memory.NodeId, ToPortId = "response_in" });
                    return graph;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "industrial_training",
                DisplayName = "Industrial Training Assistant",
                Category = "XR Training",
                Description = "Procedural training assistant combining RAG, scene context, structured validation, human confirmation, and approved actions.",
                RequiredCapabilities = { "llm", "rag", "scene_context" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("Industrial Training Assistant", "Safety Trainer", "Guide the trainee step by step using verified procedures.");
                    var txt = g.Nodes.Find(n => n.NodeType == "text_input");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var rag = new WorkflowNode { NodeType = "rag", Title = "Procedures RAG", PositionX = 120, PositionY = 280, KnowledgeBaseId = "kb-training" };
                    var ctx = new WorkflowNode { NodeType = "scene_context", Title = "Scene Context", PositionX = 120, PositionY = 420 };
                    var sv = new WorkflowNode { NodeType = "structured_validation", Title = "Structured Validation", PositionX = 740, PositionY = 280 };
                    var hc = new WorkflowNode { NodeType = "human_confirmation", Title = "Human Confirmation", PositionX = 960, PositionY = 280 };
                    var act = new WorkflowNode { NodeType = "approved_action", Title = "Approved Action", PositionX = 1180, PositionY = 280 };
                    g.Nodes.AddRange(new[] { rag, ctx, sv, hc, act });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = ctx.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = sv.NodeId, ToPortId = "response_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = sv.NodeId, FromPortId = "structured_out", ToNodeId = hc.NodeId, ToPortId = "structured_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = hc.NodeId, FromPortId = "approved_out", ToNodeId = act.NodeId, ToPortId = "structured_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "equipment_troubleshooting",
                DisplayName = "Equipment Troubleshooting Assistant",
                Category = "Diagnostics",
                Description = "Diagnostic assistant grounded in service manuals and live scene context.",
                RequiredCapabilities = { "llm", "rag", "scene_context" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("Equipment Troubleshooting", "Diagnostics Specialist", "Diagnose faults systematically using manual evidence and observed state.");
                    var txt = g.Nodes.Find(n => n.NodeType == "text_input");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var rag = new WorkflowNode { NodeType = "rag", Title = "Manual RAG", PositionX = 140, PositionY = 280, KnowledgeBaseId = "kb-manuals" };
                    var ctx = new WorkflowNode { NodeType = "scene_context", Title = "Equipment State", PositionX = 140, PositionY = 420 };
                    g.Nodes.AddRange(new[] { rag, ctx });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = ctx.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "ai_tutor",
                DisplayName = "AI Tutor",
                Category = "Education",
                Description = "Adaptive tutor with curriculum RAG and session memory.",
                RequiredCapabilities = { "llm", "rag" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("AI Tutor", "Adaptive Tutor", "Explain concepts step by step, ask checking questions, and adapt to learner progress.");
                    var txt = g.Nodes.Find(n => n.NodeType == "text_input");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var rag = new WorkflowNode { NodeType = "rag", Title = "Curriculum RAG", PositionX = 140, PositionY = 280, KnowledgeBaseId = "kb-curriculum" };
                    var mem = new WorkflowNode { NodeType = "memory", Title = "Learner Memory", PositionX = 400, PositionY = 300, SessionId = string.Empty };
                    g.Nodes.AddRange(new[] { rag, mem });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = mem.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = mem.NodeId, ToPortId = "response_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "ar_object_assistant",
                DisplayName = "AR Object Assistant",
                Category = "XR / AR",
                Description = "Spatial assistant grounded in selected or pointed AR scene object context.",
                RequiredCapabilities = { "llm", "scene_context" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("AR Object Assistant", "AR Guide", "Provide concise, spatial guidance about the currently selected object.");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var ctx = new WorkflowNode { NodeType = "scene_context", Title = "AR Object Context", PositionX = 140, PositionY = 280 };
                    g.Nodes.Add(ctx);
                    g.Edges.Add(new WorkflowEdge { FromNodeId = ctx.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "event_driven_automation",
                DisplayName = "Event-Driven AI Automation",
                Category = "Automation",
                Description = "Triggered workflow with structured validation, human confirmation, and approved action.",
                RequiredCapabilities = { "llm", "trigger" },
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("Event-Driven AI Automation", "Automation Assistant", "Evaluate incoming event context and propose a safe structured action.");
                    var trig = new WorkflowNode { NodeType = "trigger", Title = "Trigger", TriggerEventName = "xrai.automation.run", PositionX = 60, PositionY = 280 };
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var sv = new WorkflowNode { NodeType = "structured_validation", Title = "Structured Validation", PositionX = 740, PositionY = 280 };
                    var hc = new WorkflowNode { NodeType = "human_confirmation", Title = "Human Confirmation", PositionX = 960, PositionY = 280 };
                    var act = new WorkflowNode { NodeType = "approved_action", Title = "Approved Action", PositionX = 1180, PositionY = 280 };
                    g.Nodes.AddRange(new[] { trig, sv, hc, act });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = sv.NodeId, ToPortId = "response_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = sv.NodeId, FromPortId = "structured_out", ToNodeId = hc.NodeId, ToPortId = "structured_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = hc.NodeId, FromPortId = "approved_out", ToNodeId = act.NodeId, ToPortId = "structured_in" });
                    return g;
                }
            });

            // Reference Application: Scene-Aware Voice and Knowledge Assistant
            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "scene_voice_knowledge_assistant",
                DisplayName = "Scene-Aware Voice & Knowledge Assistant",
                Category = "Reference",
                Description = "Full reference workflow combining Microphone, STT, Input Router, RAG, Scene Context, Memory, System Prompt, LLM (Ollama qwen3:4b), Chat Output, and TTS/Audio Output.",
                RequiredCapabilities = { "llm", "rag", "scene_context", "memory", "stt", "tts" },
                OptionalDependencies = { "ollama", "voice_service" },
                BuildWorkflow = () =>
                {
                    var g = new WorkflowGraph { WorkflowName = "Scene-Aware Voice & Knowledge Assistant" };
                    var mic = new WorkflowNode { NodeType = "microphone", Title = "Microphone", PositionX = 40, PositionY = 260 };
                    var stt = new WorkflowNode { NodeType = "speech_to_text", Title = "Speech to Text", PositionX = 240, PositionY = 260, SttEndpointUrl = "http://127.0.0.1:8000/stt" };
                    var txt = new WorkflowNode { NodeType = "text_input", Title = "Text Input", PositionX = 240, PositionY = 80 };
                    var router = new WorkflowNode { NodeType = "input_router", Title = "Input Router", PositionX = 440, PositionY = 170 };
                    var rag = new WorkflowNode { NodeType = "rag", Title = "Knowledge Retrieval", PositionX = 640, PositionY = 300, KnowledgeBaseId = "kb-reference", RetrievalMode = "hybrid" };
                    var ctx = new WorkflowNode { NodeType = "scene_context", Title = "Scene Context", PositionX = 640, PositionY = 420 };
                    var sys = new WorkflowNode { NodeType = "system_prompt", Title = "System Prompt", PositionX = 640, PositionY = -40, SystemRole = "Scene-Aware Voice & Knowledge Assistant", SystemPrompt = "Answer concisely using retrieved evidence, scene context, and conversation memory." };
                    var mem = new WorkflowNode { NodeType = "memory", Title = "Conversation Memory", PositionX = 880, PositionY = 360, SessionId = "ref-scene-voice-kb" };
                    var llm = new WorkflowNode { NodeType = "llm", Title = "LLM (qwen3:4b)", PositionX = 880, PositionY = 140, ProviderMode = "ollama", Model = "qwen3:4b" };
                    var chat = new WorkflowNode { NodeType = "chat_output", Title = "Chat Output", PositionX = 1160, PositionY = 60 };
                    var tts = new WorkflowNode { NodeType = "text_to_speech", Title = "Text to Speech", PositionX = 1160, PositionY = 240, TtsEndpointUrl = "http://127.0.0.1:8000/tts" };
                    var ao = new WorkflowNode { NodeType = "audio_output", Title = "Audio Output", PositionX = 1400, PositionY = 240 };

                    g.Nodes.AddRange(new[] { mic, stt, txt, router, rag, ctx, sys, mem, llm, chat, tts, ao });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = mic.NodeId, FromPortId = "audio_out", ToNodeId = stt.NodeId, ToPortId = "audio_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "text_query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = stt.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "voice_query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = router.NodeId, FromPortId = "active_query_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = router.NodeId, FromPortId = "active_query_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = ctx.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = sys.NodeId, FromPortId = "prompt_out", ToNodeId = llm.NodeId, ToPortId = "prompt_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = mem.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = mem.NodeId, ToPortId = "response_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = chat.NodeId, ToPortId = "text_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tts.NodeId, ToPortId = "text_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = tts.NodeId, FromPortId = "audio_out", ToNodeId = ao.NodeId, ToPortId = "audio_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "vision_assistant",
                DisplayName = "Vision Assistant",
                Category = "Multimodal",
                Description = "Analyzes camera/image observations via HttpVisionProviderClient and SpatialGroundingLabelMap.",
                RequiredCapabilities = { "llm", "vision" },
                OptionalDependencies = { "vision_service" },
                IsAvailable = true,
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("Vision Assistant", "Visual Analyst", "Describe and reason over visual observations accurately.");
                    var txt = g.Nodes.Find(n => n.NodeType == "text_input");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var vis = new WorkflowNode { NodeType = "vision_input", Title = "Vision Input", PositionX = 160, PositionY = 280 };
                    g.Nodes.Add(vis);
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = vis.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = vis.NodeId, FromPortId = "context_out", ToNodeId = llm.NodeId, ToPortId = "context_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "multi_agent_assistant",
                DisplayName = "Multi-Agent Assistant",
                Category = "Agents",
                Description = "Bounded multi-agent orchestration via MultiAgentOrchestrator and SupervisorAgentService.",
                RequiredCapabilities = { "llm", "agent" },
                IsAvailable = true,
                BuildWorkflow = () =>
                {
                    var g = new WorkflowGraph { WorkflowName = "Multi-Agent Assistant" };
                    var txt = new WorkflowNode { NodeType = "text_input", Title = "Task Input", PositionX = 60, PositionY = 120 };
                    var rag = new WorkflowNode { NodeType = "rag", Title = "Knowledge RAG", PositionX = 60, PositionY = 280, KnowledgeBaseId = "kb-agent" };
                    var ma = new WorkflowNode { NodeType = "multi_agent", Title = "Multi-Agent Orchestrator", PositionX = 400, PositionY = 160 };
                    var chat = new WorkflowNode { NodeType = "chat_output", Title = "Chat Output", PositionX = 760, PositionY = 160 };
                    g.Nodes.AddRange(new[] { txt, rag, ma, chat });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = ma.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = rag.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = ma.NodeId, ToPortId = "evidence_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = ma.NodeId, FromPortId = "text_out", ToNodeId = chat.NodeId, ToPortId = "text_in" });
                    return g;
                }
            });

            Register(new ApplicationTemplateDefinition
            {
                TemplateId = "api_connected_assistant",
                DisplayName = "API-Connected Assistant",
                Category = "Integrations",
                Description = "Assistant connected to an allowlisted REST API, Webhook, or MCP tool via XraiToolRegistry.",
                RequiredCapabilities = { "llm", "api_connected" },
                IsAvailable = true,
                BuildWorkflow = () =>
                {
                    var g = CreateBaseChatGraph("API-Connected Assistant", "Integration Assistant", "Use authorized API/MCP responses to answer user queries.");
                    var llm = g.Nodes.Find(n => n.NodeType == "llm");
                    var api = new WorkflowNode { NodeType = "api_connected", Title = "API / MCP Tool", PositionX = 760, PositionY = 280 };
                    g.Nodes.Add(api);
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = api.NodeId, ToPortId = "query_in" });
                    return g;
                }
            });
        }
    }
}
