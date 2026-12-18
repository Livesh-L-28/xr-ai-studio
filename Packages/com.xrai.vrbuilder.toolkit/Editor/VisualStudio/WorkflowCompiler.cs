using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor.ProcessAssets;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;
using XRAI.Toolkit.VRBuilder.Editor.Workflows;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    public sealed class WorkflowCompilationResult
    {
        public bool Success { get; set; }
        public IProcess Process { get; set; }
        public string SavedProcessName { get; set; } = string.Empty;
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Deterministically compiles a validated WorkflowGraph into a genuine VR Builder IProcess,
    /// clearing StepPostProcessing default transitions to prevent duplicate "Go to next Chapter" links.
    /// </summary>
    public static class WorkflowCompiler
    {
        public static WorkflowCompilationResult Compile(WorkflowGraph graph, bool saveToAssets = false, bool allowOverwrite = false)
        {
            var result = new WorkflowCompilationResult();
            WorkflowValidationReport val = WorkflowValidator.Validate(graph);
            result.Warnings.AddRange(val.Warnings);
            if (!val.IsValid)
            {
                result.Errors.AddRange(val.Errors);
                return result;
            }

            if (saveToAssets && !allowOverwrite && ProcessAssetUtils.DoesProcessAssetExist(graph.ProcessName))
            {
                result.Errors.Add($"Process '{graph.ProcessName}' already exists. Explicit confirmation is required to overwrite.");
                return result;
            }

            IProcess proc = EntityFactory.CreateProcess(graph.ProcessName.Trim());
            IChapter chapter = proc.Data.FirstChapter;

            string sessionId = graph.Nodes.Select(n => n.SessionId).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "sess-visual-1";
            WorkflowNode entryNode = graph.Nodes.First(n => n.NodeType == "user_question" || n.NodeType == "scene_event");
            string question = !string.IsNullOrWhiteSpace(entryNode.Question)
                ? entryNode.Question
                : (graph.Nodes.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n.Question))?.Question ?? "How do I proceed?");

            var stepsByNodeId = new Dictionary<string, IStep>(StringComparer.Ordinal);
            foreach (WorkflowNode n in graph.Nodes)
            {
                IStep step = EntityFactory.CreateStep(string.IsNullOrWhiteSpace(n.Title) ? n.NodeType : n.Title);
                // Clear StepPostProcessing's default transition to prevent duplicate "Go to next Chapter" links.
                step.Data.Transitions.Data.Transitions.Clear();
                AttachNodeBehavior(step, n, sessionId, question);
                stepsByNodeId[n.NodeId] = step;
                chapter.Data.Steps.Add(step);
            }

            chapter.Data.FirstStep = stepsByNodeId[entryNode.NodeId];

            foreach (WorkflowNode n in graph.Nodes)
            {
                IStep fromStep = stepsByNodeId[n.NodeId];
                List<WorkflowEdge> outEdges = graph.Edges.Where(e => e.FromNodeId == n.NodeId).ToList();

                if (outEdges.Count == 0)
                {
                    // Terminal step: single clean exit transition
                    ITransition exitT = EntityFactory.CreateTransition();
                    AttachStepExitConditions(exitT, n, sessionId);
                    exitT.Data.TargetStep = null;
                    fromStep.Data.Transitions.Data.Transitions.Add(exitT);
                    continue;
                }

                foreach (WorkflowEdge e in outEdges)
                {
                    if (!stepsByNodeId.TryGetValue(e.ToNodeId, out IStep targetStep)) continue;
                    ITransition t = EntityFactory.CreateTransition();
                    AttachEdgeConditions(t, n, e, sessionId);
                    t.Data.TargetStep = targetStep;
                    fromStep.Data.Transitions.Data.Transitions.Add(t);
                }
            }

            ProcessGraphAutoLayout.ArrangeProcess(proc);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);

            // Bind active AI provider for immediate Editor PlayMode / Preview execution
            WorkflowNode aiNode = graph.Nodes.FirstOrDefault(n => n.NodeType == "ask_ai" || n.NodeType == "grounded_guidance");
            if (aiNode != null)
            {
                ApplyNodeProviderToRegistry(aiNode);
            }

            if (saveToAssets)
            {
                ProcessAssetManager.Save(proc);
                if (RuntimeConfigurator.Exists)
                {
                    RuntimeConfigurator.Instance.SetSelectedProcess(ProcessAssetUtils.GetProcessAssetPath(proc.Data.Name));
                    EditorUtility.SetDirty(RuntimeConfigurator.Instance);
                }
                AssetDatabase.Refresh();
                result.SavedProcessName = proc.Data.Name;
            }

            result.Success = true;
            result.Process = proc;
            return result;
        }

        private static void AttachNodeBehavior(IStep step, WorkflowNode n, string sessionId, string entryQuestion)
        {
            string sid = string.IsNullOrWhiteSpace(n.SessionId) ? sessionId : n.SessionId;
            string q = string.IsNullOrWhiteSpace(n.Question) ? entryQuestion : n.Question;

            switch (n.NodeType)
            {
                case "capture_context":
                    step.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior(sid, n.Domain, step.Data.Name));
                    break;
                case "update_context":
                    step.Data.Behaviors.Data.Behaviors.Add(new UpdateSessionContextBehavior(sid, n.TargetObjectId, "clarify_context"));
                    break;
                case "ask_ai":
                    step.Data.Behaviors.Data.Behaviors.Add(new AskAiAssistantBehavior(q, sid, n.KnowledgeBaseId));
                    break;
                case "grounded_guidance":
                    step.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior(q, sid, n.KnowledgeBaseId));
                    break;
                case "evaluate_response":
                    step.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior(sid, n.ProposedActionId, n.TargetObjectId));
                    break;
                case "evaluate_sop":
                    step.Data.Behaviors.Data.Behaviors.Add(new EvaluateSopPreconditionsBehavior(sid, n.EvaluationProfileId));
                    break;
                case "speak_response":
                    step.Data.Behaviors.Data.Behaviors.Add(new SpeakAiResponseBehavior(sid, "default", 15f, n.AudioBindingName));
                    break;
            }
        }

        private static void AttachEdgeConditions(ITransition t, WorkflowNode fromNode, WorkflowEdge edge, string sessionId)
        {
            string sid = string.IsNullOrWhiteSpace(fromNode.SessionId) ? sessionId : fromNode.SessionId;

            if (fromNode.NodeType == "ask_ai" || fromNode.NodeType == "grounded_guidance")
            {
                if (edge.FromPortId == "success") t.Data.Conditions.Add(new AiResponseSucceededCondition(sid));
                else if (edge.FromPortId == "clarification") t.Data.Conditions.Add(new AiClarificationRequiredCondition(sid));
                else if (edge.FromPortId == "failure") t.Data.Conditions.Add(new AiResponseFailedCondition(sid));
            }

            AttachStepExitConditions(t, fromNode, sid);
        }

        private static void AttachStepExitConditions(ITransition t, WorkflowNode n, string sid)
        {
            switch (n.NodeType)
            {
                case "validate_citation":
                    t.Data.Conditions.Add(new CitationValidCondition(sid));
                    break;
                case "validate_action":
                    t.Data.Conditions.Add(new ApprovedActionCondition(sid));
                    break;
                case "evaluate_sop":
                    t.Data.Conditions.Add(new SopPreconditionsSatisfiedCondition(sid));
                    break;
                case "verify_observed_state":
                    t.Data.Conditions.Add(new ObservedStateValidationCondition(n.TargetObjectId, n.ObservedStateKey, n.ObservedStateExpectedValue));
                    break;
                case "branch_success":
                    t.Data.Conditions.Add(new AiResponseSucceededCondition(sid));
                    break;
                case "branch_clarification":
                    t.Data.Conditions.Add(new AiClarificationRequiredCondition(sid));
                    break;
                case "branch_failure":
                    t.Data.Conditions.Add(new AiResponseFailedCondition(sid));
                    break;
                case "evaluation_results":
                    t.Data.Conditions.Add(new EvaluationPassedCondition(sid));
                    break;
            }
        }

        public static void ApplyNodeProviderToRegistry(WorkflowNode aiNode)
        {
            if (aiNode == null) return;
            var opts = new XRAI.Toolkit.Runtime.Providers.LlmGenerationOptions
            {
                EndpointUrl = aiNode.EndpointUrl,
                Model = aiNode.Model,
                Temperature = aiNode.Temperature,
                MaxTokens = aiNode.MaxTokens,
                SystemPrompt = aiNode.SystemPrompt,
                TimeoutSeconds = aiNode.TimeoutSeconds,
                StructuredJsonOutput = aiNode.StructuredJsonOutput,
                BearerEnvVarName = aiNode.BearerEnvVarName
            };
            var cred = !string.IsNullOrWhiteSpace(aiNode.BearerEnvVarName)
                ? new XRAI.Toolkit.VRBuilder.Editor.Services.EnvironmentCredentialProvider(aiNode.BearerEnvVarName)
                : null;

            switch ((aiNode.ProviderMode ?? "mock").ToLowerInvariant())
            {
                case "ollama":
                    opts.ProviderKind = XRAI.Toolkit.Runtime.Providers.LlmProviderKind.Ollama;
                    global::XRAI.Toolkit.VRBuilder.AiToolkitRuntimeRegistry.Provider = new XRAI.Toolkit.Runtime.Providers.OllamaLlmProvider(opts);
                    break;
                case "openai_compatible":
                    opts.ProviderKind = XRAI.Toolkit.Runtime.Providers.LlmProviderKind.OpenAiCompatible;
                    global::XRAI.Toolkit.VRBuilder.AiToolkitRuntimeRegistry.Provider = new XRAI.Toolkit.Runtime.Providers.OpenAiCompatibleLlmProvider(opts, cred);
                    break;
                case "rest":
                    global::XRAI.Toolkit.VRBuilder.AiToolkitRuntimeRegistry.Provider = new XRAI.Toolkit.Runtime.Providers.RestAiAssistantProvider(new XRAI.Toolkit.Runtime.Contracts.AiRuntimeConfiguration
                    {
                        EndpointUrl = aiNode.EndpointUrl,
                        TimeoutSeconds = aiNode.TimeoutSeconds,
                        KnowledgeBaseId = aiNode.KnowledgeBaseId
                    }, cred);
                    break;
                default:
                    global::XRAI.Toolkit.VRBuilder.AiToolkitRuntimeRegistry.Provider = new XRAI.Toolkit.Runtime.Providers.MockAiAssistantProvider();
                    break;
            }
        }
    }
}
