using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class ReleaseAcceptanceVerificationTests
    {
        [Test]
        public void ComponentInspector_RendersAllCoreComponentTypes_WithoutExceptions()
        {
            var scroll = new ScrollView();
            var inspector = new XraiComponentInspectorView(scroll, _ => { }, _ => { });
            string[] nodeTypes =
            {
                "llm", "rag", "system_prompt", "scene_context", "memory",
                "structured_validation", "approved_action", "microphone",
                "speech_to_text", "text_to_speech", "audio_output"
            };

            foreach (string nt in nodeTypes)
            {
                var node = new WorkflowNode { NodeType = nt, Title = nt };
                Assert.DoesNotThrow(() => inspector.Render(node), $"Failed rendering Inspector for '{nt}'");
                Assert.Greater(scroll.childCount, 0, $"Inspector produced zero VisualElements for '{nt}'");
            }
        }

        [Test]
        public void ManagementHub_ExposesAllSeventeenNamedSurfacesAndOpensEveryTab()
        {
            var win = ScriptableObject.CreateInstance<XraiManagementHubWindow>();
            try
            {
                win.CreateGUI();
                string[] expected =
                {
                    "1. AI Model Manager", "2. Provider Manager", "3. Knowledge Base & RAG",
                    "4. Agent Manager", "5. Tools & MCP", "6. Scene & XR Context",
                    "7. Memory Manager", "8. Voice & Audio", "9. Vision & Multimodal",
                    "10. System Prompt & Structured Output", "11. Evaluation Manager",
                    "12. Monitoring & Diagnostics", "13. Deployment Manager", "14. AI Service Manager",
                    "15. Workflow & Template", "16. Reusable Config Profiles", "17. Security & Governance"
                };
                var labels = win.rootVisualElement.Query<Button>().ToList().Select(button => button.text).ToList();
                foreach (string label in expected) CollectionAssert.Contains(labels, label, "Missing named management surface: " + label);
                foreach (XraiManagementHubWindow.HubTab tab in Enum.GetValues(typeof(XraiManagementHubWindow.HubTab)))
                    Assert.DoesNotThrow(() => XraiManagementHubWindow.ShowTab(tab), $"Failed opening HubTab '{tab}'");
            }
            finally
            {
                win.Close();
                UnityEngine.Object.DestroyImmediate(win);
            }
        }

        [Test]
        public void ProfileLifecycle_CreateAssignOverrideResetAndDelete_WorksEndToEnd()
        {
            var created = XraiProfileInspectorHelper.CreateProfileAsset(typeof(LlmProviderProfileAsset), "TempAcceptanceLlm") as LlmProviderProfileAsset;
            Assert.IsNotNull(created);
            string assetPath = AssetDatabase.GetAssetPath(created);
            try
            {
                created.model = "qwen3:4b";
                created.temperature = 0.35f;
                EditorUtility.SetDirty(created);
                AssetDatabase.SaveAssets();

                var node = new WorkflowNode { NodeType = "llm" };
                XraiProfileInspectorHelper.AssignProfileToNode(node, created, applyValues: true);
                Assert.AreEqual("qwen3:4b", node.Model);
                Assert.AreEqual(0.35f, node.Temperature, 0.001f);
                Assert.IsFalse(string.IsNullOrEmpty(node.AssignedProfileGuid));

                // Override & Reset
                node.OverrideModel = true;
                node.Model = "custom-override";
                var resolvedOverride = XraiConfigResolver.ResolveLlmOptions(node, created, null);
                Assert.AreEqual("custom-override", resolvedOverride.Model);

                node.OverrideModel = false;
                var resolvedReset = XraiConfigResolver.ResolveLlmOptions(node, created, null);
                Assert.AreEqual("qwen3:4b", resolvedReset.Model);
            }
            finally
            {
                if (!string.IsNullOrEmpty(assetPath)) AssetDatabase.DeleteAsset(assetPath);
            }
        }

        [Test]
        public void UiPrefabs_AllTwelveInstantiateWithZeroMissingScripts()
        {
            XraiPrefabFactory.EnsureAllPrefabsExist();
            Assert.AreEqual(12, XraiPrefabFactory.PrefabSpecs.Length);

            foreach (var spec in XraiPrefabFactory.PrefabSpecs)
            {
                string path = XraiPrefabFactory.GetPrefabAssetPath(spec.TypeId);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Missing prefab asset at '{path}'");

                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    int missingCount = 0;
                    foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
                    {
                        missingCount += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    }
                    Assert.AreEqual(0, missingCount, $"Prefab '{spec.FileName}' has missing MonoBehaviours.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
        }

        [Test]
        public void RuntimeAssembly_HasZeroUnityEditorOrVrBuilderReferences()
        {
            var runtimeAsm = typeof(AiQueryRequest).Assembly;
            var refs = runtimeAsm.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.IsFalse(refs.Any(r => r.IndexOf("UnityEditor", StringComparison.OrdinalIgnoreCase) >= 0),
                "XRAI.Toolkit.Runtime must not reference UnityEditor.");
            Assert.IsFalse(refs.Any(r => r.IndexOf("VRBuilder", StringComparison.OrdinalIgnoreCase) >= 0),
                "XRAI.Toolkit.Runtime must not have a mandatory VRBuilder dependency.");
        }
    }
}
