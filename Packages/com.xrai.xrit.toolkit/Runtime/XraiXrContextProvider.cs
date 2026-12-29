using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.XRInteraction
{
    /// <summary>Scene context and the most recent selected/hovered target for each application session.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("XR AI Toolkit/XR Interaction Context Provider")]
    public sealed class XraiXrContextProvider : MonoBehaviour, IXrContextProvider
    {
        [SerializeField] private bool installWhenEnabled = true;
        private IXrContextProvider _previous;
        private long _sequence;
        private readonly Dictionary<XraiXrInteractionContextBridge, TargetState> _targets =
            new Dictionary<XraiXrInteractionContextBridge, TargetState>();

        private sealed class TargetState
        {
            public string SessionId;
            public string ObjectId;
            public string ScopeKey;
            public bool Selected;
            public bool Hovered;
            public long Sequence;
        }

        public bool IsInstalled => ReferenceEquals(XraiToolkitServices.ContextProvider, this);
        public string ScopeKey => ContextManager.GetSceneScopeKey(gameObject.scene);

        private void OnEnable()
        {
            if (installWhenEnabled) Install();
            foreach (var bridge in FindObjectsByType<XraiXrInteractionContextBridge>(FindObjectsSortMode.None))
                bridge.RefreshProviderTarget(this);
        }

        /// <summary>Explicitly opt in to replacing a configured application context provider.</summary>
        public bool Install(bool replaceExisting = false)
        {
            if (!isActiveAndEnabled) return false;
            if (IsInstalled) return true;
            if (XraiToolkitServices.ContextProvider != null && !replaceExisting) return false;
            _previous = XraiToolkitServices.ContextProvider;
            XraiToolkitServices.ContextProvider = this;
            return true;
        }

        private void OnDisable()
        {
            if (IsInstalled)
            {
                bool unavailable = _previous is UnityEngine.Object obj && obj == null;
                unavailable |= _previous is Behaviour behaviour && !behaviour.isActiveAndEnabled;
                XraiToolkitServices.ContextProvider = unavailable ? null : _previous;
            }
            _previous = null;
            _targets.Clear();
        }

        internal void UpdateTarget(XraiXrInteractionContextBridge bridge, string sessionId, string objectId,
            string scopeKey, bool selected, bool hovered)
        {
            if (!isActiveAndEnabled || bridge == null) return;
            _targets[bridge] = new TargetState { SessionId = sessionId, ObjectId = objectId, ScopeKey = scopeKey,
                Selected = selected, Hovered = hovered, Sequence = ++_sequence };
        }

        internal void RemoveTarget(XraiXrInteractionContextBridge bridge) => _targets.Remove(bridge);

        public XrContextSnapshot CaptureContext(string sessionId, string processId, string stepId)
        {
            TargetState selected = null;
            TargetState hovered = null;
            var dead = new List<XraiXrInteractionContextBridge>();
            foreach (var pair in _targets)
            {
                if (pair.Key == null || !pair.Key.isActiveAndEnabled) { dead.Add(pair.Key); continue; }
                var target = pair.Value;
                if (!string.Equals(target.SessionId, sessionId, StringComparison.Ordinal)
                    || !string.Equals(target.ScopeKey, ScopeKey, StringComparison.Ordinal)) continue;
                if (target.Selected && (selected == null || target.Sequence > selected.Sequence)) selected = target;
                if (target.Hovered && (hovered == null || target.Sequence > hovered.Sequence)) hovered = target;
            }
            foreach (var key in dead) _targets.Remove(key);
            return new ContextManager { ScopeKey = ScopeKey, SelectedTargetId = (selected ?? hovered)?.ObjectId }
                .CaptureContext(sessionId, processId, stepId);
        }
    }
}
