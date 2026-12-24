using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Workflow
{
    /// <summary>
    /// Simple event-name router connecting Unity/XR events to registered workflow handlers (H08).
    /// </summary>
    public sealed class EventTriggerRouter
    {
        private readonly Dictionary<string, List<Action<string>>> _handlers =
            new Dictionary<string, List<Action<string>>>(StringComparer.OrdinalIgnoreCase);

        public void Subscribe(string eventName, Action<string> handler)
        {
            if (string.IsNullOrWhiteSpace(eventName) || handler == null) return;
            if (!_handlers.TryGetValue(eventName, out var list))
            {
                list = new List<Action<string>>();
                _handlers[eventName] = list;
            }
            list.Add(handler);
        }

        public int Dispatch(string eventName, string payload = "")
        {
            if (string.IsNullOrWhiteSpace(eventName) || !_handlers.TryGetValue(eventName, out var list))
                return 0;
            for (int i = 0; i < list.Count; i++)
                list[i]?.Invoke(payload ?? string.Empty);
            return list.Count;
        }
    }
}
