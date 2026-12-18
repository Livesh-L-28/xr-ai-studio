using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class ArchitectureHardeningEditModeTests
    {
        [Test]
        public void PortMatrix_EnforcesStrictTypesAndFanOut()
        {
            // Valid ControlFlow & Intelligence connections
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("trigger", "exec_out", "branch", "true_out") == false); // both outputs
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("llm", "text_out", "json_parser", "json_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("llm", "text_out", "branch", "value_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("llm", "text_out", "fallback", "primary_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("text_input", "text_out", "text_template", "query_in"));

            // Unsafe implicit conversions rejected
            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("microphone", "audio_out", "llm", "query_in"));
            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("system_prompt", "prompt_out", "llm", "evidence_in"));
            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("scene_context", "context_out", "llm", "memory_in"));
        }

        [Test]
        public void WorkflowDoctor_DetectsSingleInputConflict_And_QuickFixInsertsInputRouter()
        {
            var g = new WorkflowGraph { WorkflowName = "Conflict Graph" };
            var t1 = new WorkflowNode { NodeType = "text_input", Title = "Text 1", SampleInputText = "Hello" };
            var stt = new WorkflowNode { NodeType = "speech_to_text", Title = "STT" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            g.Nodes.Add(t1);
            g.Nodes.Add(stt);
            g.Nodes.Add(llm);
            g.Edges.Add(new WorkflowEdge { FromNodeId = t1.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = stt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });

            WorkflowDoctorReport doc = WorkflowDoctorService.Diagnose(g);
            Assert.IsFalse(doc.CanRun);
            Assert.IsTrue(doc.Items.Any(i => i.QuickFixId == "insert_input_router"));

            Assert.IsTrue(WorkflowDoctorService.ApplyQuickFix(g, "insert_input_router"));
            WorkflowDoctorReport fixedDoc = WorkflowDoctorService.Diagnose(g);
            Assert.IsTrue(fixedDoc.CanRun, string.Join("; ", fixedDoc.Items.Select(i => i.Explanation)));
            Assert.IsTrue(g.Nodes.Any(n => n.NodeType == "input_router"));
        }

        [Test]
        public void MemoryFeedbackEdge_DoesNotTriggerFalseCycleRejection()
        {
            var g = new WorkflowGraph { WorkflowName = "Memory Loop Safe" };
            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text", SampleInputText = "Hi" };
            var mem = new WorkflowNode { NodeType = "memory", Title = "Memory", SessionId = "sess-mem-hardening" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            g.Nodes.Add(txt);
            g.Nodes.Add(mem);
            g.Nodes.Add(llm);

            g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = mem.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = mem.NodeId, ToPortId = "response_in" });

            WorkflowValidationReport val = WorkflowValidator.Validate(g);
            Assert.IsTrue(val.IsValid, string.Join("; ", val.Errors));

            WorkflowExecutionResult res = Task.Run(() => WorkflowRunner.ExecuteAsync(g)).GetAwaiter().GetResult();
            Assert.IsTrue(res.Succeeded, res.ErrorMessage);
            Assert.AreEqual(WorkflowLifecycleState.Completed, res.LifecycleState);
        }

        [Test]
        public void ControlFlow_ExplicitFallback_And_ActionDuplicatePrevention()
        {
            var g = new WorkflowGraph { WorkflowName = "Fallback Test" };
            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text", SampleInputText = "Test" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "ollama", EndpointUrl = "http://127.0.0.1:19998", TimeoutSeconds = 2f, Streaming = false };
            var fb = new WorkflowNode { NodeType = "fallback", Title = "Fallback", FallbackText = "Service offline — safe fallback." };
            g.Nodes.Add(txt);
            g.Nodes.Add(llm);
            g.Nodes.Add(fb);
            g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = fb.NodeId, ToPortId = "primary_in" });

            WorkflowExecutionResult res = Task.Run(() => WorkflowRunner.ExecuteAsync(g)).GetAwaiter().GetResult();
            Assert.IsTrue(res.Succeeded);
            Assert.AreEqual("Service offline — safe fallback.", res.Answer);

            // Duplicate action prevention per RequestId
            int execCount = 0;
            var reg = new AiActionRegistry();
            reg.Register(new AiActionDefinition { ActionId = "toggle", TargetObjectId = "panel", Handler = _ => execCount++ });
            var profile = new EvaluationProfile { AllowedActions = { "toggle" }, AllowedTargetObjects = { "panel" } };

            AiActionExecutionResult first = reg.ExecuteOnceForRequest("req-1", new ProposedAction { ActionId = "toggle", TargetObjectId = "panel" }, profile);
            AiActionExecutionResult dup = reg.ExecuteOnceForRequest("req-1", new ProposedAction { ActionId = "toggle", TargetObjectId = "panel" }, profile);
            Assert.IsTrue(first.Executed);
            Assert.IsTrue(dup.Rejected);
            Assert.AreEqual(1, execCount);
        }
    }
}
