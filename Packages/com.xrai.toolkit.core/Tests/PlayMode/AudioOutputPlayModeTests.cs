using System.Collections;
using System.Net;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.PlayMode
{
    public sealed class AudioOutputPlayModeTests
    {
        [UnityTest]
        public IEnumerator RuntimeWorkflowRunner_PlaysTtsAudioOnBoundAudioSource_And_RejectsInvalidWav()
        {
            byte[] wav = WavUtility.EncodePcm16Wav(new float[1600], 1, 16000);
            using (var listener = new HttpListener())
            {
                int port = 18989;
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();
                _ = Task.Run(async () =>
                {
                    HttpListenerContext ctx = await listener.GetContextAsync();
                    ctx.Response.ContentType = "audio/wav";
                    await ctx.Response.OutputStream.WriteAsync(wav, 0, wav.Length);
                    ctx.Response.Close();
                });

                var speakerGo = new GameObject("BoundSpeaker_Test");
                var src = speakerGo.AddComponent<AudioSource>();
                var voiceOut = speakerGo.AddComponent<AiVoiceOutputComponent>();
                voiceOut.Bind(src);

                var orbGo = new GameObject("Orb");
                var orb = orbGo.AddComponent<AiVoiceOrbUi>();
                var orbLabelGo = new GameObject("OrbLabel");
                orbLabelGo.transform.SetParent(orbGo.transform);
                orb.Bind(orbGo.AddComponent<Image>(), orbLabelGo.AddComponent<Text>(), null, null, voiceOut);

                var asset = ScriptableObject.CreateInstance<WorkflowAsset>();
                var g = new WorkflowGraph { WorkflowName = "PlayMode Audio" };
                var txt = new WorkflowNode { NodeType = "text_input", SampleInputText = "Say hello" };
                var llm = new WorkflowNode { NodeType = "llm", ProviderMode = "mock", Model = "mock", Streaming = false };
                var tts = new WorkflowNode { NodeType = "text_to_speech", TtsEndpointUrl = $"http://127.0.0.1:{port}/tts" };
                var ao = new WorkflowNode { NodeType = "audio_output", AudioSourceObjectName = "BoundSpeaker_Test", AudioVolume = 0.6f, AudioAutoPlay = true };
                g.Nodes.AddRange(new[] { txt, llm, tts, ao });
                g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tts.NodeId, ToPortId = "text_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = tts.NodeId, FromPortId = "audio_out", ToNodeId = ao.NodeId, ToPortId = "audio_in" });
                asset.SaveGraph(g);

                var runnerGo = new GameObject("Runner");
                var runner = runnerGo.AddComponent<RuntimeWorkflowRunner>();
                runner.SetWorkflowAsset(asset);

                Task<WorkflowExecutionResult> task = runner.RunAsync();
                while (!task.IsCompleted) yield return null;

                Assert.IsTrue(task.Result.Succeeded, task.Result.ErrorMessage);
                Assert.IsNotNull(src.clip);
                Assert.AreEqual(0.6f, src.volume, 0.01f);

                // Cancellation / Stop
                voiceOut.Stop();
                Assert.IsFalse(src.isPlaying);

                // Invalid WAV rejection
                Assert.IsFalse(voiceOut.PlayWavBytes(new byte[] { 1, 2, 3 }));
                StringAssert.Contains("WAV", voiceOut.LastError);

                Object.Destroy(speakerGo);
                Object.Destroy(orbGo);
                Object.Destroy(runnerGo);
                Object.Destroy(asset);
            }
        }
    }
}
