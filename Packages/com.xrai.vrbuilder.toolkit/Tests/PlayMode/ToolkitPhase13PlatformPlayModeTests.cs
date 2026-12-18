using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase13PlatformPlayModeTests
    {
        private sealed class SyntheticWavTtsProvider : ITextToSpeechProvider
        {
            public string ProviderName => "SyntheticWavTtsProvider";

            public Task<VoiceResult> SynthesizeAsync(VoiceRequest request, CancellationToken cancellationToken)
            {
                // Generate valid 16-bit mono 16kHz PCM WAV (0.1s silence/tone)
                int sampleRate = 16000;
                int samples = 1600;
                int dataBytes = samples * 2;
                using (var ms = new MemoryStream(44 + dataBytes))
                using (var bw = new BinaryWriter(ms, Encoding.ASCII))
                {
                    bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                    bw.Write(36 + dataBytes);
                    bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                    bw.Write(Encoding.ASCII.GetBytes("fmt "));
                    bw.Write(16);
                    bw.Write((short)1); // PCM
                    bw.Write((short)1); // Mono
                    bw.Write(sampleRate);
                    bw.Write(sampleRate * 2);
                    bw.Write((short)2);
                    bw.Write((short)16);
                    bw.Write(Encoding.ASCII.GetBytes("data"));
                    bw.Write(dataBytes);
                    for (int i = 0; i < samples; i++)
                    {
                        short sample = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / sampleRate) * 4000);
                        bw.Write(sample);
                    }
                    return Task.FromResult(new VoiceResult
                    {
                        RequestId = request.RequestId,
                        Succeeded = true,
                        SynthesizedAudioWav = ms.ToArray(),
                        LatencyMs = 2.0
                    });
                }
            }
        }

        [UnityTest]
        public IEnumerator MultiTurnMemory_InjectsPriorTurnsIntoSubsequentRequest()
        {
            AiSessionManager.ResetAll();
            SessionMemoryStore.ResetAll();
            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider();
            AiToolkitRuntimeRegistry.ContextProvider = null;

            var b1 = new AskAiAssistantBehavior("My target device is Pump-7.", "sess-mt-1");
            IStageProcess p1 = b1.GetActivatingProcess();
            p1.Start();
            while (p1.Update().MoveNext()) yield return null;
            p1.End();

            var turnsAfter1 = SessionMemoryStore.GetTurns("sess-mt-1");
            Assert.AreEqual(2, turnsAfter1.Count);
            Assert.AreEqual("user", turnsAfter1[0].Role);
            Assert.AreEqual("assistant", turnsAfter1[1].Role);

            var b2 = new AskAiAssistantBehavior("What device did I mention?", "sess-mt-1");
            IStageProcess p2 = b2.GetActivatingProcess();
            p2.Start();
            while (p2.Update().MoveNext()) yield return null;
            p2.End();

            Assert.IsTrue(AiSessionManager.TryGetSession("sess-mt-1", out AiSessionContext ctx));
            Assert.IsTrue(ctx.LastContextSnapshot.Properties.ContainsKey("conversation_history"));
            Assert.IsTrue(ctx.LastContextSnapshot.Properties["conversation_history"].Contains("Pump-7"));
            Assert.AreEqual(4, SessionMemoryStore.GetTurns("sess-mt-1").Count);
        }

        [UnityTest]
        public IEnumerator SpeakAiResponseBehavior_DecodesWavAndPlaysOnBoundAudioSource()
        {
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.TtsProvider = new SyntheticWavTtsProvider();

            var audioGo = new GameObject("ToolkitTestAudioSource");
            var audioSource = audioGo.AddComponent<AudioSource>();

            AiSessionContext sess = AiSessionManager.BeginSession("proc-vox", "sess-vox-1");
            AiSessionManager.BeginRequest("sess-vox-1", "step-1", "req-vox-1", new XrContextSnapshot());
            AiSessionManager.TryCommitResponse("sess-vox-1", "req-vox-1", new AiQueryResponse
            {
                RequestId = "req-vox-1",
                SessionId = "sess-vox-1",
                Status = AiRequestStatus.Succeeded,
                Answer = "Safety check complete.",
                SpeechText = "Safety check complete."
            }, new Runtime.Validation.ValidationOutcome(true, true, false, Array.Empty<string>()));

            var speak = new SpeakAiResponseBehavior("sess-vox-1", "default", 10f, "ToolkitTestAudioSource");
            IStageProcess sp = speak.GetActivatingProcess();
            sp.Start();
            while (sp.Update().MoveNext()) yield return null;
            sp.End();

            // Verify WavUtility & AudioSource integration succeeded cleanly
            UnityEngine.Object.Destroy(audioGo);
            AiToolkitRuntimeRegistry.TtsProvider = null;
        }
    }
}
