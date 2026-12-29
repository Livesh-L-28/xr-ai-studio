using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Extensibility;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiSdkApplicationTests
    {
        private sealed class ResponseProvider : IAiAssistantProvider
        {
            public string ProviderName => "Protocol";
            public string Answer;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request,CancellationToken ct)
                => Task.FromResult(new AiQueryResponse {Status=AiRequestStatus.Succeeded,Answer=Answer});
        }
        [Test]
        public void ApplicationConfigurationIsExplicitDetachedAndSessionIsolated()
        {
            var first=ScriptableObject.CreateInstance<XraiApplicationAsset>();
            var second=ScriptableObject.CreateInstance<XraiApplicationAsset>();
            try
            {
                first.EmbeddedWorkflowJson=ApplicationTemplateRegistry.Build("ai_chatbot").ToJson();
                first.ProviderId="ollama";first.Model="llama3.2:3b";first.SystemPrompt="Configured role";
                second.EmbeddedWorkflowJson=first.EmbeddedWorkflowJson;
                Assert.AreEqual("mock",first.ResolveWorkflowGraph().Nodes.Find(n=>n.NodeType=="llm").ProviderMode);
                var resolved=first.ResolveWorkflowGraph(true);
                Assert.AreEqual("ollama",resolved.Nodes.Find(n=>n.NodeType=="llm").ProviderMode);
                Assert.AreEqual("llama3.2:3b",resolved.Nodes.Find(n=>n.NodeType=="llm").Model);
                Assert.AreEqual("Configured role",resolved.Nodes.Find(n=>n.NodeType=="system_prompt").SystemPrompt);
                Assert.AreNotEqual(resolved.Nodes.Find(n=>n.NodeType=="memory").SessionId,second.ResolveWorkflowGraph(true).Nodes.Find(n=>n.NodeType=="memory").SessionId);
                resolved.Nodes.Clear();
                Assert.IsNotEmpty(first.ResolveWorkflowGraph().Nodes);
            }
            finally{UnityEngine.Object.DestroyImmediate(first);UnityEngine.Object.DestroyImmediate(second);}
        }
        [Test]
        public void ApplicationCannotPromiseMissingVoiceOrUnknownProvider()
        {
            var app=ScriptableObject.CreateInstance<XraiApplicationAsset>();
            try
            {
                app.EmbeddedWorkflowJson=ApplicationTemplateRegistry.Build("ai_chatbot").ToJson();
                app.EnableVoice=true;
                Assert.Throws<InvalidOperationException>(()=>app.ResolveWorkflowGraph(true));
                app.EnableVoice=false;app.ProviderId="unknown-provider";
                Assert.Throws<InvalidOperationException>(()=>app.ResolveWorkflowGraph(true));
            }
            finally{UnityEngine.Object.DestroyImmediate(app);}
        }
        [Test]
        public void ApplicationAllowlistAndApprovalConstrainRegisteredActions()
        {
            var app=ScriptableObject.CreateInstance<XraiApplicationAsset>();
            var oldRegistry=XraiToolkitServices.ActionRegistry;
            var oldProfile=XraiToolkitServices.ActiveEvaluationProfile;
            var oldApproval=WorkflowRunner.ActionApprovalHandler;
            var registry=new AiActionRegistry();int executions=0;
            var definition=new AiActionDefinition {ActionId="sdk_action",RequiresConfirmation=false,Handler=p=>executions++};
            registry.Register(definition);
            string provider="sdk-protocol-"+Guid.NewGuid().ToString("N");
            XraiProviderRegistry.RegisterLlmProvider(provider,options=>new ResponseProvider {Answer="{\"answer\":\"Ready\",\"requested_action\":\"sdk_action\"}"});
            try
            {
                XraiToolkitServices.ActionRegistry=registry;XraiToolkitServices.ActiveEvaluationProfile=null;
                app.EmbeddedWorkflowJson=ApplicationTemplateRegistry.Build("event_driven_automation").ToJson();
                app.ProviderId=provider;app.Model="protocol";
                WorkflowRunner.ActionApprovalHandler=null;
                var denied=Task.Run(()=>WorkflowRunner.ExecuteAsync(app.ResolveWorkflowGraph(true),"Run")).GetAwaiter().GetResult();
                Assert.IsFalse(denied.Succeeded);Assert.AreEqual(0,executions);
                app.AllowedActionIds.Add("sdk_action");
                var unconfirmed=Task.Run(()=>WorkflowRunner.ExecuteAsync(app.ResolveWorkflowGraph(true),"Run")).GetAwaiter().GetResult();
                Assert.IsFalse(unconfirmed.Succeeded);Assert.AreEqual(0,executions);
                WorkflowRunner.ActionApprovalHandler=(id,action,ct)=>Task.FromResult(WorkflowRunner.Dispatcher.AuthorizationService.IssueApproval(id,action.ActionId,action.TargetObjectId,action.Parameters).TokenId);
                var allowed=Task.Run(()=>WorkflowRunner.ExecuteAsync(app.ResolveWorkflowGraph(true),"Run")).GetAwaiter().GetResult();
                Assert.IsTrue(allowed.Succeeded,allowed.ErrorMessage);Assert.AreEqual(1,executions);
                definition.RequiresConfirmation=true;app.RequireHumanConfirmationForActions=false;WorkflowRunner.ActionApprovalHandler=null;
                var cannotWeaken=Task.Run(()=>WorkflowRunner.ExecuteAsync(app.ResolveWorkflowGraph(true),"Run")).GetAwaiter().GetResult();
                Assert.IsFalse(cannotWeaken.Succeeded);Assert.AreEqual(1,executions);
            }
            finally
            {
                XraiToolkitServices.ActionRegistry=oldRegistry;XraiToolkitServices.ActiveEvaluationProfile=oldProfile;
                WorkflowRunner.ActionApprovalHandler=oldApproval;UnityEngine.Object.DestroyImmediate(app);
            }
        }
        [Test]
        public void RealNaturalLanguageWorkflowCanBeReviewedSavedReloadedAndExecutedThroughSdk()
        {
            var generator=new OllamaLlmProvider(new LlmGenerationOptions {ProviderKind=LlmProviderKind.Ollama,EndpointUrl="http://127.0.0.1:11434",
                Model="llama3.2:3b",StructuredJsonOutput=true,MaxTokens=2048,ContextWindowTokens=8192,TimeoutSeconds=90,Temperature=.1f,
                SystemPrompt="Generate the requested valid workflow JSON only."});
            var proposal=Task.Run(()=>NaturalLanguageWorkflowGenerator.ProposeWithLlmAsync("Create only a three-node chatbot: text_input, llm, chat_output. Connect text_input.text_out to llm.query_in and llm.text_out to chat_output.text_in. No actions, memory, voice or tools.",generator)).GetAwaiter().GetResult();
            Assert.IsTrue(proposal.IsApprovedForApply,string.Join(";",proposal.ValidationReport.Issues.Select(i=>i.Message)));
            Assert.AreEqual("llm_structured",proposal.GenerationMode);
            Assert.AreEqual(3,proposal.ProposedGraph.Nodes.Count);
            string folder="Assets/SdkAcceptance_"+Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets",folder.Substring("Assets/".Length));
            try
            {
                var workflow=ScriptableObject.CreateInstance<WorkflowAsset>();
                workflow.SaveGraph(proposal.ProposedGraph);
                AssetDatabase.CreateAsset(workflow,folder+"/Workflow.asset");
                var app=ScriptableObject.CreateInstance<XraiApplicationAsset>();
                app.Workflow=workflow;app.ApplyApplicationConfiguration=true;app.ProviderId="ollama";app.Model="llama3.2:3b";
                app.SystemPrompt="Reply with the exact requested short token.";
                AssetDatabase.CreateAsset(app,folder+"/Application.asset");AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(folder+"/Application.asset",ImportAssetOptions.ForceUpdate);
                var loaded=AssetDatabase.LoadAssetAtPath<XraiApplicationAsset>(folder+"/Application.asset");
                var graph=loaded.ResolveWorkflowGraph();
                Assert.AreEqual("llama3.2:3b",graph.Nodes.Find(n=>n.NodeType=="llm").Model);
                var result=Task.Run(()=>WorkflowRunner.ExecuteAsync(graph,"Reply only SDK_READY.")).GetAwaiter().GetResult();
                Assert.IsTrue(result.Succeeded,result.ErrorMessage);
                StringAssert.Contains("SDK_READY",result.Answer);
            }
            finally{AssetDatabase.DeleteAsset(folder);}
        }
    }
}
