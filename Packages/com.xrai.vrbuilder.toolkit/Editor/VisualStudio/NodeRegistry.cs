using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    /// <summary>
    /// Registry of all functional XR AI Toolkit visual nodes with typed ports and runtime mappings.
    /// </summary>
    public static class NodeRegistry
    {
        private static readonly List<NodeDefinition> Definitions = new List<NodeDefinition>
        {
            // Input
            new NodeDefinition("user_question", "User Question", NodeCategory.Input,
                "Entry node providing the user's question and session ID.",
                new[] { new PortDefinition("out", "Query", PortDirection.Output, PortDataType.Flow) }),
            new NodeDefinition("scene_event", "Scene Event", NodeCategory.Input,
                "Entry node triggered by an XR scene event or interaction.",
                new[] { new PortDefinition("out", "Trigger", PortDirection.Output, PortDataType.Flow) }),

            // LLM
            new NodeDefinition("ask_ai", "LLM / Ask AI Assistant", NodeCategory.LLM,
                "Invokes configured LLM/AI provider (Mock, REST, Ollama, or OpenAI-Compatible).",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("success", "Success", PortDirection.Output, PortDataType.Flow),
                    new PortDefinition("clarification", "Clarification", PortDirection.Output, PortDataType.Flow),
                    new PortDefinition("failure", "Failure", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("grounded_guidance", "RAG / Grounded Guidance", NodeCategory.RAG,
                "Retrieves evidence and queries AI via RequestGroundedGuidanceBehavior.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("success", "Success", PortDirection.Output, PortDataType.Flow),
                    new PortDefinition("clarification", "Clarification", PortDirection.Output, PortDataType.Flow),
                    new PortDefinition("failure", "Failure", PortDirection.Output, PortDataType.Flow)
                }),

            // Context & Memory
            new NodeDefinition("capture_context", "Capture XR Context", NodeCategory.Context,
                "Captures SemanticSceneObject state and interactions via CaptureXrContextBehavior.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Context", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("update_context", "Update Session Context", NodeCategory.Memory,
                "Updates session context/memory (e.g., clarification follow-up) via UpdateSessionContextBehavior.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Updated", PortDirection.Output, PortDataType.Flow)
                }),

            // Evaluation & SOP
            new NodeDefinition("evaluate_response", "Evaluate AI Response", NodeCategory.Evaluation,
                "Runs EvaluationRunner + ActionGuardrailValidator via EvaluateAiResponseBehavior.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Evaluated", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("validate_citation", "Validate Citation", NodeCategory.RAG,
                "Requires valid resolved citations via CitationValidCondition.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Valid", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("validate_action", "Validate Approved Action", NodeCategory.Evaluation,
                "Requires action approval via ApprovedActionCondition.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Approved", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("evaluate_sop", "Evaluate SOP Preconditions", NodeCategory.SOP,
                "Checks deterministic SOP preconditions via EvaluateSopPreconditionsBehavior.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Satisfied", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("verify_observed_state", "Verify Observed State", NodeCategory.SOP,
                "Requires actual SemanticSceneObject state via ObservedStateValidationCondition.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Verified", PortDirection.Output, PortDataType.Flow)
                }),

            // Logic
            new NodeDefinition("branch_success", "Success", NodeCategory.Logic,
                "Explicit success route (AiResponseSucceededCondition).",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Next", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("branch_clarification", "Clarification", NodeCategory.Logic,
                "Explicit clarification route (AiClarificationRequiredCondition).",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Follow-Up", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("branch_failure", "Failure", NodeCategory.Logic,
                "Explicit failure route (AiResponseFailedCondition).",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Handle", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("procedure_complete", "Procedure Completion", NodeCategory.Logic,
                "Terminal completion node for verified procedures.",
                new[] { new PortDefinition("in", "Complete", PortDirection.Input, PortDataType.Flow) }),

            // Output
            new NodeDefinition("display_answer", "Display Answer", NodeCategory.Output,
                "Displays validated AI answer and citations in the runtime HUD/diagnostics.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Next", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("speak_response", "Speak AI Response", NodeCategory.Voice,
                "Speaks AI response via SpeakAiResponseBehavior.",
                new[]
                {
                    new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow),
                    new PortDefinition("out", "Next", PortDirection.Output, PortDataType.Flow)
                }),
            new NodeDefinition("evaluation_results", "Evaluation Results", NodeCategory.Output,
                "Records and exposes EvaluationRunner results.",
                new[] { new PortDefinition("in", "In", PortDirection.Input, PortDataType.Flow) })
        };

        public static IReadOnlyList<NodeDefinition> All => Definitions;

        public static NodeDefinition GetByType(string typeId)
            => Definitions.FirstOrDefault(d => string.Equals(d.TypeId, typeId, StringComparison.Ordinal));

        public static IReadOnlyList<NodeDefinition> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Definitions;
            string q = query.Trim();
            return Definitions.Where(d =>
                d.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Category.ToString().IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }
    }
}
