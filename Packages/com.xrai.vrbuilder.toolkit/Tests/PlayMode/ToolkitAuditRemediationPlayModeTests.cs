using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitAuditRemediationPlayModeTests
    {
        [UnityTest]
        public IEnumerator DEF007_DEF008_AdditiveSceneUnload_PreservesOtherScenesAndSessions()
        {
            ContextManager.ResetAll();
            AiSessionManager.ResetAll();

            Scene sceneA = SceneManager.CreateScene("AdditiveSceneA");
            Scene sceneB = SceneManager.CreateScene("AdditiveSceneB");
            string scopeA = ContextManager.GetSceneScopeKey(sceneA);
            string scopeB = ContextManager.GetSceneScopeKey(sceneB);

            var goA = new GameObject("PanelA");
            SceneManager.MoveGameObjectToScene(goA, sceneA);
            var semA = goA.AddComponent<SemanticSceneObject>();
            semA.SemanticId = "panel";
            semA.SetObservedValue("state", "A");

            var goB = new GameObject("PanelB");
            SceneManager.MoveGameObjectToScene(goB, sceneB);
            var semB = goB.AddComponent<SemanticSceneObject>();
            semB.SemanticId = "panel";
            semB.SetObservedValue("state", "B");

            AiSessionManager.BeginSession("procA", "sessA", scopeA);
            AiSessionManager.BeginSession("procB", "sessB", scopeB);
            ContextManager.RecordInteraction("sessA", "panel", "click");
            ContextManager.RecordInteraction("sessB", "panel", "click");

            yield return null;

            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(sceneA);
            while (!unloadOp.isDone) yield return null;
            yield return null;

            Assert.IsFalse(ContextManager.TryGetObservedValue("panel", "state", out _, scopeA));
            Assert.IsTrue(ContextManager.TryGetObservedValue("panel", "state", out string valB, scopeB));
            Assert.AreEqual("B", valB);
            Assert.IsFalse(AiSessionManager.TryGetSession("sessA", out _));
            Assert.IsTrue(AiSessionManager.TryGetSession("sessB", out _));
            Assert.AreEqual(0, ContextManager.GetSessionInteractions("sessA").Count);
            Assert.AreEqual(1, ContextManager.GetSessionInteractions("sessB").Count);

            AsyncOperation unloadB = SceneManager.UnloadSceneAsync(sceneB);
            while (!unloadB.isDone) yield return null;
        }

        [UnityTest]
        public IEnumerator DEF007_IdenticalSceneNames_RemainIsolatedBySceneHandle()
        {
            ContextManager.ResetAll();
            AiSessionManager.ResetAll();

            Scene scene1 = SceneManager.CreateScene("DuplicateNameScene");
            string scope1 = ContextManager.GetSceneScopeKey(scene1);

            var go1 = new GameObject("Obj1");
            SceneManager.MoveGameObjectToScene(go1, scene1);
            var sem1 = go1.AddComponent<SemanticSceneObject>();
            sem1.SemanticId = "shared_name_obj";
            sem1.SetObservedValue("val", "1");
            AiSessionManager.BeginSession("p1", "s1", scope1);
            yield return null;

            AsyncOperation unload1 = SceneManager.UnloadSceneAsync(scene1);
            while (!unload1.isDone) yield return null;
            yield return null;

            // Create a new scene with the exact same name; its handle differs so its scope key is unique
            Scene scene2 = SceneManager.CreateScene("DuplicateNameScene");
            string scope2 = ContextManager.GetSceneScopeKey(scene2);
            Assert.AreNotEqual(scope1, scope2);

            // Also verify simultaneous same-name-different-handle scopes do not collide or cross-clean
            string simScopeA = "SameName#1001";
            string simScopeB = "SameName#1002";
            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "valve", ScopeKey = simScopeA,
                ObservedState = new Dictionary<string, string> { { "v", "A" } }
            }));
            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "valve", ScopeKey = simScopeB,
                ObservedState = new Dictionary<string, string> { { "v", "B" } }
            }));
            AiSessionManager.BeginSession("pA", "sA", simScopeA);
            AiSessionManager.BeginSession("pB", "sB", simScopeB);

            ContextManager.UnregisterScope(simScopeA);
            AiSessionManager.ResetScope(simScopeA);
            Assert.IsFalse(ContextManager.TryGetObservedValue("valve", "v", out _, simScopeA));
            Assert.IsTrue(ContextManager.TryGetObservedValue("valve", "v", out string valB, simScopeB));
            Assert.AreEqual("B", valB);
            Assert.IsFalse(AiSessionManager.TryGetSession("sA", out _));
            Assert.IsTrue(AiSessionManager.TryGetSession("sB", out _));

            AsyncOperation unload2 = SceneManager.UnloadSceneAsync(scene2);
            while (!unload2.isDone) yield return null;
        }
    }
}
