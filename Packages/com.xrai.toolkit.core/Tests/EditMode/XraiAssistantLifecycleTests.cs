using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiAssistantLifecycleTests
    {
        private GameObject _object;
        private AiAssistantComponent _assistant;
        private IAiAssistantProvider _previousProvider;
        private IKnowledgeProvider _previousKnowledge;
        private IXrContextProvider _previousContext;
        private CaptureProvider _provider;
        private readonly List<string> _events = new List<string>();
        private string _session;

        [SetUp]
        public void SetUp()
        {
            _events.Clear();
            _previousProvider = XraiToolkitServices.Provider;
            _previousKnowledge = XraiToolkitServices.KnowledgeProvider;
            _previousContext = XraiToolkitServices.ContextProvider;
            XraiToolkitServices.ContextProvider = null;
            _provider = new CaptureProvider();
            XraiToolkitServices.Provider = _provider;
            _object = new GameObject("assistant lifecycle");
            _assistant = _object.AddComponent<AiAssistantComponent>();
            _object.AddComponent<AiKnowledgeAssistantComponent>();
            _session = _assistant.SessionId;
            _assistant.OnResponse.AddListener(text => _events.Add("response"));
            _assistant.OnCompleted.AddListener(() => _events.Add("completed"));
            _assistant.OnClarification.AddListener(text => _events.Add("clarification"));
            _assistant.OnCancelled.AddListener(() => _events.Add("cancelled"));
            _assistant.OnError.AddListener(text => _events.Add("error"));
        }

        [TearDown]
        public void TearDown()
        {
            if (_object != null) UnityEngine.Object.DestroyImmediate(_object);
            SessionMemoryStore.ClearSession(_session);
            XraiToolkitServices.Provider = _previousProvider;
            XraiToolkitServices.KnowledgeProvider = _previousKnowledge;
            XraiToolkitServices.ContextProvider = _previousContext;
        }

        [Test]
        public async Task CancelledRetrievalCompletesEvenWhenBackendIgnoresCancellation()
        {
            var knowledge = new DeferredKnowledge();
            XraiToolkitServices.KnowledgeProvider = knowledge;
            var task = _assistant.AskAsync("old");
            Assert.IsTrue(_assistant.IsBusy);
            _assistant.CancelActiveRequest();
            Assert.AreSame(task, await Task.WhenAny(task, Task.Delay(3000)), "Cancellation must not wait for retrieval backend");
            Assert.AreEqual(AiRequestStatus.Cancelled, (await task).Status);
            Assert.IsTrue(knowledge.Token.IsCancellationRequested);
            Assert.IsFalse(_assistant.IsBusy);
            CollectionAssert.AreEqual(new[] { "cancelled" }, _events);
            Assert.AreEqual(0, _provider.Calls);
            Assert.AreEqual(0, SessionMemoryStore.GetTurns(_session).Count);
            knowledge.Pending.TrySetResult(Evidence());
            await Task.Yield();
            Assert.AreEqual(0, _provider.Calls);
        }

        [Test]
        public async Task SupersededRetrievalCannotStartGenerationOrPublishLateEvents()
        {
            var knowledge = new DeferredKnowledge();
            XraiToolkitServices.KnowledgeProvider = knowledge;
            var stale = _assistant.AskAsync("old");
            var latest = await _assistant.AskAsync("new");
            Assert.AreEqual(AiRequestStatus.Succeeded, latest.Status);
            Assert.AreEqual(AiRequestStatus.Cancelled, (await stale).Status);
            knowledge.Pending.TrySetResult(Evidence());
            await Task.Yield();
            Assert.AreEqual(1, _provider.Calls);
            Assert.AreEqual("new", _provider.LastQuestion);
            CollectionAssert.AreEqual(new[] { "response", "completed" }, _events);
            StringAssert.Contains("new", _assistant.LastAnswer);
            Assert.IsFalse(_assistant.IsBusy);
            Assert.AreEqual(2, SessionMemoryStore.GetTurns(_session).Count);
        }

        [Test]
        public async Task OlderCancellationCannotClearNewerRetrievalBusyState()
        {
            var knowledge = new DeferredKnowledge();
            XraiToolkitServices.KnowledgeProvider = knowledge;
            var old = _assistant.AskAsync("old");
            var latest = _assistant.AskAsync("new-pending");
            Assert.AreEqual(AiRequestStatus.Cancelled, (await old).Status);
            Assert.IsTrue(_assistant.IsBusy);
            knowledge.Pending.TrySetResult(Evidence());
            await Task.Yield();
            Assert.IsTrue(_assistant.IsBusy);
            Assert.IsEmpty(_events);
            knowledge.NewPending.SetResult(Evidence());
            Assert.AreEqual(AiRequestStatus.Succeeded, (await latest).Status);
            Assert.IsFalse(_assistant.IsBusy);
            Assert.AreEqual(1, _provider.Calls);
        }

        [Test]
        public async Task CancelledGenerationCannotPublishAnIgnoredCancellationResponse()
        {
            _provider.Deferred = new TaskCompletionSource<AiQueryResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = _assistant.AskAsync("generation", null);
            _assistant.CancelActiveRequest();
            Assert.AreSame(request, await Task.WhenAny(request, Task.Delay(3000)));
            Assert.AreEqual(AiRequestStatus.Cancelled, (await request).Status);
            var oldProviderTask = _provider.Deferred;
            var oldProviderRequest = _provider.LastRequest;
            _provider.Deferred = null;
            var latest = _assistant.AskAsync("recovered", null);
            Assert.AreSame(latest, await Task.WhenAny(latest, Task.Delay(3000)), "Cancelled backend must release executor concurrency slot");
            Assert.AreEqual(AiRequestStatus.Succeeded, (await latest).Status);
            oldProviderTask.SetResult(await new MockAiAssistantProvider().QueryAsync(oldProviderRequest, CancellationToken.None));
            await Task.Yield();
            Assert.IsFalse(_assistant.IsBusy);
            StringAssert.Contains("recovered", _assistant.LastAnswer);
            CollectionAssert.AreEqual(new[] { "cancelled", "response", "completed" }, _events);
            Assert.AreEqual(3, SessionMemoryStore.GetTurns(_session).Count);
        }

        [Test]
        public async Task RetrievalFailureIsRedactedAndRequestCanRecover()
        {
            var knowledge = new DeferredKnowledge();
            XraiToolkitServices.KnowledgeProvider = knowledge;
            var task = _assistant.AskAsync("old");
            knowledge.Pending.SetException(new InvalidOperationException("secret-provider-token"));
            var failed = await task;
            Assert.AreEqual(AiRequestStatus.Failed, failed.Status);
            StringAssert.DoesNotContain("secret", _assistant.LastError);
            Assert.IsFalse(_assistant.IsBusy);
            Assert.AreEqual(AiRequestStatus.Succeeded, (await _assistant.AskAsync("new")).Status);
            CollectionAssert.AreEqual(new[] { "error", "response", "completed" }, _events);
        }

        [Test]
        public async Task ContextConstructionFailureClearsBusyAndReportsSafeFailure()
        {
            XraiToolkitServices.ContextProvider = new FailingContext();
            var result = await _assistant.AskAsync("question", null);
            Assert.AreEqual(AiRequestStatus.Failed, result.Status);
            Assert.IsFalse(_assistant.IsBusy);
            Assert.AreEqual(0, _provider.Calls);
            StringAssert.DoesNotContain("private", _assistant.LastError);
            CollectionAssert.AreEqual(new[] { "error" }, _events);
        }

        private static KnowledgeRetrievalResult Evidence() => new KnowledgeRetrievalResult {
            Status = KnowledgeRetrievalStatus.Succeeded,
            Evidence = new List<KnowledgeEvidence> { new KnowledgeEvidence { DocumentId = "manual", ChunkId = "one", Content = "Copper wiring is insulated." } }
        };

        private sealed class DeferredKnowledge : IKnowledgeProvider
        {
            public readonly TaskCompletionSource<KnowledgeRetrievalResult> Pending = new TaskCompletionSource<KnowledgeRetrievalResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<KnowledgeRetrievalResult> NewPending = new TaskCompletionSource<KnowledgeRetrievalResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            public CancellationToken Token;
            public string ProviderName => "Explicit lifecycle test double";
            public bool SupportsDirectRetrieval => true;
            public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken ct)
            {
                if (query.QueryText == "new-pending") return NewPending.Task;
                if (query.QueryText != "old") return Task.FromResult(Evidence());
                Token = ct;
                return Pending.Task;
            }
        }

        private sealed class CaptureProvider : IAiAssistantProvider
        {
            public int Calls;
            public string LastQuestion;
            public AiQueryRequest LastRequest;
            public TaskCompletionSource<AiQueryResponse> Deferred;
            public string ProviderName => "Explicit lifecycle test double";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken ct)
            {
                Calls++;
                LastQuestion = request.Question;
                LastRequest = request;
                if (Deferred != null) return Deferred.Task;
                return new MockAiAssistantProvider().QueryAsync(request, ct);
            }
        }

        private sealed class FailingContext : IXrContextProvider
        {
            public XrContextSnapshot CaptureContext(string session, string process, string step)
                => throw new InvalidOperationException("private-context-payload");
        }
    }
}
