using System;
using System.Collections;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Configuration;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    /// <summary>
    /// Orchestrates grounded guidance: optional direct retrieval via <see cref="IKnowledgeProvider"/>,
    /// context-aware query via <see cref="IAiAssistantProvider"/>, and citation validation via <see cref="KnowledgeCitationValidator"/>.
    /// </summary>
    [DataContract(IsReference = true)]
    public class RequestGroundedGuidanceBehavior : Behavior<RequestGroundedGuidanceBehavior.EntityData>
    {
        [DisplayName("Request Grounded Guidance")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember]
            [DisplayName("Question")]
            public string Question { get; set; } = string.Empty;

            [DataMember]
            [DisplayName("Session ID")]
            public string SessionId { get; set; } = "default";

            [DataMember]
            [DisplayName("Knowledge Base ID")]
            public string KnowledgeBaseId { get; set; } = string.Empty;

            [DataMember]
            [DisplayName("Top K")]
            public int TopK { get; set; } = 4;

            [DataMember]
            [DisplayName("Timeout (Seconds)")]
            public float TimeoutSeconds { get; set; } = 30f;

            public Metadata Metadata { get; set; }

            [IgnoreDataMember]
            public string Name => string.IsNullOrWhiteSpace(Question)
                ? "Request Grounded Guidance"
                : $"Grounded Guidance: {(Question.Length > 28 ? Question.Substring(0, 28) + "..." : Question)}";
        }

        [JsonConstructor, Preserve]
        public RequestGroundedGuidanceBehavior() : this(string.Empty)
        {
        }

        public RequestGroundedGuidanceBehavior(string question, string sessionId = "default", string knowledgeBaseId = "", int topK = 4, float timeoutSeconds = 30f)
        {
            Data.Question = question ?? string.Empty;
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.KnowledgeBaseId = knowledgeBaseId ?? string.Empty;
            Data.TopK = topK > 0 ? topK : 4;
            Data.TimeoutSeconds = timeoutSeconds > 0f ? timeoutSeconds : 30f;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            private CancellationTokenSource _cts;
            private Task<(AiQueryRequest req, KnowledgeRetrievalResult retrieval, AiQueryResponse resp)> _pipelineTask;
            private string _sessionId;
            private string _requestId;
            private bool _completedNormally;

            public ActivatingProcess(EntityData data, IEntity outer) : base(data, outer)
            {
            }

            public override void Start()
            {
                _completedNormally = false;
                _cts = new CancellationTokenSource();
                if (Data.TimeoutSeconds > 0f)
                {
                    _cts.CancelAfter(TimeSpan.FromSeconds(Data.TimeoutSeconds));
                }

                string processId = RuntimeConfigurator.Exists && RuntimeConfigurator.Configuration != null
                    ? RuntimeConfigurator.Configuration.GetType().Name
                    : "vrbuilder_process";
                string stepId = Outer?.LifeCycle?.Stage.ToString() ?? "step";

                AiSessionContext session = AiSessionManager.BeginSession(processId, Data.SessionId);
                _sessionId = session.SessionId;

                XrContextSnapshot snapshot = AiToolkitRuntimeRegistry.ContextProvider != null
                    ? AiToolkitRuntimeRegistry.ContextProvider.CaptureContext(_sessionId, processId, stepId)
                    : new XrContextSnapshot
                    {
                        SessionId = _sessionId,
                        ProcessId = processId,
                        StepId = stepId,
                        KnowledgeBaseId = Data.KnowledgeBaseId
                    };

                var priorTurns = SessionMemoryStore.GetTurns(_sessionId);
                if (priorTurns.Count > 0 && snapshot.Properties != null)
                {
                    snapshot.Properties["conversation_history"] = JsonConvert.SerializeObject(priorTurns);
                }

                var request = new AiQueryRequest
                {
                    SessionId = _sessionId,
                    ProcessId = processId,
                    StepId = stepId,
                    KnowledgeBaseId = Data.KnowledgeBaseId,
                    Question = Data.Question ?? string.Empty,
                    Context = snapshot
                };
                _requestId = request.RequestId;
                SessionMemoryStore.AppendTurn(_sessionId, "user", request.Question);
                AiSessionManager.BeginRequest(_sessionId, stepId, _requestId, snapshot);

                _pipelineTask = ExecutePipelineAsync(request, _cts.Token);
            }

            private async Task<(AiQueryRequest req, KnowledgeRetrievalResult retrieval, AiQueryResponse resp)> ExecutePipelineAsync(AiQueryRequest request, CancellationToken ct)
            {
                KnowledgeRetrievalResult retrieval = null;
                IKnowledgeProvider kp = AiToolkitRuntimeRegistry.KnowledgeProvider;
                if (kp != null && kp.SupportsDirectRetrieval)
                {
                    var kq = new KnowledgeQuery
                    {
                        KnowledgeBaseId = Data.KnowledgeBaseId,
                        QueryText = request.Question,
                        TopK = Data.TopK
                    };
                    retrieval = await kp.RetrieveAsync(kq, ct);
                    if (retrieval != null && retrieval.Evidence != null && retrieval.Evidence.Count > 0 && request.Context != null)
                    {
                        request.Context.Properties["retrieved_chunk_ids"] = string.Join(",", retrieval.Evidence.Select(e => e.ChunkId));
                    }
                }
                else
                {
                    retrieval = new KnowledgeRetrievalResult
                    {
                        QueryId = request.RequestId,
                        Supported = false,
                        Status = KnowledgeRetrievalStatus.Unsupported
                    };
                }

                IAiAssistantProvider provider = AiToolkitRuntimeRegistry.Provider;
                if (provider == null)
                {
                    return (request, retrieval, new AiQueryResponse
                    {
                        ContractVersion = request.ContractVersion,
                        RequestId = request.RequestId,
                        SessionId = request.SessionId,
                        ContextId = request.Context?.ContextId,
                        Status = AiRequestStatus.Failed,
                        ResponseOrigin = "toolkit_runtime",
                        Error = new AiError { Code = "NO_PROVIDER_CONFIGURED", Message = "No IAiAssistantProvider configured." }
                    });
                }

                AiQueryResponse resp = await provider.QueryAsync(request, ct);
                return (request, retrieval, resp);
            }

            public override IEnumerator Update()
            {
                while (_pipelineTask != null && !_pipelineTask.IsCompleted)
                {
                    yield return null;
                }

                if (_pipelineTask != null && !_pipelineTask.IsFaulted && !_pipelineTask.IsCanceled && !(_cts?.IsCancellationRequested ?? false))
                {
                    (AiQueryRequest req, KnowledgeRetrievalResult retrieval, AiQueryResponse resp) = _pipelineTask.Result;
                    bool transportOk = resp != null && (resp.Status == AiRequestStatus.Succeeded || resp.Status == AiRequestStatus.ClarificationRequired);
                    ValidationOutcome val = AiResponseValidator.Validate(req, resp, isTransportSuccess: transportOk);
                    if (!val.IsValid && transportOk)
                    {
                        resp.Status = AiRequestStatus.ValidationFailed;
                        resp.Error = new AiError
                        {
                            Code = "VALIDATION_FAILED",
                            Message = string.Join(" ", val.Issues),
                            IsRetryable = false
                        };
                    }
                    CitationValidationReport citReport = KnowledgeCitationValidator.Validate(resp, retrieval);
                    if (AiSessionManager.TryCommitResponse(_sessionId, _requestId, resp, val) &&
                        resp != null &&
                        (resp.Status == AiRequestStatus.Succeeded || resp.Status == AiRequestStatus.ClarificationRequired))
                    {
                        string assistantText = !string.IsNullOrWhiteSpace(resp.Answer) ? resp.Answer : resp.ClarificationQuestion;
                        SessionMemoryStore.AppendTurn(_sessionId, "assistant", assistantText);
                    }
                    AiSessionManager.CommitKnowledgeAndCitations(_sessionId, retrieval, citReport);
                    _completedNormally = true;
                }
                else
                {
                    AiSessionManager.MarkCancelled(_sessionId, _requestId);
                }
            }

            public override void End()
            {
                if (!_completedNormally)
                {
                    _cts?.Cancel();
                    AiSessionManager.MarkCancelled(_sessionId, _requestId);
                }
                _cts?.Dispose();
                _cts = null;
            }

            public override void FastForward()
            {
                if (!_completedNormally)
                {
                    _cts?.Cancel();
                    AiSessionManager.MarkCancelled(_sessionId, _requestId);
                }
            }
        }

        public override IStageProcess GetActivatingProcess()
        {
            return new ActivatingProcess(Data, this);
        }
    }
}
