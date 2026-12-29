using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiQuickBuilderApplicationTests
    {
        [Test]
        public void EveryRegisteredTemplate_CanBeCreatedCustomizedSavedReloadedAndReused()
        {
            string folder = "Assets/QuickBuilderAllTemplates_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            try
            {
                var templates = ApplicationTemplateRegistry.GetAll();
                Assert.AreEqual(13, templates.Count);
                foreach (ApplicationTemplateDefinition template in templates)
                {
                    string path = folder + "/" + template.TemplateId + ".asset";
                    XraiApplicationAsset created = XraiQuickBuilderWindow.CreateApplicationAssetAtPath(template, path);
                    Assert.IsNotNull(created, template.TemplateId);
                    Assert.AreEqual(template.TemplateId, created.TemplateId);
                    XRAI.Toolkit.Runtime.Workflow.WorkflowGraph initial = created.ResolveWorkflowGraph();
                    Assert.IsTrue(XRAI.Toolkit.Runtime.Workflow.WorkflowValidator.Validate(initial).IsValid, template.TemplateId);
                    var llm = initial.Nodes.Find(node => node.NodeType == "llm");
                    Assert.IsTrue(llm != null || initial.Nodes.Exists(node => node.NodeType == "multi_agent"),
                        template.TemplateId + " requires a model or multi-agent execution node.");

                    created.ApplyApplicationConfiguration = true;
                    created.ProviderId = "ollama";
                    created.Model = "qwen3:4b";
                    created.SystemPrompt = "Acceptance customization for " + template.TemplateId;
                    EditorUtility.SetDirty(created);
                    AssetDatabase.SaveAssets();
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    XraiApplicationAsset reloaded = AssetDatabase.LoadAssetAtPath<XraiApplicationAsset>(path);
                    Assert.IsNotNull(reloaded, template.TemplateId);
                    Assert.AreEqual("ollama", reloaded.ProviderId, template.TemplateId);
                    Assert.AreEqual("qwen3:4b", reloaded.Model, template.TemplateId);
                    Assert.AreEqual("Acceptance customization for " + template.TemplateId, reloaded.SystemPrompt, template.TemplateId);
                    XRAI.Toolkit.Runtime.Workflow.WorkflowGraph persisted = reloaded.ResolveWorkflowGraph();
                    Assert.IsTrue(XRAI.Toolkit.Runtime.Workflow.WorkflowValidator.Validate(persisted).IsValid, template.TemplateId);
                    WorkflowNode persistedLlm = persisted.Nodes.Find(node => node.NodeType == "llm");
                    if (persistedLlm != null)
                    {
                        Assert.AreEqual("ollama", persistedLlm.ProviderMode, template.TemplateId);
                        Assert.AreEqual("qwen3:4b", persistedLlm.Model, template.TemplateId);
                        Assert.AreEqual("Acceptance customization for " + template.TemplateId, persistedLlm.SystemPrompt, template.TemplateId);
                    }
                }
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        [Test]
        public void QuickBuilderCreatesReloadsAndAppliesAReusableTemplateApplicationAsset()
        {
            string folder = "Assets/QuickBuilderAcceptance_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            string path = folder + "/Application.asset";
            try
            {
                var template = ApplicationTemplateRegistry.GetAll()[0];
                XraiApplicationAsset created = XraiQuickBuilderWindow.CreateApplicationAssetAtPath(template, path);
                Assert.IsNotNull(created);
                Assert.AreEqual(template.TemplateId, created.TemplateId);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var loaded = AssetDatabase.LoadAssetAtPath<XraiApplicationAsset>(path);
                Assert.IsNotNull(loaded);
                Assert.IsTrue(XRAI.Toolkit.Runtime.Workflow.WorkflowValidator.Validate(loaded.ResolveWorkflowGraph()).IsValid);

                loaded.ApplyApplicationConfiguration = true;
                loaded.ProviderId = "ollama";
                loaded.Model = "llama3.2:3b";
                loaded.SystemPrompt = "Reusable Quick Builder configuration.";
                EditorUtility.SetDirty(loaded);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var reloaded = AssetDatabase.LoadAssetAtPath<XraiApplicationAsset>(path);
                XRAI.Toolkit.Runtime.Workflow.WorkflowGraph resolved = reloaded.ResolveWorkflowGraph();
                Assert.AreEqual("ollama", resolved.Nodes.Find(node => node.NodeType == "llm").ProviderMode);
                Assert.AreEqual("llama3.2:3b", resolved.Nodes.Find(node => node.NodeType == "llm").Model);
                Assert.AreEqual("Reusable Quick Builder configuration.", resolved.Nodes.Find(node => node.NodeType == "system_prompt").SystemPrompt);
                Assert.Throws<System.InvalidOperationException>(() => XraiQuickBuilderWindow.CreateApplicationAssetAtPath(template, path));
                Assert.Throws<System.ArgumentException>(() => XraiQuickBuilderWindow.CreateApplicationAssetAtPath(template, "../outside.asset"));
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }
    }
}
