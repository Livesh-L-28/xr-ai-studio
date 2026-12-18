using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Context
{
    /// <summary>
    /// Thread-safe, scope-isolated, domain-reload-clean ContextManager implementing <see cref="IXrContextProvider"/>.
    /// Prevents silent duplicate-ID overwrites, isolates additive scenes, and bounds interaction retention.
    /// </summary>
    public sealed class ContextManager : IXrContextProvider
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, SemanticObjectDescriptor> Objects = new Dictionary<string, SemanticObjectDescriptor>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<InteractionEventRecord>> SessionEvents = new Dictionary<string, List<InteractionEventRecord>>(StringComparer.Ordinal);
        private static bool _sceneHookRegistered;

        public ContextEngineeringOptions Options { get; }
        public string ApplicationId { get; set; } = "xr_ai_toolkit";
        public string UserGoal { get; set; } = string.Empty;
        public string SelectedTargetId { get; set; }
        public string ScopeKey { get; set; }

        public ContextManager(ContextEngineeringOptions options = null)
        {
            Options = options ?? new ContextEngineeringOptions();
        }

        public static string GetSceneScopeKey(Scene scene)
            => scene.IsValid() ? $"{scene.name}#{scene.handle}" : "global";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnDomainReload()
        {
            ResetAll();
            if (!_sceneHookRegistered)
            {
                SceneManager.sceneUnloaded += scene => UnregisterScope(GetSceneScopeKey(scene));
                _sceneHookRegistered = true;
            }
        }

        private static string CompositeKey(string scopeKey, string objectId)
            => $"{(string.IsNullOrWhiteSpace(scopeKey) ? "global" : scopeKey)}::{objectId}";

        public static bool RegisterObject(SemanticObjectDescriptor descriptor, bool allowOverwrite = false)
        {
            if (descriptor == null || string.IsNullOrWhiteSpace(descriptor.ObjectId)) return false;
            string scope = string.IsNullOrWhiteSpace(descriptor.ScopeKey) ? "global" : descriptor.ScopeKey;
            descriptor.ScopeKey = scope;
            string key = CompositeKey(scope, descriptor.ObjectId);

            lock (SyncLock)
            {
                if (Objects.ContainsKey(key) && !allowOverwrite)
                {
                    Debug.LogWarning($"[ContextManager] Duplicate semantic object ID '{descriptor.ObjectId}' in scope '{scope}' rejected to prevent silent overwrite.");
                    return false;
                }
                Objects[key] = descriptor;
                return true;
            }
        }

        public static bool UpdateObservedState(string objectId, IReadOnlyDictionary<string, string> updates, string scopeKey = null)
        {
            if (string.IsNullOrWhiteSpace(objectId) || updates == null) return false;
            string scope = string.IsNullOrWhiteSpace(scopeKey) ? "global" : scopeKey;
            string key = CompositeKey(scope, objectId);
            lock (SyncLock)
            {
                if (!Objects.TryGetValue(key, out SemanticObjectDescriptor existing))
                {
                    return false;
                }
                if (existing.ObservedState == null)
                {
                    existing.ObservedState = new Dictionary<string, string>(StringComparer.Ordinal);
                }
                foreach (KeyValuePair<string, string> kv in updates)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key))
                    {
                        existing.ObservedState[kv.Key] = kv.Value ?? string.Empty;
                    }
                }
                existing.ObservedAtUtc = DateTime.UtcNow;
                return true;
            }
        }

        public static void UnregisterObject(string objectId, string scopeKey = null)
        {
            if (string.IsNullOrWhiteSpace(objectId)) return;
            lock (SyncLock)
            {
                if (!string.IsNullOrWhiteSpace(scopeKey))
                {
                    Objects.Remove(CompositeKey(scopeKey, objectId));
                    return;
                }

                string suffix = $"::{objectId}";
                List<string> toRemove = Objects.Keys.Where(k => k.EndsWith(suffix, StringComparison.Ordinal)).ToList();
                foreach (string k in toRemove) Objects.Remove(k);
            }
        }

        public static void UnregisterScope(string scopeKey)
        {
            if (string.IsNullOrWhiteSpace(scopeKey)) return;
            string prefix = $"{scopeKey}::";
            lock (SyncLock)
            {
                List<string> toRemove = Objects.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
                foreach (string k in toRemove) Objects.Remove(k);
            }
        }

        public static bool TryGetObservedValue(string objectId, string key, out string value, string scopeKey = null)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(objectId) || string.IsNullOrWhiteSpace(key)) return false;
            lock (SyncLock)
            {
                if (!string.IsNullOrWhiteSpace(scopeKey))
                {
                    if (Objects.TryGetValue(CompositeKey(scopeKey, objectId), out SemanticObjectDescriptor scoped) &&
                        scoped.ObservedState != null && scoped.ObservedState.TryGetValue(key, out value))
                    {
                        return true;
                    }
                    return Objects.TryGetValue(CompositeKey("global", objectId), out SemanticObjectDescriptor globalDesc)
                        && globalDesc.AllowShared
                        && globalDesc.ObservedState != null
                        && globalDesc.ObservedState.TryGetValue(key, out value);
                }

                string suffix = $"::{objectId}";
                foreach (KeyValuePair<string, SemanticObjectDescriptor> kv in Objects)
                {
                    if (kv.Key.EndsWith(suffix, StringComparison.Ordinal) &&
                        kv.Value.ObservedState != null &&
                        kv.Value.ObservedState.TryGetValue(key, out value))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        public void RecordSessionInteraction(string sessionId, string objectId, string actionName)
            => RecordInteraction(sessionId, objectId, actionName, Options.MaxRetainedEventsPerSession);

        public static void RecordInteraction(string sessionId, string objectId, string actionName, int maxRetainedEvents = 100)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(objectId)) return;
            int cap = Math.Max(1, maxRetainedEvents);
            lock (SyncLock)
            {
                if (!SessionEvents.TryGetValue(sessionId, out List<InteractionEventRecord> list))
                {
                    list = new List<InteractionEventRecord>();
                    SessionEvents[sessionId] = list;
                }
                list.Add(new InteractionEventRecord(Guid.NewGuid().ToString("N"), objectId, actionName ?? string.Empty, DateTime.UtcNow));
                while (list.Count > cap)
                {
                    list.RemoveAt(0);
                }
            }
        }

        public static IReadOnlyList<InteractionEventRecord> GetSessionInteractions(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return Array.Empty<InteractionEventRecord>();
            lock (SyncLock)
            {
                return SessionEvents.TryGetValue(sessionId, out List<InteractionEventRecord> list)
                    ? list.ToArray()
                    : Array.Empty<InteractionEventRecord>();
            }
        }

        public static void ResetSession(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return;
            lock (SyncLock)
            {
                SessionEvents.Remove(sessionId);
            }
        }

        public static void ResetAll()
        {
            lock (SyncLock)
            {
                Objects.Clear();
                SessionEvents.Clear();
            }
        }

        public XrContextSnapshot CaptureContext(string sessionId, string processId, string stepId)
        {
            SemanticObjectDescriptor[] objSnapshot;
            InteractionEventRecord[] eventSnapshot;

            lock (SyncLock)
            {
                objSnapshot = Objects.Values
                    .Where(o => string.IsNullOrWhiteSpace(ScopeKey)
                        || string.Equals(o.ScopeKey, ScopeKey, StringComparison.Ordinal)
                        || o.AllowShared
                        || string.Equals(o.ScopeKey, "global", StringComparison.Ordinal))
                    .ToArray();

                eventSnapshot = !string.IsNullOrWhiteSpace(sessionId) && SessionEvents.TryGetValue(sessionId, out List<InteractionEventRecord> evs)
                    ? evs.ToArray()
                    : Array.Empty<InteractionEventRecord>();
            }

            var builder = new ContextBuilder(Options)
                .AddContributor(new ProcedureContextProvider
                {
                    ApplicationId = ApplicationId,
                    ProcedureId = processId,
                    StepId = stepId,
                    UserGoal = UserGoal
                })
                .AddContributor(new SceneContextProvider(() => objSnapshot))
                .AddContributor(new ObservedStateProvider(() => objSnapshot))
                .AddContributor(new InteractionContextProvider(() => eventSnapshot));

            return builder.Build(sessionId, processId, stepId, "VR", SelectedTargetId);
        }
    }
}
