using System;
using System.Collections;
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
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    /// <summary>
    /// VR Builder behavior that sends an asynchronous, non-blocking AI query through the
    /// configured <see cref="IAiAssistantProvider"/> and records the validated result in <see cref="AiSessionManager"/>.
    /// </summary>
    [DataContract(IsReference = true)]
    public class AskAiAssistantBehavior : Behavior<AskAiAssistantBehavior.EntityData>
    {
        [DisplayName("Ask AI Assistant")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember]
            [DisplayName("Question")]
            [DisplayTooltip("Prompt or question sent to the AI assistant provider.")]
            public string Question { get; set; } = string.Empty;

            [DataMember]
            [DisplayName("Session ID")]
            [DisplayTooltip("Session identifier used to correlate the response for transition conditions.")]
            public string SessionId { get; set; } = "default";

            [DataMember]
            [DisplayName("Knowledge Base ID")]
            [DisplayTooltip("Optional knowledge base or profile identifier.")]
            public string KnowledgeBaseId { get; set; } = string.Empty;

            [DataMember]
            [DisplayName("Language")]
            [DisplayTooltip("ISO language code for the AI request.")]
            public string Language { get; set; } = "en";

            [DataMember]
            [DisplayName("Timeout (Seconds)")]
            [DisplayTooltip("Maximum time to wait for the AI request before cancelling.")]
            public float TimeoutSeconds { get; set; } = 30f;

            [DataMember]
            [DisplayName("Wait For Response")]
            [DisplayTooltip("If true, the behavior waits until the AI request finishes or fails before completing activation.")]
            public bool WaitForResponse { get; set; } = true;

            public Metadata Metadata { get; set; }

            [IgnoreDataMember]
            public string Name => string.IsNullOrWhiteSpace(Question)
                ? "Ask AI Assistant"
                : $"Ask AI: {(Question.Length > 32 ? Question.Substring(0, 32) + "..." : Question)}";
        }

        [JsonConstructor, Preserve]
        public AskAiAssistantBehavior() : this(string.Empty)
        {
        }

        public AskAiAssistantBehavior(string question, string sessionId = "default", string knowledgeBaseId = "", string language = "en", float timeoutSeconds = 30f, bool waitForResponse = true)
        {
            Data.Question = question ?? string.Empty;
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.KnowledgeBaseId = knowledgeBaseId ?? string.Empty;
            Data.Language = string.IsNullOrWhiteSpace(language) ? "en" : language;
            Data.TimeoutSeconds = timeoutSeconds > 0f ? timeoutSeconds : 30f;
            Data.WaitForResponse = waitForResponse;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            private CancellationTokenSource _cts;
            private Task<AiQueryResponse> _queryTask;
            private AiQueryRequest _request;
            private string _sessionId;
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

                _request = new AiQueryRequest
                {
                    SessionId = _sessionId,
                    ProcessId = processId,
                    StepId = stepId,
                    KnowledgeBaseId = Data.KnowledgeBaseId,
                    Language = string.IsNullOrWhiteSpace(Data.Language) ? "en" : Data.Language,
                    Question = Data.Question ?? string.Empty,
                    Context = snapshot
                };

                SessionMemoryStore.AppendTurn(_sessionId, "user", _request.Question);
                AiSessionManager.BeginRequest(_sessionId, stepId, _request.RequestId, snapshot);
                ToolkitDiagnosticRegistry.RecordEvent(nameof(AskAiAssistantBehavior), $"Started request {_request.RequestId}");

                IAiAssistantProvider provider = AiToolkitRuntimeRegistry.Provider;
                if (provider == null)
                {
                    var noProviderResp = new AiQueryResponse
                    {
                        ContractVersion = _request.ContractVersion,
                        RequestId = _request.RequestId,
                        SessionId = _sessionId,
                        ContextId = snapshot?.ContextId,
                        Status = AiRequestStatus.Failed,
                        ResponseOrigin = "toolkit_runtime",
                        VerificationStatus = "unverified",
                        BackendVerified = false,
                        Error = new AiError
                        {
                            Code = "NO_PROVIDER_CONFIGURED",
                            Message = "No IAiAssistantProvider is registered in AiToolkitRuntimeRegistry.",
                            IsRetryable = false
                        }
                    };
                    _queryTask = Task.FromResult(noProviderResp);
                    return;
                }

                _queryTask = provider.QueryAsync(_request, _cts.Token);
            }

            public override IEnumerator Update()
            {
                if (_queryTask == null)
                {
                    yield break;
                }

                if (Data.WaitForResponse)
                {
                    while (!_queryTask.IsCompleted)
                    {
                        yield return null;
                    }
                }
                else if (!_queryTask.IsCompleted)
                {
                    yield break;
                }

                CommitTaskResult();
                _completedNormally = true;
            }

            public override void End()
            {
                if (!_completedNormally)
                {
                    if (_cts != null && !_cts.IsCancellationRequested)
                    {
                        _cts.Cancel();
                    }
                    if (_request != null)
                    {
                        AiSessionManager.MarkCancelled(_sessionId, _request.RequestId);
                    }
                }
                else if (_queryTask != null && _queryTask.IsCompleted)
                {
                    // Preserve successfully received response for transition conditions.
                }

                _cts?.Dispose();
                _cts = null;
            }

            public override void FastForward()
            {
                if (!_completedNormally && _cts != null && !_cts.IsCancellationRequested)
                {
                    _cts.Cancel();
                    if (_request != null)
                    {
                        AiSessionManager.MarkCancelled(_sessionId, _request.RequestId);
                    }
                }
            }

            private void CommitTaskResult()
            {
                if (_cts != null && _cts.IsCancellationRequested && (_queryTask.IsCanceled || !_queryTask.IsCompletedSuccessfully))
                {
                    AiSessionManager.MarkCancelled(_sessionId, _request.RequestId);
                    return;
                }

                if (_queryTask.IsFaulted)
                {
                    var faultResp = new AiQueryResponse
                    {
                        ContractVersion = _request.ContractVersion,
                        RequestId = _request.RequestId,
                        SessionId = _sessionId,
                        ContextId = _request.Context?.ContextId,
                        Status = AiRequestStatus.Failed,
                        ResponseOrigin = "provider_exception",
                        VerificationStatus = "unverified",
                        BackendVerified = false,
                        Error = new AiError
                        {
                            Code = "PROVIDER_EXCEPTION",
                            Message = _queryTask.Exception?.GetBaseException().Message ?? "Provider threw an exception.",
                            IsRetryable = false
                        }
                    };
                    ValidationOutcome faultVal = AiResponseValidator.Validate(_request, faultResp, isTransportSuccess: false);
                    AiSessionManager.TryCommitResponse(_sessionId, _request.RequestId, faultResp, faultVal);
                    return;
                }

                AiQueryResponse resp = _queryTask.Result;
                bool transportOk = resp != null && (resp.Status == AiRequestStatus.Succeeded || resp.Status == AiRequestStatus.ClarificationRequired);
                ValidationOutcome validation = AiResponseValidator.Validate(_request, resp, isTransportSuccess: transportOk);
                if (!validation.IsValid && transportOk)
                {
                    resp.Status = AiRequestStatus.ValidationFailed;
                    resp.Error = new AiError
                    {
                        Code = "VALIDATION_FAILED",
                        Message = string.Join(" ", validation.Issues),
                        IsRetryable = false
                    };
                }

                if (AiSessionManager.TryCommitResponse(_sessionId, _request.RequestId, resp, validation) &&
                    resp != null &&
                    (resp.Status == AiRequestStatus.Succeeded || resp.Status == AiRequestStatus.ClarificationRequired))
                {
                    string assistantText = !string.IsNullOrWhiteSpace(resp.Answer) ? resp.Answer : resp.ClarificationQuestion;
                    SessionMemoryStore.AppendTurn(_sessionId, "assistant", assistantText);
                }
            }
        }

        public override IStageProcess GetActivatingProcess()
        {
            return new ActivatingProcess(Data, this);
        }
    }
}
