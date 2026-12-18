using System;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.Workflows
{
    public enum WorkflowTemplateKind
    {
        BasicAiAssistant,
        KnowledgeGroundedAssistant,
        AiGuidedProcedure,
        AiEvaluationWorkflow
    }

    [Serializable]
    public sealed class WorkflowTemplateConfig
    {
        public string ProcessName = "XR AI Guided Process";
        public string SessionId = "sess-xrai-1";
        public string Domain = "generic";
        public string KnowledgeBaseId = "kb-default";
        public string Question = "How do I safely complete this procedure?";
        public string ProposedActionId = "toggle_power";
        public string TargetObjectId = "equip_panel";
        public string ObservedStateKey = "power";
        public string ObservedStateExpectedValue = "on";
        public bool EnableClarification = true;
        public bool EnableVoiceOutput = false;
    }

    /// <summary>
    /// Generates reusable VR Builder processes from 4 standard XR AI Toolkit templates
    /// using existing behaviors, conditions, and automatic non-overlapping graph layout.
    /// </summary>
    public static class WorkflowTemplateFactory
    {
        public static bool ValidateConfig(WorkflowTemplateKind kind, WorkflowTemplateConfig cfg, out string error)
        {
            if (cfg == null)
            {
                error = "Template configuration is null.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(cfg.ProcessName))
            {
                error = "Process Name is required.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(cfg.Question))
            {
                error = "Initial Question is required.";
                return false;
            }
            if ((kind == WorkflowTemplateKind.KnowledgeGroundedAssistant || kind == WorkflowTemplateKind.AiGuidedProcedure)
                && string.IsNullOrWhiteSpace(cfg.KnowledgeBaseId))
            {
                error = $"{kind} requires a non-empty Knowledge Base ID.";
                return false;
            }
            if (kind == WorkflowTemplateKind.AiGuidedProcedure &&
                (string.IsNullOrWhiteSpace(cfg.TargetObjectId) || string.IsNullOrWhiteSpace(cfg.ObservedStateKey) || string.IsNullOrWhiteSpace(cfg.ObservedStateExpectedValue)))
            {
                error = "AiGuidedProcedure requires Target Object ID, Observed State Key, and Expected Value.";
                return false;
            }
            if (kind == WorkflowTemplateKind.AiEvaluationWorkflow && string.IsNullOrWhiteSpace(cfg.ProposedActionId))
            {
                error = "AiEvaluationWorkflow requires a Proposed Action ID.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public static IProcess CreateProcess(WorkflowTemplateKind kind, WorkflowTemplateConfig cfg)
        {
            if (!ValidateConfig(kind, cfg, out string err))
            {
                throw new ArgumentException(err);
            }

            string sessionId = string.IsNullOrWhiteSpace(cfg.SessionId) ? "sess-xrai-1" : cfg.SessionId.Trim();
            IProcess proc = EntityFactory.CreateProcess(cfg.ProcessName.Trim());
            IChapter chapter = proc.Data.FirstChapter;

            switch (kind)
            {
                case WorkflowTemplateKind.BasicAiAssistant:
                    BuildBasicAssistant(chapter, cfg, sessionId);
                    break;
                case WorkflowTemplateKind.KnowledgeGroundedAssistant:
                    BuildKnowledgeGrounded(chapter, cfg, sessionId);
                    break;
                case WorkflowTemplateKind.AiGuidedProcedure:
                    BuildAiGuidedProcedure(chapter, cfg, sessionId);
                    break;
                case WorkflowTemplateKind.AiEvaluationWorkflow:
                    BuildAiEvaluation(chapter, cfg, sessionId);
                    break;
            }

            ProcessGraphAutoLayout.ArrangeProcess(proc);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);
            return proc;
        }

        private static void BuildBasicAssistant(IChapter chapter, WorkflowTemplateConfig cfg, string sessionId)
        {
            IStep askStep = EntityFactory.CreateStep("Ask AI Assistant");
            IStep doneStep = EntityFactory.CreateStep("Guidance Ready");
            IStep clarStep = cfg.EnableClarification ? EntityFactory.CreateStep("Clarification Follow-Up") : null;
            IStep failStep = EntityFactory.CreateStep("Handle Failure");

            askStep.Data.Behaviors.Data.Behaviors.Add(new AskAiAssistantBehavior(cfg.Question, sessionId));
            if (cfg.EnableVoiceOutput)
            {
                doneStep.Data.Behaviors.Data.Behaviors.Add(new SpeakAiResponseBehavior(sessionId));
            }

            askStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(askStep, doneStep, new AiResponseSucceededCondition(sessionId));
            if (clarStep != null)
            {
                AddTransition(askStep, clarStep, new AiClarificationRequiredCondition(sessionId));
                clarStep.Data.Behaviors.Data.Behaviors.Add(new UpdateSessionContextBehavior(sessionId, cfg.TargetObjectId ?? "target", "clarify"));
                clarStep.Data.Transitions.Data.Transitions.Clear();
                AddTransition(clarStep, askStep);
            }
            AddTransition(askStep, failStep, new AiResponseFailedCondition(sessionId));

            doneStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(doneStep, null);
            failStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(failStep, null);

            chapter.Data.FirstStep = askStep;
            chapter.Data.Steps.Add(askStep);
            chapter.Data.Steps.Add(doneStep);
            if (clarStep != null) chapter.Data.Steps.Add(clarStep);
            chapter.Data.Steps.Add(failStep);
        }

        private static void BuildKnowledgeGrounded(IChapter chapter, WorkflowTemplateConfig cfg, string sessionId)
        {
            IStep askStep = EntityFactory.CreateStep("Capture & Grounded Query");
            IStep validStep = EntityFactory.CreateStep("Evidence & Citations Valid");
            IStep failStep = EntityFactory.CreateStep("Handle Grounding Failure");

            askStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior(sessionId, cfg.Domain, "ask"));
            askStep.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior(cfg.Question, sessionId, cfg.KnowledgeBaseId));
            if (cfg.EnableVoiceOutput)
            {
                validStep.Data.Behaviors.Data.Behaviors.Add(new SpeakAiResponseBehavior(sessionId));
            }

            askStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(askStep, validStep,
                new AiResponseSucceededCondition(sessionId),
                new EvidenceAvailableCondition(sessionId),
                new CitationValidCondition(sessionId));
            AddTransition(askStep, failStep, new AiResponseFailedCondition(sessionId));

            validStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(validStep, null);
            failStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(failStep, null);

            chapter.Data.FirstStep = askStep;
            chapter.Data.Steps.Add(askStep);
            chapter.Data.Steps.Add(validStep);
            chapter.Data.Steps.Add(failStep);
        }

        private static void BuildAiGuidedProcedure(IChapter chapter, WorkflowTemplateConfig cfg, string sessionId)
        {
            IStep askStep = EntityFactory.CreateStep("Capture Context & Guidance");
            IStep verifyStep = EntityFactory.CreateStep("Evaluate & Verify State");
            IStep completeStep = EntityFactory.CreateStep("Procedure Complete");
            IStep clarStep = cfg.EnableClarification ? EntityFactory.CreateStep("Clarify Target Context") : null;
            IStep failStep = EntityFactory.CreateStep("Handle Procedure Failure");

            askStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior(sessionId, cfg.Domain, "ask"));
            askStep.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior(cfg.Question, sessionId, cfg.KnowledgeBaseId));

            askStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(askStep, verifyStep, new AiResponseSucceededCondition(sessionId));
            if (clarStep != null)
            {
                AddTransition(askStep, clarStep, new AiClarificationRequiredCondition(sessionId));
                clarStep.Data.Behaviors.Data.Behaviors.Add(new UpdateSessionContextBehavior(sessionId, cfg.TargetObjectId, "clarify_target"));
                clarStep.Data.Transitions.Data.Transitions.Clear();
                AddTransition(clarStep, askStep);
            }
            AddTransition(askStep, failStep, new AiResponseFailedCondition(sessionId));

            verifyStep.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior(sessionId, cfg.ProposedActionId, cfg.TargetObjectId));
            if (cfg.EnableVoiceOutput)
            {
                verifyStep.Data.Behaviors.Data.Behaviors.Add(new SpeakAiResponseBehavior(sessionId));
            }
            verifyStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(verifyStep, completeStep,
                new ApprovedActionCondition(sessionId),
                new ObservedStateValidationCondition(cfg.TargetObjectId, cfg.ObservedStateKey, cfg.ObservedStateExpectedValue));

            completeStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(completeStep, null);
            failStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(failStep, null);

            chapter.Data.FirstStep = askStep;
            chapter.Data.Steps.Add(askStep);
            chapter.Data.Steps.Add(verifyStep);
            chapter.Data.Steps.Add(completeStep);
            if (clarStep != null) chapter.Data.Steps.Add(clarStep);
            chapter.Data.Steps.Add(failStep);
        }

        private static void BuildAiEvaluation(IChapter chapter, WorkflowTemplateConfig cfg, string sessionId)
        {
            IStep queryStep = EntityFactory.CreateStep("Execute AI Request");
            IStep evalStep = EntityFactory.CreateStep("Evaluate & Record Result");
            IStep passStep = EntityFactory.CreateStep("Evaluation Passed");
            IStep failStep = EntityFactory.CreateStep("Evaluation Failed");

            queryStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior(sessionId, cfg.Domain, "eval"));
            queryStep.Data.Behaviors.Data.Behaviors.Add(new AskAiAssistantBehavior(cfg.Question, sessionId, cfg.KnowledgeBaseId));
            queryStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(queryStep, evalStep, new AiResponseSucceededCondition(sessionId));
            AddTransition(queryStep, failStep, new AiResponseFailedCondition(sessionId));

            evalStep.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior(sessionId, cfg.ProposedActionId, cfg.TargetObjectId));
            evalStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(evalStep, passStep, new EvaluationPassedCondition(sessionId));
            AddTransition(evalStep, failStep);

            passStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(passStep, null);
            failStep.Data.Transitions.Data.Transitions.Clear();
            AddTransition(failStep, null);

            chapter.Data.FirstStep = queryStep;
            chapter.Data.Steps.Add(queryStep);
            chapter.Data.Steps.Add(evalStep);
            chapter.Data.Steps.Add(passStep);
            chapter.Data.Steps.Add(failStep);
        }

        private static void AddTransition(IStep from, IStep to, params global::VRBuilder.Core.Conditions.ICondition[] conditions)
        {
            ITransition t = EntityFactory.CreateTransition();
            if (conditions != null)
            {
                foreach (var c in conditions)
                {
                    if (c != null) t.Data.Conditions.Add(c);
                }
            }
            t.Data.TargetStep = to;
            from.Data.Transitions.Data.Transitions.Add(t);
        }
    }
}
