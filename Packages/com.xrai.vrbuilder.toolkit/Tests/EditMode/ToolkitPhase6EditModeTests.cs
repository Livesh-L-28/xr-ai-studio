using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Editor.MenuItems;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase6EditModeTests
    {
        private sealed class FaultingTtsProvider : ITextToSpeechProvider
        {
            public string ProviderName => "FaultingTts";
            public Task<VoiceResult> SynthesizeAsync(VoiceRequest request, CancellationToken cancellationToken)
                => Task.FromException<VoiceResult>(new InvalidOperationException("TTS offline"));
        }

        [SetUp]
        public void SetUp()
        {
            SessionMemoryStore.ResetAll();
            ToolkitDiagnosticRegistry.Reset();
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.TtsProvider = null;
        }

        [Test]
        public void SessionMemoryStore_EnforcesBoundedHistory_Isolation_AndClear()
        {
            SessionMemoryStore.AppendTurn("s1", "user", "turn1", maxHistoryTurns: 2);
            SessionMemoryStore.AppendTurn("s1", "assistant", "turn2", maxHistoryTurns: 2);
            SessionMemoryStore.AppendTurn("s1", "user", "turn3", maxHistoryTurns: 2);
            SessionMemoryStore.AppendTurn("s2", "user", "other", maxHistoryTurns: 2);

            IReadOnlyList<ConversationTurn> s1 = SessionMemoryStore.GetTurns("s1");
            Assert.AreEqual(2, s1.Count);
            Assert.AreEqual("turn2", s1[0].Content);
            Assert.AreEqual("turn3", s1[1].Content);
            Assert.AreEqual(1, SessionMemoryStore.GetTurns("s2").Count);

            SessionMemoryStore.ClearSession("s1");
            Assert.AreEqual(0, SessionMemoryStore.GetTurns("s1").Count);
            Assert.AreEqual(1, SessionMemoryStore.GetTurns("s2").Count);
        }

        [Test]
        public void DiagnosticRegistry_RedactsCredentialsAndTokens()
        {
            ToolkitDiagnosticRegistry.RecordEvent("Auth", "Header Authorization: Bearer abc.def.ghi failed with api_key=secret123");
            var events = ToolkitDiagnosticRegistry.GetEventsSnapshot();
            Assert.AreEqual(1, events.Count);
            Assert.IsFalse(events[0].Message.Contains("abc.def.ghi"));
            Assert.IsFalse(events[0].Message.Contains("secret123"));
            Assert.IsTrue(events[0].Message.Contains("[REDACTED]"));
        }

        [Test]
        public void SpeakAiResponseBehavior_HandlesMissingOrFaultingTtsWithoutCrashing()
        {
            AiSessionManager.BeginSession("p1", "sess-v");
            AiSessionManager.BeginRequest("sess-v", "st1", "r1", new XrContextSnapshot());
            var resp = new AiQueryResponse { RequestId = "r1", Status = AiRequestStatus.Succeeded, Answer = "Hello" };
            AiSessionManager.TryCommitResponse("sess-v", "r1", resp, AiResponseValidator.Validate(new AiQueryRequest { RequestId = "r1" }, resp));

            AiToolkitRuntimeRegistry.TtsProvider = new FaultingTtsProvider();
            var beh = new SpeakAiResponseBehavior("sess-v");
            IStageProcess proc = beh.GetActivatingProcess();
            proc.Start();
            while (proc.Update().MoveNext()) { }
            proc.End();

            Assert.AreEqual("XR AI Toolkit/Voice/Speak AI Response", new SpeakAiResponseMenuItem().DisplayedName);
        }
    }
}
