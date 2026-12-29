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
