using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiProfilePersistenceTests
    {
        [Test]
        public void LlmProviderProfile_PersistsRouteQualityCostCapabilitiesAndTasks()
        {
            string folder = "Assets/RouteProfilePersistence_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", System.IO.Path.GetFileName(folder));
            string path = folder + "/Provider.asset";
            try
            {
                var profile = ScriptableObject.CreateInstance<LlmProviderProfileAsset>();
                profile.routingQualityScore = 4.5f;
                profile.routingExpectedLatencyMs = 275f;
                profile.routingCostPer1KTokens = 0.37f;
                profile.routingSupportsVision = true;
                profile.routingSupportsToolCalling = true;
                profile.routingTaskTypes = new[] { "inspection", "chat" };
                AssetDatabase.CreateAsset(profile, path);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

                var loaded = AssetDatabase.LoadAssetAtPath<LlmProviderProfileAsset>(path);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(4.5f, loaded.routingQualityScore);
                Assert.AreEqual(275f, loaded.routingExpectedLatencyMs);
                Assert.AreEqual(0.37f, loaded.routingCostPer1KTokens);
                Assert.IsTrue(loaded.routingSupportsVision && loaded.routingSupportsToolCalling);
                CollectionAssert.AreEqual(new[] { "inspection", "chat" }, loaded.routingTaskTypes);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
                AssetDatabase.Refresh();
            }
        }
        [TestCase(typeof(LlmProviderProfileAsset))]
        [TestCase(typeof(EmbeddingProviderProfileAsset))]
        [TestCase(typeof(KnowledgeBaseProfileAsset))]
        [TestCase(typeof(SceneContextProfileAsset))]
        [TestCase(typeof(MemoryProfileAsset))]
        [TestCase(typeof(SystemPromptTemplateAsset))]
        [TestCase(typeof(SttProviderProfileAsset))]
        [TestCase(typeof(TtsProviderProfileAsset))]
        [TestCase(typeof(VoiceConfigurationProfileAsset))]
        [TestCase(typeof(ActionConfigurationProfileAsset))]
        [TestCase(typeof(DeploymentProfileAsset))]
        public void EveryConcreteProfileRetainsItsScriptWhenSavedAndReloaded(Type type)
        {
            string folder = "Assets/ProfilePersistence_" + Guid.NewGuid().ToString("N");
            string path = folder + "/Profile.asset";
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            var profile = ScriptableObject.CreateInstance(type);
            try
            {
                var script = MonoScript.FromScriptableObject(profile);
                Assert.IsNotNull(script, type.Name + " has no serializable MonoScript.");
                Assert.AreEqual(type, script.GetClass());
                AssetDatabase.CreateAsset(profile, path);
                AssetDatabase.SaveAssets();
                Resources.UnloadAsset(profile);
                profile = null;
                var reloaded = AssetDatabase.LoadAssetAtPath(path, type);
                Assert.IsNotNull(reloaded, type.Name + " could not be loaded from its saved asset.");
                Assert.AreEqual(type, reloaded.GetType());
                Assert.AreEqual(1, ((XraiVersionedProfileAsset)reloaded).SchemaVersion);
            }
            finally
            {
                if (profile != null && !EditorUtility.IsPersistent(profile)) UnityEngine.Object.DestroyImmediate(profile);
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
