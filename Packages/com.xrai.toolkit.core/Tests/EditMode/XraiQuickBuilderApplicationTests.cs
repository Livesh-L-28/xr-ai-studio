using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiQuickBuilderApplicationTests
    {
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
