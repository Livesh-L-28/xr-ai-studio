using System;
using System.Collections.Generic;
using System.Linq;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Context
{
    public sealed class SemanticObjectDescriptor
    {
        public string ObjectId { get; set; } = string.Empty;
        public string ScopeKey { get; set; } = "global";
        public bool AllowShared { get; set; } = false;
        public string ObjectType { get; set; } = "generic";
        public string DisplayName { get; set; } = string.Empty;
        public Dictionary<string, string> ObservedState { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, string> TargetState { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> AllowedActions { get; set; } = new List<string>();
        public DateTime ObservedAtUtc { get; set; } = DateTime.UtcNow;
        public string Provenance { get; set; } = "runtime_observer";
    }

    public readonly struct InteractionEventRecord
    {
        public string EventId { get; }
        public string ObjectId { get; }
        public string ActionName { get; }
        public DateTime TimestampUtc { get; }

        public InteractionEventRecord(string eventId, string objectId, string actionName, DateTime timestampUtc)
        {
            EventId = eventId;
            ObjectId = objectId;
            ActionName = actionName;
            TimestampUtc = timestampUtc;
        }
    }

    public sealed class ContextEngineeringOptions
    {
        public int MaxProperties { get; set; } = 32;
        public int MaxRecentEvents { get; set; } = 5;
        public int MaxRetainedEventsPerSession { get; set; } = 100;
        public double StaleThresholdSeconds { get; set; } = 60.0;
    }

    public interface IContextContributor
    {
        void Contribute(XrContextSnapshot snapshot, ContextEngineeringOptions options);
    }

    public sealed class ProcedureContextProvider : IContextContributor
    {
        public string ApplicationId { get; set; } = string.Empty;
        public string ProcedureId { get; set; } = string.Empty;
        public string StepId { get; set; } = string.Empty;
        public string UserGoal { get; set; } = string.Empty;

        public void Contribute(XrContextSnapshot snapshot, ContextEngineeringOptions options)
        {
            if (!string.IsNullOrWhiteSpace(ApplicationId)) snapshot.Properties["app_id"] = ApplicationId;
            if (!string.IsNullOrWhiteSpace(ProcedureId)) snapshot.ProcessId = ProcedureId;
            if (!string.IsNullOrWhiteSpace(StepId)) snapshot.StepId = StepId;
            if (!string.IsNullOrWhiteSpace(UserGoal)) snapshot.Properties["user_goal"] = UserGoal;
        }
    }

    public sealed class SceneContextProvider : IContextContributor
    {
        private readonly Func<IEnumerable<SemanticObjectDescriptor>> _objectsSource;

        public SceneContextProvider(Func<IEnumerable<SemanticObjectDescriptor>> objectsSource)
        {
            _objectsSource = objectsSource;
        }

        public void Contribute(XrContextSnapshot snapshot, ContextEngineeringOptions options)
        {
            IEnumerable<SemanticObjectDescriptor> objects = _objectsSource?.Invoke();
            if (objects == null) return;

            var ids = new List<string>();
            foreach (SemanticObjectDescriptor obj in objects)
            {
                if (obj == null || string.IsNullOrWhiteSpace(obj.ObjectId)) continue;
                ids.Add(obj.ObjectId);
                if (obj.AllowedActions != null && obj.AllowedActions.Count > 0)
                {
                    snapshot.Properties[$"allowed:{obj.ObjectId}"] = string.Join(",", obj.AllowedActions);
                }
            }

            if (ids.Count > 0)
            {
                snapshot.Properties["registered_objects"] = string.Join(",", ids);
            }
        }
    }

    public sealed class ObservedStateProvider : IContextContributor
    {
        private readonly Func<IEnumerable<SemanticObjectDescriptor>> _objectsSource;

        public ObservedStateProvider(Func<IEnumerable<SemanticObjectDescriptor>> objectsSource)
        {
            _objectsSource = objectsSource;
        }

        public void Contribute(XrContextSnapshot snapshot, ContextEngineeringOptions options)
        {
            IEnumerable<SemanticObjectDescriptor> objects = _objectsSource?.Invoke();
            if (objects == null) return;

            DateTime now = DateTime.UtcNow;
            double staleSec = options?.StaleThresholdSeconds ?? 60.0;
            bool anyStale = false;

            foreach (SemanticObjectDescriptor obj in objects)
            {
                if (obj == null || string.IsNullOrWhiteSpace(obj.ObjectId)) continue;
                bool isStale = (now - obj.ObservedAtUtc).TotalSeconds > staleSec;
                if (isStale) anyStale = true;

                if (obj.ObservedState != null)
                {
                    foreach (KeyValuePair<string, string> kv in obj.ObservedState)
                    {
                        snapshot.Properties[$"observed:{obj.ObjectId}.{kv.Key}"] = kv.Value ?? string.Empty;
                    }
                }

                if (obj.TargetState != null)
                {
                    foreach (KeyValuePair<string, string> kv in obj.TargetState)
                    {
                        snapshot.Properties[$"target:{obj.ObjectId}.{kv.Key}"] = kv.Value ?? string.Empty;
                    }
                }
            }

            snapshot.Properties["observation_stale"] = anyStale ? "true" : "false";
        }
    }

    public sealed class InteractionContextProvider : IContextContributor
    {
        private readonly Func<IReadOnlyList<InteractionEventRecord>> _eventsSource;

        public InteractionContextProvider(Func<IReadOnlyList<InteractionEventRecord>> eventsSource)
        {
            _eventsSource = eventsSource;
        }

        public void Contribute(XrContextSnapshot snapshot, ContextEngineeringOptions options)
        {
            IReadOnlyList<InteractionEventRecord> events = _eventsSource?.Invoke();
            if (events == null || events.Count == 0) return;

            int max = options?.MaxRecentEvents ?? 5;
            IEnumerable<string> recent = events
                .Skip(Math.Max(0, events.Count - max))
                .Select(e => $"{e.ObjectId}:{e.ActionName}");
            snapshot.Properties["recent_interactions"] = string.Join(";", recent);
        }
    }

    public sealed class ContextBuilder
    {
        private readonly List<IContextContributor> _contributors = new List<IContextContributor>();
        private readonly ContextEngineeringOptions _options;

        public ContextBuilder(ContextEngineeringOptions options = null)
        {
            _options = options ?? new ContextEngineeringOptions();
        }

        public ContextBuilder AddContributor(IContextContributor contributor)
        {
            if (contributor != null) _contributors.Add(contributor);
            return this;
        }

        public XrContextSnapshot Build(string sessionId, string processId, string stepId, string platform = "VR", string selectedTargetId = null)
        {
            var snapshot = new XrContextSnapshot
            {
                SessionId = sessionId,
                ProcessId = processId,
                StepId = stepId,
                Platform = string.IsNullOrWhiteSpace(platform) ? "VR" : platform,
                SelectedTargetId = selectedTargetId,
                CapturedAtUtc = DateTime.UtcNow
            };

            foreach (IContextContributor c in _contributors)
            {
                c.Contribute(snapshot, _options);
            }

            // Deterministic size limit enforcement
            if (snapshot.Properties.Count > _options.MaxProperties)
            {
                var trimmed = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> kv in snapshot.Properties.Take(_options.MaxProperties))
                {
                    trimmed[kv.Key] = kv.Value;
                }
                snapshot.Properties = trimmed;
            }

            return snapshot;
        }
    }
}
