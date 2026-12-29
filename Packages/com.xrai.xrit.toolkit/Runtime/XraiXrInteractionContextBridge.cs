using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Context;

namespace XRAI.Toolkit.XRInteraction
{
    /// <summary>Observes actual XRIT events; it never grants tool or object-action permissions.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("XR AI Toolkit/XR Interaction Context Bridge")]
    public sealed class XraiXrInteractionContextBridge : MonoBehaviour
    {
        [SerializeField] private XRBaseInteractable interactable;
        [SerializeField] private XraiXrContextProvider contextProvider;
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private string semanticId = string.Empty;
        [SerializeField] private string sessionId = string.Empty;
        [SerializeField, Min(1)] private int maxRetainedEvents = 100;
        private XRBaseInteractable _bound;
        private XraiXrContextProvider _boundContext;
        private string _registeredId;
        private string _registeredScope;
        private string _generatedSession;
        private bool _registered;
        private bool _rejected;

        public string ObjectId => string.IsNullOrWhiteSpace(semanticId)
            ? "xrit-" + (interactable != null ? interactable.GetInstanceID() : GetInstanceID()) : semanticId;
        public string SessionId => assistant != null ? assistant.SessionId : !string.IsNullOrWhiteSpace(sessionId)
            ? sessionId : _generatedSession ?? (_generatedSession = "xrit-session-" + Guid.NewGuid().ToString("N"));
        public string ScopeKey => ContextManager.GetSceneScopeKey(interactable != null ? interactable.gameObject.scene : gameObject.scene);
        public bool IsRegistered => _registered;

        public void Configure(XRBaseInteractable source, string objectId, string applicationSessionId,
            XraiXrContextProvider provider = null, AiAssistantComponent applicationAssistant = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (string.IsNullOrWhiteSpace(objectId)) throw new ArgumentException("A semantic object ID is required.", nameof(objectId));
            if (applicationAssistant == null && string.IsNullOrWhiteSpace(applicationSessionId))
                throw new ArgumentException("Bind the application's assistant or session ID.", nameof(applicationSessionId));
            Unbind();
            interactable = source;
            semanticId = objectId;
            sessionId = applicationSessionId;
            contextProvider = provider;
            assistant = applicationAssistant;
            _rejected = false;
            if (isActiveAndEnabled) TryBind();
        }

        private void OnEnable()
        {
            _rejected = false;
            if (interactable == null) interactable = GetComponent<XRBaseInteractable>();
            TryBind();
        }

        private void LateUpdate()
        {
            if (_registered && (_bound == null || !_bound.isActiveAndEnabled || !string.Equals(_registeredScope, ScopeKey, StringComparison.Ordinal)))
            { Unbind(); _rejected = false; }
            if (!_registered && !_rejected) TryBind();
        }

        private void TryBind()
        {
            if (_registered || interactable == null || !interactable.isActiveAndEnabled) return;
            string objectId = ObjectId;
            string scope = ScopeKey;
            _registered = ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = objectId, ScopeKey = scope, DisplayName = interactable.gameObject.name,
                ObjectType = interactable is XRGrabInteractable ? "grabbable" : "interactable",
                Provenance = "unity_xr_interaction_toolkit_3.0.11",
                AllowedActions = new List<string>()
            });
            if (!_registered) { _rejected = true; return; }
            _registeredId = objectId;
            _registeredScope = scope;
            _bound = interactable;
            _boundContext = contextProvider;
            _bound.hoverEntered.AddListener(OnHoverEntered);
            _bound.hoverExited.AddListener(OnHoverExited);
            _bound.selectEntered.AddListener(OnSelectEntered);
            _bound.selectExited.AddListener(OnSelectExited);
            RefreshState();
        }

        private void OnHoverEntered(HoverEnterEventArgs args) => Observe("hover_enter");
        private void OnHoverExited(HoverExitEventArgs args) => Observe("hover_exit");
        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            Observe("select_enter");
            if (_bound is XRGrabInteractable) ContextManager.RecordInteraction(SessionId, _registeredId, "grab_enter", maxRetainedEvents);
        }
        private void OnSelectExited(SelectExitEventArgs args)
        {
            Observe("select_exit");
            if (_bound is XRGrabInteractable) ContextManager.RecordInteraction(SessionId, _registeredId, "grab_exit", maxRetainedEvents);
        }

        private void Observe(string action)
        {
            if (!_registered || _bound == null) return;
            RefreshState();
            ContextManager.RecordInteraction(SessionId, _registeredId, action, maxRetainedEvents);
        }

        private void RefreshState()
        {
            bool selected = _bound.interactorsSelecting.Count > 0;
            bool hovered = _bound.interactorsHovering.Count > 0;
            bool pointed = _bound.interactorsHovering.Exists(interactor => interactor is XRRayInteractor);
            ContextManager.UpdateObservedState(_registeredId, new Dictionary<string, string>
            {
                ["is_hovered"] = hovered ? "true" : "false",
                ["is_pointed"] = pointed ? "true" : "false",
                ["is_selected"] = selected ? "true" : "false",
                ["is_grabbed"] = selected && _bound is XRGrabInteractable ? "true" : "false",
                ["hover_count"] = _bound.interactorsHovering.Count.ToString(CultureInfo.InvariantCulture),
                ["select_count"] = _bound.interactorsSelecting.Count.ToString(CultureInfo.InvariantCulture)
            }, _registeredScope);
            if (_boundContext != null)
                _boundContext.UpdateTarget(this, SessionId, _registeredId, _registeredScope, selected, hovered);
        }

        internal void RefreshProviderTarget(XraiXrContextProvider provider)
        {
            if (_registered && _bound != null && ReferenceEquals(_boundContext, provider)) RefreshState();
        }

        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
        private void Unbind()
        {
            if (_bound != null)
            {
                _bound.hoverEntered.RemoveListener(OnHoverEntered);
                _bound.hoverExited.RemoveListener(OnHoverExited);
                _bound.selectEntered.RemoveListener(OnSelectEntered);
                _bound.selectExited.RemoveListener(OnSelectExited);
            }
            if (_boundContext != null) _boundContext.RemoveTarget(this);
            if (_registered) ContextManager.UnregisterObject(_registeredId, _registeredScope);
            _registered = false;
            _bound = null;
            _boundContext = null;
            _registeredId = null;
            _registeredScope = null;
        }
    }
}
