# XR Interaction Toolkit adapter

Optional XR AI Studio integration for **Unity 6000.0 or newer** and **XR Interaction Toolkit 3.0.11**. The core package does not reference this adapter, XRIT, OpenXR, or VR Builder. Installing this adapter adds Unity XRIT and its normal package dependencies through UPM. It does not install an XR device loader or configure a headset.

## Installation and scene setup

1. Install `com.xrai.toolkit.core` from the same framework snapshot, then add this adapter's `.tgz` with Package Manager's **Install package from tarball** command. Keep the core package entry in the project manifest so UPM resolves its `0.1.0` dependency locally.
2. Configure a normal XRIT `XRInteractionManager`, interactors, and `XRSimpleInteractable` or `XRGrabInteractable` objects using Unity's XRIT setup instructions.
3. Add **XR Interaction Context Provider** to a scene object. It installs itself in `XraiToolkitServices.ContextProvider` when no application provider is configured. `IsInstalled` reports ownership. If the application deliberately replaces an existing provider, call `Install(replaceExisting: true)`; disabling this provider restores the prior available provider. Existing configured services are preserved by default.
4. Add **XR Interaction Context Bridge** to each interactable. Assign its Interactable and Context Provider, a unique Semantic ID, and either the application's `AiAssistantComponent` or its exact session ID. For runtime setup, call `bridge.Configure(interactable, "object-id", assistant.SessionId, provider, assistant)`.
5. Ordinary assistant requests use the registered toolkit context provider. Inspect the resulting context for the selected target, observed state, and the current session's recent interaction events.

The provider filters registered objects to its own Unity scene scope and selects the most recently selected target for the requesting application session, falling back to its most recently hovered target. A ray hover sets `is_pointed`; a direct hover only sets `is_hovered`. Grab selection sets `is_grabbed`. Hover/selection counts use XRIT's actual interactor lists, so one interactor exiting does not clear another interactor's active state. Object state is scene state; selected targets and retained interaction history are session specific.

Bridges subscribe to actual `hoverEntered`, `hoverExited`, `selectEntered`, and `selectExited` events. Selection on an `XRGrabInteractable` additionally records `grab_enter`/`grab_exit`. Events retain no XRIT pooled event arguments. History is bounded by Max Retained Events. The adapter observes interaction; it does not grant tool permissions or execute object actions.

Disable/destroy unbinds listeners, removes the bridge's selected target, and unregisters only its owned semantic object. Source disable/destroy and scene moves are reconciled on the next LateUpdate. Re-enable registers the current state. Duplicate semantic IDs are rejected without overwriting or deleting the original object's registration; configure unique IDs and re-enable/reconfigure a rejected bridge to retry. Unconfigured bridges generate runtime-only identities and isolated session IDs; configure stable IDs for meaningful application integration.

## Validation and limits

Enable `com.xrai.xrit.toolkit` under the validation project's `testables` to run the included PlayMode tests. Tests drive the real `XRInteractionManager` event lifecycle with real XRIT interactables/interactors, checking selection/hover/grab context, multiple hoverers, cancellation through disable, duplicate ownership, session isolation, provider restart, and preservation of other application providers. The tests require PlayMode so Unity invokes real component lifecycle callbacks and initializes XRGrab rigidbodies. These checks do not require tracked controllers.

Compilation and engine event tests do not establish physical headset/controller compatibility, tracking quality, Android execution, input bindings, or user comfort. Actual device acceptance and the application's XR loader/input configuration remain separate gates. Package compatibility evidence must identify the exact editor and resolved dependency versions.

## Dependency sources

The dependency pin was checked against Unity's package registry on 2026-12-28 and the official 3.0.11 package source. The downloaded dependency SHA-1 matched Unity's registry value `7f31b03e8dd372af273f910fcf05d3f90c073f67`. Dependency archives and Unity source are not redistributed in this adapter.

- [Unity XRIT 3.0.11 manual](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.0/manual/index.html)
- [XRBaseInteractable event and interactor APIs](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.0/api/UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable.html)
- [Unity package registry metadata](https://packages.unity.com/com.unity.xr.interaction.toolkit)

See `THIRD_PARTY_NOTICES.md` for the optional dependency's license.
