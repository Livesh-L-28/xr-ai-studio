using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;

namespace XRAI.Toolkit.Core.Tests.PlayMode
{
    public sealed class XraiAssistantDestructionPlayModeTests
    {
        [UnityTest]
        public IEnumerator DestroyedComponentCannotPublishRetrievalCallbacks()
        {
            var previousKnowledge = XraiToolkitServices.KnowledgeProvider;
            var previousProvider = XraiToolkitServices.Provider;
            var provider = new CaptureProvider();
            var knowledge = new DeferredKnowledge();
            var callbacks = new List<string>();
            var gameObject = new GameObject("active assistant destruction");
            var assistant = gameObject.AddComponent<AiAssistantComponent>();
            gameObject.AddComponent<AiKnowledgeAssistantComponent>();
            string session = assistant.SessionId;
            XraiToolkitServices.Provider = provider;
            XraiToolkitServices.KnowledgeProvider = knowledge;
            assistant.OnResponse.AddListener(_ => callbacks.Add("response"));
            assistant.OnCompleted.AddListener(() => callbacks.Add("completed"));
            assistant.OnCancelled.AddListener(() => callbacks.Add("cancelled"));
            assistant.OnClarification.AddListener(_ => callbacks.Add("clarification"));
            assistant.OnError.AddListener(_ => callbacks.Add("error"));
            try
            {
                // Real player activation is required for Unity to deliver runtime OnDestroy.
                yield return null;
                var request = assistant.AskAsync("pending retrieval");
                Assert.IsTrue(assistant.IsBusy);
                Object.Destroy(gameObject);
                yield return null;
                float deadline = Time.realtimeSinceStartup + 3f;
                while (!request.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(request.IsCompleted, "OnDestroy must cancel without waiting for the uncooperative retrieval backend");
                Assert.IsFalse(request.IsFaulted);
                Assert.AreEqual(AiRequestStatus.Cancelled, request.Result.Status);
                Assert.IsTrue(knowledge.Token.IsCancellationRequested);
                knowledge.Pending.TrySetResult(new KnowledgeRetrievalResult {
                    Status = KnowledgeRetrievalStatus.Succeeded,
                    Evidence = new List<KnowledgeEvidence> { new KnowledgeEvidence { DocumentId = "manual", ChunkId = "one", Content = "copper wiring" } }
                });
                yield return null;
                yield return null;
                Assert.AreEqual(0, provider.Calls);
                Assert.IsEmpty(callbacks, "Destroyed assistants must never publish completion, cancellation or error events");
                Assert.AreEqual(0, SessionMemoryStore.GetTurns(session).Count);
            }
            finally
            {
                if (gameObject != null) Object.Destroy(gameObject);
                SessionMemoryStore.ClearSession(session);
                XraiToolkitServices.KnowledgeProvider = previousKnowledge;
                XraiToolkitServices.Provider = previousProvider;
            }
        }

        private sealed class DeferredKnowledge : IKnowledgeProvider
        {
            public readonly TaskCompletionSource<KnowledgeRetrievalResult> Pending = new TaskCompletionSource<KnowledgeRetrievalResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            public CancellationToken Token;
            public string ProviderName => "Explicit destruction test double";
            public bool SupportsDirectRetrieval => true;
            public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken token)
            {
                Token = token;
                return Pending.Task;
            }
        }

        private sealed class CaptureProvider : IAiAssistantProvider
        {
            public int Calls;
            public string ProviderName => "Explicit destruction test double";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken token)
            {
                Calls++;
                return Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Failed });
            }
        }
    }
}
