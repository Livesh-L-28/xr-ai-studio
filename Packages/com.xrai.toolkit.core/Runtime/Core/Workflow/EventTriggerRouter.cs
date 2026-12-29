using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Workflow
{
    /// <summary>Thread-safe event-name router. Subscribers may dispose their own registration.</summary>
    public sealed class EventTriggerRouter
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, List<Action<string>>> _handlers =
            new Dictionary<string, List<Action<string>>>(StringComparer.OrdinalIgnoreCase);

        public void Subscribe(string eventName, Action<string> handler) => SubscribeDisposable(eventName, handler);

        public IDisposable SubscribeDisposable(string eventName, Action<string> handler)
        {
            if (string.IsNullOrWhiteSpace(eventName) || handler == null) return EmptySubscription.Instance;
            string key = eventName.Trim();
            lock (_gate)
            {
                if (!_handlers.TryGetValue(key, out var list))
                {
                    list = new List<Action<string>>();
                    _handlers[key] = list;
                }
                list.Add(handler);
            }
            return new Subscription(this, key, handler);
        }

        public bool Unsubscribe(string eventName, Action<string> handler)
        {
            if (string.IsNullOrWhiteSpace(eventName) || handler == null) return false;
            lock (_gate)
            {
                if (!_handlers.TryGetValue(eventName.Trim(), out var list)) return false;
                bool removed = list.Remove(handler);
                if (list.Count == 0) _handlers.Remove(eventName.Trim());
                return removed;
            }
        }

        public int Dispatch(string eventName, string payload = "")
        {
            if (string.IsNullOrWhiteSpace(eventName)) return 0;
            Action<string>[] snapshot;
            lock (_gate)
            {
                if (!_handlers.TryGetValue(eventName.Trim(), out var list) || list.Count == 0) return 0;
                snapshot = list.ToArray();
            }
            string value = payload ?? string.Empty;
            for (int i = 0; i < snapshot.Length; i++) snapshot[i]?.Invoke(value);
            return snapshot.Length;
        }

        private sealed class Subscription : IDisposable
        {
            private EventTriggerRouter _owner;
            private readonly string _eventName;
            private readonly Action<string> _handler;
            public Subscription(EventTriggerRouter owner, string eventName, Action<string> handler)
            { _owner = owner; _eventName = eventName; _handler = handler; }
            public void Dispose()
            {
                var owner = System.Threading.Interlocked.Exchange(ref _owner, null);
                owner?.Unsubscribe(_eventName, _handler);
            }
        }

        private sealed class EmptySubscription : IDisposable
        {
            public static readonly EmptySubscription Instance = new EmptySubscription();
            public void Dispose() { }
        }
    }
}
