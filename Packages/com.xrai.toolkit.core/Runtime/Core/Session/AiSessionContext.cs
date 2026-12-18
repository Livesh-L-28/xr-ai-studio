using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.Runtime.Session
{
    public sealed class AiSessionContext
    {
        public string SessionId { get; }
        public string ProcessId { get; }
        public string ScopeKey { get; internal set; }
        public string ActiveStepId { get; internal set; }
        public string ActiveRequestId { get; internal set; }
        public XrContextSnapshot LastContextSnapshot { get; internal set; }
        public AiRequestStatus LastStatus { get; internal set; } = AiRequestStatus.Pending;
        public AiQueryResponse LastResponse { get; internal set; }
        public ValidationOutcome LastValidation { get; internal set; }
        public KnowledgeRetrievalResult LastKnowledgeResult { get; internal set; }
        public CitationValidationReport LastCitationValidation { get; internal set; }
        public ActionValidationResult LastActionValidation { get; internal set; }
        public SopPreconditionResult LastSopResult { get; internal set; }
        public EvaluationResult LastEvaluationResult { get; internal set; }

        public AiSessionContext(string sessionId, string processId)
        {
            SessionId = sessionId;
            ProcessId = processId;
        }
    }

    /// <summary>
    /// Manages isolated per-process AI sessions, request correlation, stale-response rejection,
    /// and automatic cleanup on domain reload and scene unload.
    /// </summary>
    public static class AiSessionManager
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, AiSessionContext> Sessions = new Dictionary<string, AiSessionContext>(StringComparer.Ordinal);
        private static bool _sceneHookRegistered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnDomainReload()
        {
            ResetAll();
            if (!_sceneHookRegistered)
            {
                SceneManager.sceneUnloaded += scene => ResetScope(ContextManager.GetSceneScopeKey(scene));
                _sceneHookRegistered = true;
            }
        }

        public static AiSessionContext BeginSession(string processId, string explicitSessionId = null, string scopeKey = null)
        {
            string sessionId = string.IsNullOrWhiteSpace(explicitSessionId)
                ? Guid.NewGuid().ToString("N")
                : explicitSessionId;

            lock (SyncLock)
            {
                var ctx = new AiSessionContext(sessionId, processId ?? string.Empty)
                {
                    ScopeKey = scopeKey
                };
                Sessions[sessionId] = ctx;
                return ctx;
            }
        }

        public static bool TryGetSession(string sessionId, out AiSessionContext context)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
            {
                context = null;
                return false;
            }

            lock (SyncLock)
            {
                return Sessions.TryGetValue(sessionId, out context);
            }
        }

        public static bool BeginRequest(string sessionId, string stepId, string requestId, XrContextSnapshot snapshot)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(requestId))
            {
                return false;
            }

            lock (SyncLock)
            {
                if (!Sessions.TryGetValue(sessionId, out AiSessionContext session))
                {
                    return false;
                }

                session.ActiveStepId = stepId;
                session.ActiveRequestId = requestId;
                session.LastContextSnapshot = snapshot;
                session.LastStatus = AiRequestStatus.Pending;
                session.LastResponse = null;
                session.LastValidation = null;
                session.LastKnowledgeResult = null;
                session.LastCitationValidation = null;
                session.LastActionValidation = null;
                session.LastSopResult = null;
                session.LastEvaluationResult = null;
                return true;
            }
        }

        public static void CommitEvaluationState(string sessionId, ActionValidationResult actionVal = null, SopPreconditionResult sopResult = null, EvaluationResult evalResult = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return;
            lock (SyncLock)
            {
                if (Sessions.TryGetValue(sessionId, out AiSessionContext session))
                {
                    if (actionVal != null) session.LastActionValidation = actionVal;
                    if (sopResult != null) session.LastSopResult = sopResult;
                    if (evalResult != null) session.LastEvaluationResult = evalResult;
                }
            }
        }

        public static void CommitKnowledgeAndCitations(string sessionId, KnowledgeRetrievalResult retrieval, CitationValidationReport citationReport)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            lock (SyncLock)
            {
                if (Sessions.TryGetValue(sessionId, out AiSessionContext session))
                {
                    session.LastKnowledgeResult = retrieval;
                    session.LastCitationValidation = citationReport;
                }
            }
        }

        /// <summary>
        /// Commits a response only if the session exists, requestId matches the active request,
        /// and response correlation fields do not conflict with the session, request, or context.
        /// Rejects stale or cross-session responses.
        /// </summary>
        public static bool TryCommitResponse(string sessionId, string requestId, AiQueryResponse response, ValidationOutcome validation)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(requestId))
            {
                return false;
            }

            if (response != null)
            {
                if (!string.IsNullOrWhiteSpace(response.RequestId) &&
                    !string.Equals(response.RequestId, requestId, StringComparison.Ordinal))
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(response.SessionId) &&
                    !string.Equals(response.SessionId, sessionId, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            lock (SyncLock)
            {
                if (!Sessions.TryGetValue(sessionId, out AiSessionContext session))
                {
                    return false;
                }

                if (!string.Equals(session.ActiveRequestId, requestId, StringComparison.Ordinal))
                {
                    return false;
                }

                if (response != null &&
                    !string.IsNullOrWhiteSpace(session.LastContextSnapshot?.ContextId) &&
                    !string.IsNullOrWhiteSpace(response.ContextId) &&
                    !string.Equals(response.ContextId, session.LastContextSnapshot.ContextId, StringComparison.Ordinal))
                {
                    return false;
                }

                session.LastResponse = response;
                session.LastValidation = validation;
                session.LastStatus = response != null ? response.Status : AiRequestStatus.Failed;
                return true;
            }
        }

        public static void MarkCancelled(string sessionId, string requestId)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(requestId))
            {
                return;
            }

            lock (SyncLock)
            {
                if (Sessions.TryGetValue(sessionId, out AiSessionContext session) &&
                    string.Equals(session.ActiveRequestId, requestId, StringComparison.Ordinal) &&
                    session.LastStatus == AiRequestStatus.Pending)
                {
                    session.LastStatus = AiRequestStatus.Cancelled;
                    session.ActiveRequestId = null;
                }
            }
        }

        public static void ResetSession(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            lock (SyncLock)
            {
                Sessions.Remove(sessionId);
            }
            ContextManager.ResetSession(sessionId);
        }

        public static void ResetScope(string scopeKey)
        {
            if (string.IsNullOrWhiteSpace(scopeKey))
            {
                return;
            }

            var removedIds = new List<string>();
            lock (SyncLock)
            {
                foreach (KeyValuePair<string, AiSessionContext> kv in Sessions)
                {
                    if (string.IsNullOrEmpty(kv.Value.ScopeKey) ||
                        string.Equals(kv.Value.ScopeKey, scopeKey, StringComparison.Ordinal))
                    {
                        removedIds.Add(kv.Key);
                    }
                }
                foreach (string id in removedIds)
                {
                    Sessions.Remove(id);
                }
            }

            foreach (string id in removedIds)
            {
                ContextManager.ResetSession(id);
            }
        }

        public static void ResetAll()
        {
            lock (SyncLock)
            {
                Sessions.Clear();
            }
        }
    }
}
