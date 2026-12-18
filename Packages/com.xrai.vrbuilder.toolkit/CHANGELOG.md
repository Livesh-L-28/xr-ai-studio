# Changelog

## [0.1.0] - 2026-12-17
- Phase 1: UPM package scaffold, 5 isolated assemblies, `ToolkitDiagnosticRegistry`, `ToolkitProbeBehavior`, `ToolkitProbeCondition`.
- Phase 2: Generic AI contracts (`AiQueryRequest`, `AiQueryResponse`, `IAiAssistantProvider`), `RestAiAssistantProvider`, `MockAiAssistantProvider`, `AiResponseValidator`, `AiSessionManager`, `AskAiAssistantBehavior`, `AiResponseSucceededCondition`, `AiResponseFailedCondition`.
- Phase 3: `IKnowledgeProvider`, `InMemoryKnowledgeProvider`, `KnowledgeCitationValidator`, `RequestGroundedGuidanceBehavior`, `EvidenceAvailableCondition`, `CitationValidCondition`.
- Phase 4: `ContextManager`, `ContextBuilder`, `SemanticSceneObject`, `CaptureXrContextBehavior`, `UpdateSessionContextBehavior`, `ContextAvailableCondition`, `ObservedStateValidationCondition`.
- Phase 5: `EvaluationProfile`, `EvaluationRunner`, `ActionGuardrailValidator`, `ISopPreconditionEvaluator`, evaluation behaviors and conditions.
- Phase 6: `ISpeechToTextProvider`, `ITextToSpeechProvider`, `SpeakAiResponseBehavior`, `SessionMemoryStore`, credential-redacted diagnostics.
- Phase 7: `XrAiToolkitWindow` editor configuration, cross-domain verification, clean-install verification, documentation.
