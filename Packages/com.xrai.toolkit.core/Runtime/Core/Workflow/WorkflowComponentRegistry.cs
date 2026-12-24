using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Workflow
{
    /// <summary>
    /// Authoritative component library registry with typed ports and honest availability status.
    /// </summary>
    public static class WorkflowComponentRegistry
    {
        private static readonly List<ComponentNodeDefinition> Definitions = new List<ComponentNodeDefinition>
        {
            // INPUT
            new ComponentNodeDefinition(
                "text_input", "Text Input", ComponentCategory.Input, "T",
                "Provides user text query into the AI workflow.",
                new[] { new PortDefinition("text_out", "Text", PortDirection.Output, PortDataType.Text) }),

            new ComponentNodeDefinition(
                "microphone", "Microphone", ComponentCategory.Input, "M",
                "Captures live microphone audio via AiMicrophoneRecorder and encodes PCM16 WAV.",
                new[] { new PortDefinition("audio_out", "Audio", PortDirection.Output, PortDataType.Audio) }),

            new ComponentNodeDefinition(
                "speech_to_text", "Speech to Text", ComponentCategory.Input, "S",
                "Transcribes WAV audio via RestSpeechToTextProvider.",
                new[]
                {
                    new PortDefinition("audio_in", "Audio", PortDirection.Input, PortDataType.Audio, allowMultiple: false),
                    new PortDefinition("text_out", "Text", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "input_router", "Input Router", ComponentCategory.Input, "IR",
                "Routes active text or voice queries to RAG and LLM without executing inactive branches.",
                new[]
                {
                    new PortDefinition("text_query_in", "Text Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("voice_query_in", "Voice Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("active_query_out", "Active Query", PortDirection.Output, PortDataType.Text, allowMultiple: true)
                }),

            // INTELLIGENCE
            new ComponentNodeDefinition(
                "llm", "LLM", ComponentCategory.Intelligence, "AI",
                "Queries Ollama, OpenAI-Compatible, Generic REST, or Mock LLM provider.",
                new[]
                {
                    new PortDefinition("query_in", "Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("prompt_in", "Prompt", PortDirection.Input, PortDataType.SystemPrompt, allowMultiple: false),
                    new PortDefinition("evidence_in", "Evidence", PortDirection.Input, PortDataType.Evidence, allowMultiple: false),
                    new PortDefinition("context_in", "Context", PortDirection.Input, PortDataType.Context, allowMultiple: false),
                    new PortDefinition("memory_in", "Memory", PortDirection.Input, PortDataType.Memory, allowMultiple: false),
                    new PortDefinition("response_out", "Response", PortDirection.Output, PortDataType.Response),
                    new PortDefinition("text_out", "Text", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "system_prompt", "System Prompt", ComponentCategory.Intelligence, "P",
                "Supplies role, instructions, and untrusted-data framing to an LLM component.",
                new[] { new PortDefinition("prompt_out", "Prompt", PortDirection.Output, PortDataType.SystemPrompt) }),

            new ComponentNodeDefinition(
                "rag", "RAG", ComponentCategory.Intelligence, "R",
                "Retrieves document chunks via Lexical, Semantic Vector, Hybrid, or External RAG.",
                new[]
                {
                    new PortDefinition("query_in", "Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("evidence_out", "Evidence", PortDirection.Output, PortDataType.Evidence)
                }),

            new ComponentNodeDefinition(
                "scene_context", "Scene Context", ComponentCategory.Intelligence, "C",
                "Captures registered Unity scene objects and properties via ContextManager.",
                new[] { new PortDefinition("context_out", "Context", PortDirection.Output, PortDataType.Context) }),

            new ComponentNodeDefinition(
                "memory", "Memory", ComponentCategory.Intelligence, "H",
                "Reads and records conversation turns via SessionMemoryStore.",
                new[]
                {
                    new PortDefinition("response_in", "Response", PortDirection.Input, PortDataType.Response, allowMultiple: false),
                    new PortDefinition("memory_out", "History", PortDirection.Output, PortDataType.Memory)
                }),

            new ComponentNodeDefinition(
                "structured_validation", "Structured Validation", ComponentCategory.Intelligence, "SV",
                "Validates structured JSON AI output against registered targets and actions.",
                new[]
                {
                    new PortDefinition("response_in", "Response", PortDirection.Input, PortDataType.Response, allowMultiple: false),
                    new PortDefinition("structured_out", "Structured", PortDirection.Output, PortDataType.StructuredData)
                }),

            // OUTPUT
            new ComponentNodeDefinition(
                "chat_output", "Chat Output", ComponentCategory.Output, "CO",
                "Routes final answer text to chat UI or Playground.",
                new[] { new PortDefinition("text_in", "Text", PortDirection.Input, PortDataType.Text, allowMultiple: false) }),

            new ComponentNodeDefinition(
                "text_to_speech", "Text to Speech", ComponentCategory.Output, "V",
                "Synthesizes speech audio from AI text via RestTextToSpeechProvider.",
                new[]
                {
                    new PortDefinition("text_in", "Text", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("audio_out", "Audio", PortDirection.Output, PortDataType.Audio)
                }),

            new ComponentNodeDefinition(
                "audio_output", "Audio Output", ComponentCategory.Output, "AO",
                "Plays synthesized Audio data through a bound Unity AudioSource.",
                new[]
                {
                    new PortDefinition("audio_in", "Audio", PortDirection.Input, PortDataType.Audio, allowMultiple: false)
                }),

            new ComponentNodeDefinition(
                "highlight", "Highlight", ComponentCategory.Output, "HL",
                "Highlights a registered Unity GameObject or UI control via AiObjectHighlighter.",
                new[]
                {
                    new PortDefinition("response_in", "Response", PortDirection.Input, PortDataType.Response, allowMultiple: false),
                    new PortDefinition("structured_in", "Structured", PortDirection.Input, PortDataType.StructuredData, allowMultiple: false)
                }),

            new ComponentNodeDefinition(
                "approved_action", "Approved Action", ComponentCategory.Output, "ACT",
                "Executes a validated Unity action via AiActionRegistry.",
                new[] { new PortDefinition("structured_in", "Structured", PortDirection.Input, PortDataType.StructuredData, allowMultiple: false) }),

            new ComponentNodeDefinition(
                "vr_procedure", "VR Procedure", ComponentCategory.Output, "VR",
                "Connects AI output to optional VR Builder procedure steps.",
                new[] { new PortDefinition("response_in", "Response", PortDirection.Input, PortDataType.Response, allowMultiple: false) },
                unavailableReason: "Install com.xrai.vrbuilder.toolkit adapter to enable VR Builder procedures.",
                availabilityCheck: () => WorkflowRunner.VrProcedureHook != null),

            // CONTROL FLOW & DATA PROCESSING
            new ComponentNodeDefinition(
                "trigger", "Trigger", ComponentCategory.ControlFlow, "TR",
                "Explicit execution trigger entry point.",
                new[] { new PortDefinition("exec_out", "Execute", PortDirection.Output, PortDataType.Execution) }),

            new ComponentNodeDefinition(
                "branch", "Branch", ComponentCategory.ControlFlow, "BR",
                "Evaluates a deterministic condition on text and routes True or False execution.",
                new[]
                {
                    new PortDefinition("value_in", "Value", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("true_out", "True", PortDirection.Output, PortDataType.Execution),
                    new PortDefinition("false_out", "False", PortDirection.Output, PortDataType.Execution)
                }),

            new ComponentNodeDefinition(
                "text_template", "Text Template", ComponentCategory.ControlFlow, "TT",
                "Formats {query} into a reusable text template.",
                new[]
                {
                    new PortDefinition("query_in", "Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("text_out", "Text", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "json_parser", "JSON Parser", ComponentCategory.ControlFlow, "JP",
                "Extracts a named field from JSON text output.",
                new[]
                {
                    new PortDefinition("json_in", "JSON", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("value_out", "Value", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "fallback", "Fallback", ComponentCategory.ControlFlow, "FB",
                "Provides explicit fallback text when primary input is empty or failed (never silent Mock).",
                new[]
                {
                    new PortDefinition("primary_in", "Primary", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("text_out", "Text", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "merge", "Merge", ComponentCategory.ControlFlow, "MG",
                "Combines two Text inputs into a single merged Text output.",
                new[]
                {
                    new PortDefinition("a_in", "Input A", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("b_in", "Input B", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("merged_out", "Merged", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "switch", "Switch", ComponentCategory.ControlFlow, "SW",
                "Routes execution based on matching case operand on incoming Text.",
                new[]
                {
                    new PortDefinition("value_in", "Value", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("match_out", "Matched", PortDirection.Output, PortDataType.Execution),
                    new PortDefinition("default_out", "Default", PortDirection.Output, PortDataType.Execution)
                }),

            new ComponentNodeDefinition(
                "human_confirmation", "Human Confirmation", ComponentCategory.ControlFlow, "HC",
                "Gates downstream Structured Action execution on explicit confirmation.",
                new[]
                {
                    new PortDefinition("structured_in", "Structured", PortDirection.Input, PortDataType.StructuredData, allowMultiple: false),
                    new PortDefinition("approved_out", "Approved", PortDirection.Output, PortDataType.StructuredData)
                }),

            new ComponentNodeDefinition(
                "subworkflow", "Subworkflow", ComponentCategory.ControlFlow, "SUB",
                "Executes a reusable WorkflowAsset / WorkflowGraph with recursion protection.",
                new[]
                {
                    new PortDefinition("query_in", "Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("text_out", "Text", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "vision_input", "Vision Input", ComponentCategory.Input, "VIS",
                "Analyzes image/camera frames via HttpVisionProviderClient and SpatialGroundingLabelMap.",
                new[]
                {
                    new PortDefinition("query_in", "Query", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("context_out", "Observation", PortDirection.Output, PortDataType.Context)
                }),

            new ComponentNodeDefinition(
                "multi_agent", "Multi-Agent", ComponentCategory.Intelligence, "MA",
                "Executes bounded sequential or supervisor multi-agent workflows via WorkflowRuntimeServiceDispatcher.",
                new[]
                {
                    new PortDefinition("query_in", "Task", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("evidence_in", "Evidence", PortDirection.Input, PortDataType.Evidence, allowMultiple: false),
                    new PortDefinition("text_out", "Result", PortDirection.Output, PortDataType.Text)
                }),

            new ComponentNodeDefinition(
                "api_connected", "API / MCP Tool", ComponentCategory.Output, "API",
                "Invokes an allowlisted REST API, Webhook, or MCP tool via XraiToolRegistry.",
                new[]
                {
                    new PortDefinition("query_in", "Input", PortDirection.Input, PortDataType.Text, allowMultiple: false),
                    new PortDefinition("text_out", "Output", PortDirection.Output, PortDataType.Text)
                }),

            // UI PREFABS (Library items)
            new ComponentNodeDefinition("ui_voice_orb", "Voice Orb", ComponentCategory.UiPrefabs, "UI", "Animated runtime Voice Orb prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_chat_panel", "Chat Panel", ComponentCategory.UiPrefabs, "UI", "Ready-to-use scrollable Chat Panel prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_mic_button", "Microphone Button", ComponentCategory.UiPrefabs, "UI", "Push-to-talk Microphone Button prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_audio_waveform", "Audio Waveform", ComponentCategory.UiPrefabs, "UI", "Live audio level waveform prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_floating_assistant", "Floating Assistant", ComponentCategory.UiPrefabs, "UI", "World-space / floating assistant panel prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_chat_bubble", "Chat Bubble", ComponentCategory.UiPrefabs, "UI", "Styled message bubble prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_object_highlight", "Object Highlight", ComponentCategory.UiPrefabs, "UI", "UI reticle/highlight indicator prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_spatial_tooltip", "Spatial Tooltip", ComponentCategory.UiPrefabs, "UI", "3D/2D spatial tooltip prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_training_panel", "Training Panel", ComponentCategory.UiPrefabs, "UI", "Guided training HUD panel prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_audio_player", "Audio Player", ComponentCategory.UiPrefabs, "UI", "TTS audio playback bar prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_loading_indicator", "Loading Indicator", ComponentCategory.UiPrefabs, "UI", "AI thinking/loading indicator prefab.", null, isUiPrefab: true),
            new ComponentNodeDefinition("ui_status_indicator", "Status Indicator", ComponentCategory.UiPrefabs, "UI", "Connection and runtime status badge prefab.", null, isUiPrefab: true)
        };

        public static IReadOnlyList<ComponentNodeDefinition> All => Definitions;

        public static void RegisterCustomNode(ComponentNodeDefinition definition)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.TypeId))
                throw new ArgumentException("Valid ComponentNodeDefinition is required.");
            Definitions.RemoveAll(d => string.Equals(d.TypeId, definition.TypeId, StringComparison.Ordinal));
            Definitions.Add(definition);
        }

        public static ComponentNodeDefinition Find(string typeId)
        {
            if (string.IsNullOrWhiteSpace(typeId)) return null;
            return Definitions.FirstOrDefault(d => string.Equals(d.TypeId, typeId, StringComparison.Ordinal));
        }

        public static PortDefinition FindPort(string typeId, string portId)
        {
            ComponentNodeDefinition def = Find(typeId);
            if (def == null || string.IsNullOrWhiteSpace(portId)) return null;
            return def.Ports.FirstOrDefault(p => string.Equals(p.PortId, portId, StringComparison.Ordinal));
        }

        public static bool ArePortsCompatible(string fromTypeId, string fromPortId, string toTypeId, string toPortId)
        {
            PortDefinition fromPort = FindPort(fromTypeId, fromPortId);
            PortDefinition toPort = FindPort(toTypeId, toPortId);
            if (fromPort == null || toPort == null) return false;
            if (fromPort.Direction == toPort.Direction) return false;
            return fromPort.DataType == toPort.DataType;
        }
    }
}
