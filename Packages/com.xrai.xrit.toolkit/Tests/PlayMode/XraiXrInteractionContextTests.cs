using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.XRInteraction.Tests
{
    public sealed class XraiXrInteractionContextTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private XRInteractionManager _manager;
        private XRDirectInteractor _interactor;
        private XraiXrContextProvider _context;
        private IXrContextProvider _previous;
        private string _session;

        private GameObject Create(string name)
        {
            var instance = new GameObject(name);
            _objects.Add(instance);
            return instance;
        }

        [SetUp]
        public void SetUp()
        {
            _previous = XraiToolkitServices.ContextProvider;
            XraiToolkitServices.ContextProvider = null;
            _session = "xrit-test-" + Guid.NewGuid().ToString("N");
            _manager = Create("Interaction Manager").AddComponent<XRInteractionManager>();
            var hand = Create("Interactor");
            hand.AddComponent<SphereCollider>().isTrigger = true;
            _interactor = hand.AddComponent<XRDirectInteractor>();
            _interactor.interactionManager = _manager;
            _context = Create("AI Context").AddComponent<XraiXrContextProvider>();
        }

        [TearDown]
        public void TearDown()
        {
            for (int index = _objects.Count - 1; index >= 0; index--)
                if (_objects[index] != null) UnityEngine.Object.DestroyImmediate(_objects[index]);
            _objects.Clear();
            ContextManager.ResetSession(_session);
            ContextManager.ResetSession(_session + "-other");
            XraiToolkitServices.ContextProvider = _previous;
        }

        private XraiXrInteractionContextBridge Bridge(string id, out XRSimpleInteractable source, string session = null)
        {
            var item = Create(id);
            item.AddComponent<BoxCollider>();
            source = item.AddComponent<XRSimpleInteractable>();
            source.interactionManager = _manager;
            var bridge = item.AddComponent<XraiXrInteractionContextBridge>();
            bridge.Configure(source, id, session ?? _session, _context);
            return bridge;
        }

        [Test]
        public void RealHoverAndSelectEventsBecomeRuntimeContextAndRetainedHistory()
        {
            var bridge = Bridge("object-one", out var source);
            _manager.HoverEnter((IXRHoverInteractor)_interactor, source);
            Assert.IsTrue(ContextManager.TryGetObservedValue(bridge.ObjectId, "is_hovered", out string hovered, bridge.ScopeKey));
            Assert.AreEqual("true", hovered);
            Assert.AreEqual("object-one", _context.CaptureContext(_session, "test", "hover").SelectedTargetId);
            _manager.SelectEnter((IXRSelectInteractor)_interactor, source);
            Assert.AreEqual("object-one", XraiToolkitServices.ContextProvider.CaptureContext(_session, "test", "select").SelectedTargetId);
            _manager.SelectExit((IXRSelectInteractor)_interactor, source);
            _manager.HoverExit((IXRHoverInteractor)_interactor, source);
            Assert.IsNull(_context.CaptureContext(_session, "test", "exit").SelectedTargetId);
            CollectionAssert.AreEqual(new[] { "hover_enter", "select_enter", "select_exit", "hover_exit" },
                new List<InteractionEventRecord>(ContextManager.GetSessionInteractions(_session)).ConvertAll(value => value.ActionName));
        }

        [Test]
        public void MultipleHoverersRemainHoveredUntilLastExit()
        {
            var bridge = Bridge("multi-hover", out var source);
            var secondHand = Create("Second Interactor");
            secondHand.AddComponent<SphereCollider>().isTrigger = true;
            var second = secondHand.AddComponent<XRDirectInteractor>();
            second.interactionManager = _manager;
            _manager.HoverEnter((IXRHoverInteractor)_interactor, source);
            _manager.HoverEnter((IXRHoverInteractor)second, source);
            _manager.HoverExit((IXRHoverInteractor)_interactor, source);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "hover_count", out string count, bridge.ScopeKey);
            Assert.AreEqual("1", count);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "is_hovered", out string hovered, bridge.ScopeKey);
            Assert.AreEqual("true", hovered);
            _manager.HoverExit((IXRHoverInteractor)second, source);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "is_hovered", out hovered, bridge.ScopeKey);
            Assert.AreEqual("false", hovered);
        }

        [Test]
        public void RayHoverProducesPointedContext()
        {
            var bridge = Bridge("pointed-object", out var source);
            var ray = Create("Ray Interactor").AddComponent<XRRayInteractor>();
            ray.interactionManager = _manager;
            _manager.HoverEnter((IXRHoverInteractor)ray, source);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "is_pointed", out string pointed, bridge.ScopeKey);
            Assert.AreEqual("true", pointed);
            _manager.HoverExit((IXRHoverInteractor)ray, source);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "is_pointed", out pointed, bridge.ScopeKey);
            Assert.AreEqual("false", pointed);
        }

        [Test]
        public void RealGrabSelectionProducesGrabStateAndGrabEvents()
        {
            var item = Create("Grabbable");
            item.AddComponent<BoxCollider>();
            var source = item.AddComponent<XRGrabInteractable>();
            source.interactionManager = _manager;
            var bridge = item.AddComponent<XraiXrInteractionContextBridge>();
            bridge.Configure(source, "grabbed-object", _session, _context);
            _manager.SelectEnter((IXRSelectInteractor)_interactor, source);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "is_grabbed", out string grabbed, bridge.ScopeKey);
            Assert.AreEqual("true", grabbed);
            _manager.SelectExit((IXRSelectInteractor)_interactor, source);
            ContextManager.TryGetObservedValue(bridge.ObjectId, "is_grabbed", out grabbed, bridge.ScopeKey);
            Assert.AreEqual("false", grabbed);
            var events = new List<InteractionEventRecord>(ContextManager.GetSessionInteractions(_session));
            Assert.IsTrue(events.Exists(value => value.ActionName == "grab_enter"));
            Assert.IsTrue(events.Exists(value => value.ActionName == "grab_exit"));
        }

        [Test]
        public void DisablingBridgeUnregistersOnlyItsObjectAndRemovesEventListeners()
        {
            var bridge = Bridge("owned-object", out var source);
            Bridge("other-object", out var other);
            _manager.HoverEnter((IXRHoverInteractor)_interactor, source);
            bridge.enabled = false;
            Assert.IsFalse(ContextManager.TryGetObservedValue("owned-object", "is_hovered", out _, bridge.ScopeKey));
            Assert.IsTrue(ContextManager.TryGetObservedValue("other-object", "is_hovered", out _, bridge.ScopeKey));
            Assert.IsNull(_context.CaptureContext(_session, "test", "disabled").SelectedTargetId);
            int before = ContextManager.GetSessionInteractions(_session).Count;
            _manager.HoverExit((IXRHoverInteractor)_interactor, source);
            Assert.AreEqual(before, ContextManager.GetSessionInteractions(_session).Count);
            bridge.enabled = true;
            _manager.HoverEnter((IXRHoverInteractor)_interactor, source);
            Assert.AreEqual(before + 1, ContextManager.GetSessionInteractions(_session).Count);
        }

        [Test]
        public void DuplicateRegistrationCannotUnregisterOriginalOwner()
        {
            var owner = Bridge("duplicate-id", out var source);
            var duplicateObject = Create("Duplicate");
            duplicateObject.AddComponent<BoxCollider>();
            var duplicateSource = duplicateObject.AddComponent<XRSimpleInteractable>();
            var duplicate = duplicateObject.AddComponent<XraiXrInteractionContextBridge>();
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate semantic object ID"));
            duplicate.Configure(duplicateSource, "duplicate-id", _session, _context);
            Assert.IsFalse(duplicate.IsRegistered);
            UnityEngine.Object.DestroyImmediate(duplicate);
            Assert.IsTrue(ContextManager.TryGetObservedValue(owner.ObjectId, "is_selected", out _, owner.ScopeKey));
        }

        [Test]
        public void SelectedTargetAndInteractionHistoryRemainSessionIsolated()
        {
            Bridge("session-a-object", out var sourceA);
            Bridge("session-b-object", out var sourceB, _session + "-other");
            _manager.HoverEnter((IXRHoverInteractor)_interactor, sourceA);
            _manager.HoverEnter((IXRHoverInteractor)_interactor, sourceB);
            Assert.AreEqual("session-a-object", _context.CaptureContext(_session, "test", "a").SelectedTargetId);
            Assert.AreEqual("session-b-object", _context.CaptureContext(_session + "-other", "test", "b").SelectedTargetId);
            Assert.IsNull(_context.CaptureContext("unrelated", "test", "none").SelectedTargetId);
            Assert.AreEqual(1, ContextManager.GetSessionInteractions(_session).Count);
            Assert.AreEqual(1, ContextManager.GetSessionInteractions(_session + "-other").Count);
        }

        [Test]
        public void ProviderOwnershipPreservesOtherApplicationServices()
        {
            var existing = new ContextManager();
            XraiToolkitServices.ContextProvider = existing;
            Assert.IsFalse(_context.Install());
            Assert.AreSame(existing, XraiToolkitServices.ContextProvider);
            Assert.IsTrue(_context.Install(replaceExisting: true));
            Assert.AreSame(_context, XraiToolkitServices.ContextProvider);
            _context.enabled = false;
            Assert.AreSame(existing, XraiToolkitServices.ContextProvider);
        }

        [Test]
        public void ReenabledProviderRecapturesCurrentTargetWithoutDuplicatingHistory()
        {
            Bridge("held-through-provider-restart", out var source);
            _manager.HoverEnter((IXRHoverInteractor)_interactor, source);
            int before = ContextManager.GetSessionInteractions(_session).Count;
            _context.enabled = false;
            _context.enabled = true;
            Assert.AreEqual("held-through-provider-restart", _context.CaptureContext(_session, "test", "reenabled").SelectedTargetId);
            Assert.AreEqual(before, ContextManager.GetSessionInteractions(_session).Count);
        }

        [Test]
        public void InvalidBindingDoesNotDiscardExistingRegisteredObject()
        {
            var bridge = Bridge("valid-object", out var source);
            Assert.Throws<ArgumentException>(() => bridge.Configure(source, "", _session));
            Assert.Throws<ArgumentException>(() => bridge.Configure(source, "another-object", ""));
            Assert.IsTrue(bridge.IsRegistered);
            Assert.IsTrue(ContextManager.TryGetObservedValue("valid-object", "is_selected", out _, bridge.ScopeKey));
        }
    }
}
