using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiVoiceSessionTests
    {
        [Test]
        public void PushToTalkAndLifecycleEvents_TransitionProperly()
        {
            var ctrl = new VoiceSessionController { LanguageCode = "hi-IN" };
            string startedLang = null;
            int stopped = 0;
            VoiceSessionState lastState = VoiceSessionState.Idle;

            ctrl.ListeningStarted += lang => startedLang = lang;
            ctrl.ListeningStopped += () => stopped++;
            ctrl.StateChanged += s => lastState = s;

            ctrl.BeginPushToTalk();
            Assert.AreEqual(VoiceSessionState.Listening, ctrl.State);
            Assert.AreEqual("hi-IN", startedLang);

            ctrl.EndPushToTalk();
            Assert.AreEqual(1, stopped);
            Assert.AreEqual(VoiceSessionState.Transcribing, lastState);

            ctrl.CompleteSpeaking();
            Assert.AreEqual(VoiceSessionState.Idle, ctrl.State);
        }

        [Test]
        public void StreamingTranscriptChunks_AccumulateAndEmitEvents()
        {
            var ctrl = new VoiceSessionController();
            string lastChunk = null;
            ctrl.StreamingTranscriptChunk += c => lastChunk = c;

            ctrl.PushStreamingChunk("check");
            ctrl.PushStreamingChunk("valve");
            Assert.AreEqual("valve", lastChunk);
            Assert.AreEqual("check valve", ctrl.LastPartialTranscript);
        }

        [Test]
        public void SpatialAudioBlend_AppliesClampedValueToAudioSource()
        {
            var go = new GameObject("SpatialVoiceTest");
            try
            {
                var src = go.AddComponent<AudioSource>();
                var ctrl = new VoiceSessionController { SpatialBlend = 1.5f };
                ctrl.ApplySpatialSettings(src);
                Assert.AreEqual(1.0f, src.spatialBlend, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void VoiceSession_DefaultLanguageIsEnglish()
        {
            var ctrl = new VoiceSessionController();
            Assert.AreEqual("en-US", ctrl.LanguageCode);
            Assert.AreEqual(0.0f, ctrl.SpatialBlend);
        }
    }
}
