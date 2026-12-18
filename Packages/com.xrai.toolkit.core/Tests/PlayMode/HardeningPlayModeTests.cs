using System.Collections;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Core.Tests.PlayMode
{
    public sealed class HardeningPlayModeTests
    {
        [UnityTest]
        public IEnumerator VoicePipeline_PreservesTextAnswerWhenTtsUnconfigured()
        {
            byte[] wav = WavUtility.EncodePcm16Wav(new[] { 0.1f, -0.1f }, 1, 16000);
            using (var listener = new HttpListener())
            {
                int port = 18977;
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();
                _ = Task.Run(async () =>
                {
                    HttpListenerContext ctx = await listener.GetContextAsync();
                    byte[] buf = Encoding.UTF8.GetBytes("{\"text\":\"Check power status\"}");
                    ctx.Response.ContentType = "application/json";
                    await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length);
                    ctx.Response.Close();
                });

                var go = new GameObject("VoicePipeTest");
                var ai = go.AddComponent<AiAssistantComponent>();
                ai.ConfigureProvider(LlmProviderKind.Mock);
                var pipe = go.AddComponent<VoicePipelineController>();
                pipe.Bind(null, ai, null, $"http://127.0.0.1:{port}/stt");

                Task<bool> task = pipe.ProcessWavTurnAsync(wav);
                while (!task.IsCompleted) yield return null;

                Assert.IsTrue(task.Result);
                Assert.IsFalse(string.IsNullOrWhiteSpace(pipe.LastTextAnswer));
                Assert.AreEqual(VoicePipelineState.Idle, pipe.State);

                Object.Destroy(go);
            }
        }

        [UnityTest]
        public IEnumerator AutoBindUnambiguous_RejectsAmbiguousSceneObservers()
        {
            var aiGo = new GameObject("Assistant");
            var ai = aiGo.AddComponent<AiAssistantComponent>();

            var obs1 = new GameObject("Obs1");
            obs1.AddComponent<AiSceneObserverComponent>();
            yield return null;

            Assert.IsTrue(ai.AutoBindUnambiguous(out string okReport), okReport);

            var obs2 = new GameObject("Obs2");
            obs2.AddComponent<AiSceneObserverComponent>();
            yield return null;

            Assert.IsFalse(ai.AutoBindUnambiguous(out string ambReport));
            StringAssert.Contains("Ambiguous", ambReport);

            Object.Destroy(aiGo);
            Object.Destroy(obs1);
            Object.Destroy(obs2);
        }
    }
}
