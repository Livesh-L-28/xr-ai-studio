using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.PlayMode
{
    public sealed class CompleteProductPlayModeTests
    {
        [UnityTest]
        public IEnumerator ObjectHighlighter_HighlightsAndRestoresMaterialAndRejectsUnknown()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = Color.white;
            var renderer = cube.GetComponent<Renderer>();
            renderer.sharedMaterial = mat;

            var hl = cube.AddComponent<AiObjectHighlighter>();
            hl.RegisterTarget("power_btn", cube, "Power");

            Assert.IsFalse(hl.Highlight("unknown_id"));
            Assert.IsTrue(hl.Highlight("power_btn", 10f));
            Assert.AreEqual("power_btn", hl.ActiveTargetId);
            Assert.AreNotSame(mat, renderer.sharedMaterial);

            yield return null;

            hl.ClearHighlight();
            Assert.AreEqual(string.Empty, hl.ActiveTargetId);
            Assert.AreSame(mat, renderer.sharedMaterial);

            Object.Destroy(cube);
            Object.Destroy(mat);
        }

        [UnityTest]
        public IEnumerator VoiceOrbUi_ReflectsRealErrorAndIdleStates()
        {
            var go = new GameObject("VoiceOrbTest");
            var img = go.AddComponent<Image>();
            var lblGo = new GameObject("Label");
            lblGo.transform.SetParent(go.transform);
            var txt = lblGo.AddComponent<Text>();

            var orb = go.AddComponent<AiVoiceOrbUi>();
            orb.Bind(img, txt);
            Assert.AreEqual(VoiceOrbState.Idle, orb.CurrentState);

            orb.SetError("NO_MICROPHONE");
            yield return null;
            Assert.AreEqual(VoiceOrbState.Error, orb.CurrentState);
            StringAssert.Contains("NO_MICROPHONE", txt.text);

            Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator SceneObserver_LivePropertyMutation_UpdatesContextManager()
        {
            var go = new GameObject("TestEquipment");
            var observer = go.AddComponent<AiSceneObserverComponent>();
            yield return null;

            observer.SetObservedValue("power", "on");
            string scope = ContextManager.GetSceneScopeKey(go.scene);
            var cm = new ContextManager { ScopeKey = scope };
            XrContextSnapshot snap1 = cm.CaptureContext("s1", go.name, "check");
            StringAssert.Contains("on", Newtonsoft.Json.JsonConvert.SerializeObject(snap1.Properties));

            observer.SetObservedValue("power", "off");
            XrContextSnapshot snap2 = cm.CaptureContext("s1", go.name, "check");
            StringAssert.Contains("off", Newtonsoft.Json.JsonConvert.SerializeObject(snap2.Properties));

            Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator RuntimeWorkflowRunner_ExecutesSavedWorkflowAsset()
        {
            var asset = ScriptableObject.CreateInstance<WorkflowAsset>();
            var g = new WorkflowGraph { WorkflowName = "Runtime Asset" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            g.Nodes.Add(llm);
            asset.SaveGraph(g);

            var go = new GameObject("WorkflowRunnerGO");
            var runner = go.AddComponent<RuntimeWorkflowRunner>();
            runner.SetWorkflowAsset(asset);

            var task = runner.RunAsync("Verify runtime workflow");
            while (!task.IsCompleted) yield return null;

            Assert.IsTrue(task.Result.Succeeded, task.Result.ErrorMessage);
            Assert.IsFalse(string.IsNullOrWhiteSpace(task.Result.Answer));

            Object.Destroy(go);
            Object.Destroy(asset);
        }

        [UnityTest]
        public IEnumerator RuntimeWorkflowRunner_ExecutesFromNamedEventAndUnsubscribesOnDestroy()
        {
            var asset = ScriptableObject.CreateInstance<WorkflowAsset>();
            var graph = new WorkflowGraph { WorkflowName = "Event Trigger Runtime" };
            graph.Nodes.Add(new WorkflowNode { NodeType = "trigger", TriggerEventName = "xr.object.selected" });
            graph.Nodes.Add(new WorkflowNode { NodeType = "llm", ProviderMode = "mock", Model = "mock", Streaming = false });
            asset.SaveGraph(graph);
            var gameObject = new GameObject("EventWorkflowRunner");
            var runner = gameObject.AddComponent<RuntimeWorkflowRunner>();
            runner.SetWorkflowAsset(asset);
            var router = new EventTriggerRouter();
            runner.BindEventTriggerRouter(router);
            string answer = null; string error = null;
            runner.OnAnswer.AddListener(value => answer = value);
            runner.OnError.AddListener(value => error = value);

            Assert.AreEqual(1, router.Dispatch("XR.OBJECT.SELECTED", "event payload"));
            for (int frame = 0; frame < 300 && answer == null && error == null; frame++) yield return null;
            Assert.IsNull(error);
            Assert.IsNotNull(answer, "The named host event should execute the saved workflow.");
            StringAssert.Contains("event payload", answer);
            Assert.IsFalse(runner.IsRunning);
            Object.Destroy(gameObject);
            yield return null;
            Assert.AreEqual(0, router.Dispatch("xr.object.selected", "after-destroy"));
            Object.Destroy(asset);
        }
    }
}
