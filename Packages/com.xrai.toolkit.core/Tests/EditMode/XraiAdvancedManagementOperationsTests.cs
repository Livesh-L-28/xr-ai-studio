using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiAdvancedManagementOperationsTests
    {
        private sealed class Tool : IXraiToolHandler
        {
            public XraiToolDescriptor Descriptor { get; } = new XraiToolDescriptor { ToolId = "managed_read", RequiresHumanConfirmation = true };
            public int Calls;
            public Task<XraiToolExecutionResult> ExecuteAsync(IReadOnlyDictionary<string, string> parameters, bool dryRun, CancellationToken token)
            {
                Calls++;
                return Task.FromResult(new XraiToolExecutionResult { Succeeded = true, Output = parameters["value"], DryRun = dryRun });
            }
        }

        [Test]
        public void ManagerProfiles_SaveReload_AndKnowledgeProfileBindingPreservesActualSourceAndParser()
        {
            string folder = "Assets/XraiManagerProfileTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            try
            {
                var provider = ScriptableObject.CreateInstance<LlmProviderProfileAsset>(); provider.providerKind = LlmProviderKind.Mock;
                var agents = ScriptableObject.CreateInstance<XraiAgentManagerProfileAsset>();
                agents.roles.Add(new ManagedAgentRole { agentId = "research", provider = provider }); agents.maxSteps = 2;
                var policy = ScriptableObject.CreateInstance<XraiToolPolicyProfileAsset>(); policy.allowedToolIds = new[] { "managed_read" };
                var vision = ScriptableObject.CreateInstance<XraiVisionManagerProfileAsset>(); vision.endpointUrl = "https://vision.example/analyze"; vision.bearerTokenEnvVarName = "VISION_TOKEN_NAME";
                var evaluation = ScriptableObject.CreateInstance<XraiEvaluationManagerProfileAsset>(); evaluation.provider = provider;
                var knowledge = ScriptableObject.CreateInstance<KnowledgeBaseProfileAsset>();
                knowledge.documentPath = "manual.docx"; knowledge.documentParserEndpoint = "https://parser.example/parse";
                knowledge.documentParserTokenEnvVar = "PARSER_TOKEN_NAME"; knowledge.ocrProviderId = "vision-ocr"; knowledge.chunkingMode = "sentence";
                var assets = new XraiVersionedProfileAsset[] { provider, agents, policy, vision, evaluation, knowledge };
                for (int index = 0; index < assets.Length; index++) AssetDatabase.CreateAsset(assets[index], folder + "/profile" + index + ".asset");
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                var loadedAgents = AssetDatabase.LoadAssetAtPath<XraiAgentManagerProfileAsset>(folder + "/profile1.asset");
                Assert.AreEqual(2, loadedAgents.maxSteps); Assert.AreSame(provider, loadedAgents.roles[0].provider);
                var loadedPolicy = AssetDatabase.LoadAssetAtPath<XraiToolPolicyProfileAsset>(folder + "/profile2.asset");
                CollectionAssert.AreEqual(new[] { "managed_read" }, loadedPolicy.allowedToolIds);
                Assert.AreEqual("https://vision.example/analyze", AssetDatabase.LoadAssetAtPath<XraiVisionManagerProfileAsset>(folder + "/profile3.asset").endpointUrl);
                Assert.AreEqual("VISION_TOKEN_NAME", AssetDatabase.LoadAssetAtPath<XraiVisionManagerProfileAsset>(folder + "/profile3.asset").bearerTokenEnvVarName);
                Assert.AreSame(provider, AssetDatabase.LoadAssetAtPath<XraiEvaluationManagerProfileAsset>(folder + "/profile4.asset").provider);
                var loadedKnowledge = AssetDatabase.LoadAssetAtPath<KnowledgeBaseProfileAsset>(folder + "/profile5.asset");
                var node = XraiAdvancedManagementOperations.CreateKnowledgeNode(loadedKnowledge);
                Assert.AreEqual("manual.docx", node.DocumentPath);
                Assert.AreEqual("https://parser.example/parse", node.DocumentParserEndpoint);
                Assert.AreEqual("PARSER_TOKEN_NAME", node.DocumentParserTokenEnvVar);
                Assert.AreEqual("vision-ocr", node.OcrProviderId);
                XraiProfileInspectorHelper.ApplyProfileToNode(loadedKnowledge, node);
                node.DocumentPath = "changed.pdf";
                XraiProfileInspectorHelper.CopyNodeToProfile(node, loadedKnowledge);
                Assert.AreEqual("changed.pdf", loadedKnowledge.documentPath);
                Assert.AreEqual("sentence", loadedKnowledge.chunkingMode);
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        [Test]
        public async Task ToolManager_AppliesOnlyKnownExplicitPermissions_AndUsesPerCallApproval()
        {
            var policy = ScriptableObject.CreateInstance<XraiToolPolicyProfileAsset>();
            var registry = new XraiToolRegistry(); var handler = new Tool(); registry.Register(handler);
            try
            {
                policy.allowedToolIds = new[] { "unknown" };
                Assert.Throws<ArgumentException>(() => XraiAdvancedManagementOperations.ApplyToolPolicy(policy, registry));
                Assert.IsFalse(registry.IsExecutionAllowed("managed_read"));
                policy.allowedToolIds = new[] { "managed_read" };
                Assert.AreEqual(1, XraiAdvancedManagementOperations.ApplyToolPolicy(policy, registry));
                var denied = await XraiAdvancedManagementOperations.InvokeToolAsync(registry, "managed_read", "{\"value\":\"state\"}", false, false, CancellationToken.None);
                Assert.IsTrue(denied.Rejected); Assert.AreEqual(0, handler.Calls);
                var allowed = await XraiAdvancedManagementOperations.InvokeToolAsync(registry, "managed_read", "{\"value\":\"state\"}", false, true, CancellationToken.None);
                Assert.IsTrue(allowed.Succeeded); Assert.AreEqual("state", allowed.Output); Assert.AreEqual(1, handler.Calls);
                policy.allowedToolIds = Array.Empty<string>();
                XraiAdvancedManagementOperations.ApplyToolPolicy(policy, registry);
                var revoked = await XraiAdvancedManagementOperations.InvokeToolAsync(registry, "managed_read", "{\"value\":\"state\"}", false, true, CancellationToken.None);
                Assert.IsTrue(revoked.Rejected); Assert.AreEqual(1, handler.Calls);
            }
            finally { UnityEngine.Object.DestroyImmediate(policy); }
        }

        [TestCase("[]")]
        [TestCase("[{\"TestCaseId\":\"a\",\"Question\":\"q\",\"ExpectedResult\":\"123\"}]")]
        [TestCase("[{\"TestCaseId\":\"a\",\"Question\":\"q\"},{\"TestCaseId\":\"a\",\"Question\":\"q2\"}]")]
        public void EvaluationManager_RejectsInvalidDatasetsBeforeProviderExecution(string json)
            => Assert.Throws<ArgumentException>(() => XraiAdvancedManagementOperations.ParseDataset(json, 10));

        [Test]
        public async Task EvaluationManager_DoesNotRelabelMockAsLive_AndRecordsActualProviderFailures()
        {
            var cases = XraiAdvancedManagementOperations.ParseDataset("[{\"TestCaseId\":\"one\",\"Question\":\"hello\",\"EvaluationMode\":\"live\"}]", 10);
            var options = new LlmGenerationOptions { ProviderKind = LlmProviderKind.Mock };
            var report = await XraiAdvancedManagementOperations.EvaluateDatasetAsync(options, cases, CancellationToken.None, new MockAiAssistantProvider(shouldFail: true));
            Assert.AreEqual(1, report.SampleSize);
            Assert.AreEqual("mock", report.Results[0].EvaluationMode);
            Assert.IsFalse(report.Results[0].Passed);
            Assert.AreEqual("Failed", report.Results[0].ActualResult);
            StringAssert.Contains("Mock", report.Results[0].Provider);
        }

        [Test]
        public async Task AgentManager_ValidatesProfilesAndReturnsBoundedActualRoleTrace()
        {
            var profile = ScriptableObject.CreateInstance<XraiAgentManagerProfileAsset>();
            var provider = ScriptableObject.CreateInstance<LlmProviderProfileAsset>(); provider.providerKind = LlmProviderKind.Mock;
            try
            {
                profile.roles.Add(new ManagedAgentRole { agentId = "worker", role = "Read", provider = provider });
                var result = await XraiAdvancedManagementOperations.RunAgentsAsync(profile, "Inspect the provided state", CancellationToken.None);
                Assert.IsTrue(result.Succeeded, result.FailureReason);
                Assert.AreEqual(1, result.Trace.Count);
                StringAssert.Contains("MOCK", result.FinalOutput);
                profile.roles.Add(new ManagedAgentRole { agentId = "worker", provider = provider });
                Assert.ThrowsAsync<ArgumentException>(async () => await XraiAdvancedManagementOperations.RunAgentsAsync(profile, "task", CancellationToken.None));
            }
            finally { UnityEngine.Object.DestroyImmediate(profile); UnityEngine.Object.DestroyImmediate(provider); }
        }

        [Test]
        public void AgentManager_AddsReusableTemplateRoleToSavedProfileAndRejectsDuplicates()
        {
            string folder = "Assets/XraiAgentTemplateTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            try
            {
                var profile = ScriptableObject.CreateInstance<XraiAgentManagerProfileAsset>();
                AssetDatabase.CreateAsset(profile, folder + "/Agents.asset");
                var role = XraiAdvancedManagementOperations.AddAgentTemplateRole(profile, "researcher");
                Assert.AreEqual("researcher", role.agentId);
                Assert.AreEqual("Researcher", role.role);
                StringAssert.Contains("grounded facts", role.instructions);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(folder + "/Agents.asset", ImportAssetOptions.ForceUpdate);
                var reloaded = AssetDatabase.LoadAssetAtPath<XraiAgentManagerProfileAsset>(folder + "/Agents.asset");
                Assert.AreEqual(1, reloaded.roles.Count);
                Assert.AreEqual("researcher", reloaded.roles[0].agentId);
                Assert.Throws<ArgumentException>(() => XraiAdvancedManagementOperations.AddAgentTemplateRole(reloaded, "RESEARCHER"));
                Assert.Throws<ArgumentException>(() => XraiAdvancedManagementOperations.AddAgentTemplateRole(reloaded, "unknown-template"));
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        [Test]
        public void ManagementSurfaceNames_FollowAuthoritativeSeventeenWithoutNewWindows()
        {
            Assert.AreEqual(17, Enum.GetValues(typeof(XraiManagementHubWindow.HubTab)).Length);
            Assert.AreEqual(13, XRAI.Toolkit.Runtime.Templates.ApplicationTemplateRegistry.GetAll().Count);
            // UI construction alone is not functional acceptance; manager operation tests above cover actual behavior.
        }
    }
}
