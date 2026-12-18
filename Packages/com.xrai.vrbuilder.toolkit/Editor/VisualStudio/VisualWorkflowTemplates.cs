using UnityEngine;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    public enum VisualTemplateKind
    {
        BasicAiAssistant,
        KnowledgeGroundedAssistant,
        ContextAwareAssistant,
        AiGuidedProcedureWithEvaluation,
        MultiTurnAssistant,
        VoiceOutputAssistant
    }

    /// <summary>
    /// Ready-to-use visual WorkflowGraph templates (A-D) and domain sample presets.
    /// </summary>
    public static class VisualWorkflowTemplates
    {
        public static WorkflowGraph CreateTemplate(VisualTemplateKind kind)
        {
            return kind switch
            {
                VisualTemplateKind.BasicAiAssistant => CreateBasicAssistant(),
                VisualTemplateKind.KnowledgeGroundedAssistant => CreateKnowledgeGrounded(),
                VisualTemplateKind.ContextAwareAssistant => CreateContextAware(),
                VisualTemplateKind.MultiTurnAssistant => CreateMultiTurnAssistant(),
                VisualTemplateKind.VoiceOutputAssistant => CreateVoiceOutputAssistant(),
                _ => CreateGuidedProcedureWithEvaluation("XRAI_Guided_Procedure", "sess-guided-1", "kb-default",
                    "How do I safely complete this procedure?", "toggle_power", "equip_panel", "power", "on")
            };
        }

        public static WorkflowGraph CreateEquipmentSampleWorkflow()
            => CreateGuidedProcedureWithEvaluation(
                "Generic Equipment Sample",
                "sess-equip-sample",
                "kb-equipment",
                "How do I power on the unit?",
                "toggle_power",
                "equip_panel",
                "power",
                "on",
                "Generic Equipment Visual Workflow");

        public static WorkflowGraph CreatePrinterSampleWorkflow()
            => CreateGuidedProcedureWithEvaluation(
                "Generic Printer Sample",
                "sess-printer-sample",
                "kb-printer",
                "How do I load A4 paper?",
                "load_paper",
                "tray_1",
                "paper_loaded",
                "true",
                "Generic Printer Visual Workflow");

        private static WorkflowGraph CreateBasicAssistant()
        {
            var g = new WorkflowGraph { WorkflowName = "Template A — Basic AI Assistant", ProcessName = "XRAI_Basic_Assistant" };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "User Question", Question = "What does this control do?", PositionX = 40, PositionY = 220 };
            var nAi = new WorkflowNode { NodeType = "ask_ai", Title = "Ask AI Assistant", PositionX = 400, PositionY = 220 };
            var nDisp = new WorkflowNode { NodeType = "display_answer", Title = "Display Answer", PositionX = 760, PositionY = 40 };
            var nClar = new WorkflowNode { NodeType = "update_context", Title = "Clarification Context", PositionX = 760, PositionY = 260 };
            var nFail = new WorkflowNode { NodeType = "branch_failure", Title = "Handle Failure", PositionX = 760, PositionY = 480 };
            g.Nodes.AddRange(new[] { nStart, nAi, nDisp, nClar, nFail });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nStart.NodeId, FromPortId = "out", ToNodeId = nAi.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "success", ToNodeId = nDisp.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "clarification", ToNodeId = nClar.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nClar.NodeId, FromPortId = "out", ToNodeId = nAi.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "failure", ToNodeId = nFail.NodeId, ToPortId = "in" });
            return g;
        }

        private static WorkflowGraph CreateKnowledgeGrounded()
        {
            var g = new WorkflowGraph { WorkflowName = "Template B — Knowledge-Grounded Assistant", ProcessName = "XRAI_Grounded_Assistant" };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "User Question", Question = "How do I service this unit?", PositionX = 40, PositionY = 180 };
            var nCtx = new WorkflowNode { NodeType = "capture_context", Title = "Capture XR Context", PositionX = 400, PositionY = 180 };
            var nRag = new WorkflowNode { NodeType = "grounded_guidance", Title = "Request Grounded Guidance", KnowledgeBaseId = "kb-default", PositionX = 760, PositionY = 180 };
            var nCit = new WorkflowNode { NodeType = "validate_citation", Title = "Validate Citation", PositionX = 1120, PositionY = 60 };
            var nFail = new WorkflowNode { NodeType = "branch_failure", Title = "Handle Failure", PositionX = 1120, PositionY = 280 };
            g.Nodes.AddRange(new[] { nStart, nCtx, nRag, nCit, nFail });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nStart.NodeId, FromPortId = "out", ToNodeId = nCtx.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nCtx.NodeId, FromPortId = "out", ToNodeId = nRag.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nRag.NodeId, FromPortId = "success", ToNodeId = nCit.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nRag.NodeId, FromPortId = "failure", ToNodeId = nFail.NodeId, ToPortId = "in" });
            return g;
        }

        private static WorkflowGraph CreateMultiTurnAssistant()
        {
            var g = new WorkflowGraph { WorkflowName = "Template E — Multi-turn Assistant", ProcessName = "XRAI_MultiTurn_Assistant" };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "User Question", Question = "Remember: my target unit is AC-200.", SessionId = "sess-multiturn", PositionX = 40, PositionY = 180 };
            var nMem = new WorkflowNode { NodeType = "update_context", Title = "Session Memory", SessionId = "sess-multiturn", TargetObjectId = "AC-200", PositionX = 380, PositionY = 180 };
            var nAi = new WorkflowNode { NodeType = "ask_ai", Title = "Ask AI (Multi-turn)", SessionId = "sess-multiturn", Question = "What unit did I mention?", PositionX = 720, PositionY = 180 };
            var nOut = new WorkflowNode { NodeType = "display_answer", Title = "Display Answer", SessionId = "sess-multiturn", PositionX = 1080, PositionY = 80 };
            var nFail = new WorkflowNode { NodeType = "branch_failure", Title = "Handle Failure", SessionId = "sess-multiturn", PositionX = 1080, PositionY = 280 };
            g.Nodes.AddRange(new[] { nStart, nMem, nAi, nOut, nFail });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nStart.NodeId, FromPortId = "out", ToNodeId = nMem.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nMem.NodeId, FromPortId = "out", ToNodeId = nAi.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "success", ToNodeId = nOut.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "failure", ToNodeId = nFail.NodeId, ToPortId = "in" });
            return g;
        }

        private static WorkflowGraph CreateVoiceOutputAssistant()
        {
            var g = new WorkflowGraph { WorkflowName = "Template F — Voice Output Assistant", ProcessName = "XRAI_Voice_Output_Assistant" };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "User Question", Question = "Give a short spoken safety reminder.", SessionId = "sess-voice", PositionX = 40, PositionY = 180 };
            var nAi = new WorkflowNode { NodeType = "ask_ai", Title = "Ask AI Assistant", SessionId = "sess-voice", PositionX = 380, PositionY = 180 };
            var nVox = new WorkflowNode { NodeType = "speak_response", Title = "Speak AI Response", SessionId = "sess-voice", VoiceLanguage = "en", PositionX = 740, PositionY = 80 };
            var nFail = new WorkflowNode { NodeType = "branch_failure", Title = "Handle Failure", SessionId = "sess-voice", PositionX = 740, PositionY = 280 };
            g.Nodes.AddRange(new[] { nStart, nAi, nVox, nFail });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nStart.NodeId, FromPortId = "out", ToNodeId = nAi.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "success", ToNodeId = nVox.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAi.NodeId, FromPortId = "failure", ToNodeId = nFail.NodeId, ToPortId = "in" });
            return g;
        }

        private static WorkflowGraph CreateContextAware()
        {
            var g = CreateKnowledgeGrounded();
            g.WorkflowName = "Template C — Context-Aware AI Assistant";
            g.ProcessName = "XRAI_Context_Aware_Assistant";
            return g;
        }

        public static WorkflowGraph CreateGuidedProcedureWithEvaluation(
            string processName,
            string sessionId,
            string kbId,
            string question,
            string actionId,
            string targetId,
            string stateKey,
            string expectedVal,
            string workflowName = "Template D — AI-Guided Procedure with Evaluation")
        {
            var g = new WorkflowGraph { WorkflowName = workflowName, ProcessName = processName };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "User Question", Question = question, SessionId = sessionId, PositionX = 40, PositionY = 220 };
            var nCtx = new WorkflowNode { NodeType = "capture_context", Title = "Capture XR Context", SessionId = sessionId, TargetObjectId = targetId, PositionX = 400, PositionY = 220 };
            var nRag = new WorkflowNode { NodeType = "grounded_guidance", Title = "Request Grounded Guidance", SessionId = sessionId, KnowledgeBaseId = kbId, Question = question, PositionX = 760, PositionY = 220 };
            var nEval = new WorkflowNode { NodeType = "evaluate_response", Title = "Evaluate AI Response", SessionId = sessionId, ProposedActionId = actionId, TargetObjectId = targetId, PositionX = 1120, PositionY = 40 };
            var nAct = new WorkflowNode { NodeType = "validate_action", Title = "Validate Approved Action", SessionId = sessionId, ProposedActionId = actionId, TargetObjectId = targetId, PositionX = 1480, PositionY = 40 };
            var nObs = new WorkflowNode { NodeType = "verify_observed_state", Title = "Verify Observed State", SessionId = sessionId, TargetObjectId = targetId, ObservedStateKey = stateKey, ObservedStateExpectedValue = expectedVal, PositionX = 1840, PositionY = 40 };
            var nDone = new WorkflowNode { NodeType = "procedure_complete", Title = "Procedure Complete", SessionId = sessionId, PositionX = 2200, PositionY = 40 };
            var nClar = new WorkflowNode { NodeType = "update_context", Title = "Clarification Follow-Up", SessionId = sessionId, TargetObjectId = targetId, PositionX = 1120, PositionY = 260 };
            var nFail = new WorkflowNode { NodeType = "branch_failure", Title = "Handle Failure", SessionId = sessionId, PositionX = 1120, PositionY = 480 };

            g.Nodes.AddRange(new[] { nStart, nCtx, nRag, nEval, nAct, nObs, nDone, nClar, nFail });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nStart.NodeId, FromPortId = "out", ToNodeId = nCtx.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nCtx.NodeId, FromPortId = "out", ToNodeId = nRag.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nRag.NodeId, FromPortId = "success", ToNodeId = nEval.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nEval.NodeId, FromPortId = "out", ToNodeId = nAct.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nAct.NodeId, FromPortId = "out", ToNodeId = nObs.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nObs.NodeId, FromPortId = "out", ToNodeId = nDone.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nRag.NodeId, FromPortId = "clarification", ToNodeId = nClar.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nClar.NodeId, FromPortId = "out", ToNodeId = nRag.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nRag.NodeId, FromPortId = "failure", ToNodeId = nFail.NodeId, ToPortId = "in" });
            return g;
        }
    }
}
