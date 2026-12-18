# Context Engineering

`ContextManager` implements `IXrContextProvider` and composes `ProcedureContextProvider`, `SceneContextProvider`, `ObservedStateProvider`, and `InteractionContextProvider` via `ContextBuilder`.
Supports `MaxProperties`, `MaxRecentEvents`, `StaleThresholdSeconds`, session-isolated interaction history, and automatic cleanup on domain reload and scene unload.
