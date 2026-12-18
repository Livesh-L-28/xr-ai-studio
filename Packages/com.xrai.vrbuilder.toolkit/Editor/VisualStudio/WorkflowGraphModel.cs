using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    public enum PortDirection { Input, Output }

    public enum PortDataType
    {
        Flow,
        AiQuery,
        AiResponse,
        ContextSnapshot,
        KnowledgeEvidence,
        ValidationOutcome,
        ObservedState
    }

    public enum NodeCategory
    {
        Input,
        LLM,
        RAG,
        Context,
        Memory,
        Evaluation,
        SOP,
        Logic,
        Voice,
        Output
    }

    public sealed class PortDefinition
    {
        public string PortId { get; }
        public string DisplayName { get; }
        public PortDirection Direction { get; }
        public PortDataType DataType { get; }
        public bool AllowMultiple { get; }

        public PortDefinition(string portId, string displayName, PortDirection direction, PortDataType dataType, bool allowMultiple = true)
        {
            PortId = portId;
            DisplayName = displayName;
            Direction = direction;
            DataType = dataType;
            AllowMultiple = allowMultiple;
        }
    }

    public sealed class NodeDefinition
    {
        public string TypeId { get; }
        public string DisplayName { get; }
        public NodeCategory Category { get; }
        public string Description { get; }
        public bool IsAvailable { get; }
        public IReadOnlyList<PortDefinition> Ports { get; }

        public NodeDefinition(string typeId, string displayName, NodeCategory category, string description, IReadOnlyList<PortDefinition> ports, bool isAvailable = true)
        {
            TypeId = typeId;
            DisplayName = displayName;
            Category = category;
            Description = description;
            Ports = ports;
            IsAvailable = isAvailable;
        }
    }

    [Serializable]
    public sealed class WorkflowNode
    {
        public string NodeId = Guid.NewGuid().ToString("N").Substring(0, 12);
        public string NodeType = string.Empty;
        public string Title = string.Empty;
        public float PositionX;
        public float PositionY;

        // Reusable Profile References
        public string LlmProfileId = string.Empty;
        public string KnowledgeProfileId = string.Empty;
        public string ContextProfileId = string.Empty;
        public string MemoryProfileId = string.Empty;
        public string VoiceProfileId = string.Empty;

        // Provider & LLM settings
        public string ProviderMode = "mock"; // mock | rest | ollama | openai_compatible
        public string Model = "qwen3:4b";
        public float Temperature = 0.2f;
        public int MaxTokens = 512;
        public string SystemPrompt = "You are a concise, safety-focused XR procedural assistant.";
        public bool StructuredJsonOutput = false;
        public string EndpointUrl = "http://127.0.0.1:11434";
        public string BearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
        public float TimeoutSeconds = 30f;
        public string SessionId = "sess-visual-1";
        public string KnowledgeBaseId = "kb-default";
        public int TopK = 4;
        public bool RequireCitations = true;
        public bool EnableMemory = true;
        public int MaxRetainedEvents = 100;
        public string VoiceLanguage = "en";
        public string Question = "How do I safely complete this procedure?";
        public string Domain = "generic";

        // Validation & scene bindings
        public string ProposedActionId = "toggle_power";
        public string TargetObjectId = "equip_panel";
        public string AllowedActionsCsv = "toggle_power,close_panel";
        public string ObservedStateKey = "power";
        public string ObservedStateExpectedValue = "on";
        public string EvaluationProfileId = "visual-profile";
        public string UiBindingName = string.Empty;
        public string AudioBindingName = string.Empty;
    }

    [Serializable]
    public sealed class WorkflowEdge
    {
        public string EdgeId = Guid.NewGuid().ToString("N").Substring(0, 12);
        public string FromNodeId = string.Empty;
        public string FromPortId = "out";
        public string ToNodeId = string.Empty;
        public string ToPortId = "in";
    }

    [Serializable]
    public sealed class WorkflowGraph
    {
        public string SchemaVersion = "1.0";
        public string WorkflowId = Guid.NewGuid().ToString("N").Substring(0, 12);
        public string WorkflowName = "New XR AI Workflow";
        public string ProcessName = "XRAI_Visual_Process";
        public List<WorkflowNode> Nodes = new List<WorkflowNode>();
        public List<WorkflowEdge> Edges = new List<WorkflowEdge>();

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        public static WorkflowGraph FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Workflow JSON is empty.");
            WorkflowGraph g = JsonConvert.DeserializeObject<WorkflowGraph>(json);
            if (g == null) throw new InvalidOperationException("Failed to deserialize WorkflowGraph.");
            if (g.Nodes == null) g.Nodes = new List<WorkflowNode>();
            if (g.Edges == null) g.Edges = new List<WorkflowEdge>();
            return g;
        }

        public WorkflowGraph Clone() => FromJson(ToJson());
    }
}
