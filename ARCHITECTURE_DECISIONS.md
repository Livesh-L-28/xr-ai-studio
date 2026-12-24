# Architecture Decisions — XR AI Studio 2.0

## ADR-001: Keep Core Package Lightweight & VR Builder-Free
- **Decision:** `com.xrai.toolkit.core` MUST remain free of VR Builder, heavy Python runtimes, and bundled model weights.
- **Rationale:** Ensures fast installation, broad Unity applicability (VR, AR, MR, desktop, mobile), and clean UPM distribution.

## ADR-002: Unified Capability & Schema Registries
- **Decision:** Introduce `ProviderCapabilityDescriptor` on `XraiProviderRegistry` and a new `WorkflowNodeSchemaRegistry` in `com.xrai.toolkit.core`.
- **Rationale:** Enables dynamic capability discovery, Quick Builder dependency checks, visual graph validation, connection suggestions, and safe validation of natural-language-generated workflows.

## ADR-003: Data-Driven Extensible Application Template Registry
- **Decision:** Replace scattered hardcoded template enums with a runtime `ApplicationTemplateRegistry` containing 12 validated starter templates (Chatbot, Voice Assistant, Document/Knowledge Assistant, Intelligent NPC, Industrial Training, Equipment Troubleshooting, Vision Assistant, Multi-Agent Assistant, API-Connected Assistant, AI Tutor, AR Object Assistant, Event-Driven AI Automation).
- **Rationale:** Every template uses real registered node types, validated ports, explicit dependencies, and can be instantiated by Quick Builder, Visual Workflow Studio, or tests.

## ADR-004: Safe Natural-Language Workflow Generation
- **Decision:** Implement `NaturalLanguageWorkflowGenerator` to produce a structured `WorkflowGenerationProposal` containing a `WorkflowGraph`, validation report, missing dependencies, and required human approvals. Never execute arbitrary generated C# code or auto-approve sensitive actions.
- **Rationale:** Ensures safety, predictability, and auditability for both beginner and advanced users.

## ADR-005: Explicit Workflow Versioning & v0.1.0 Migration
- **Decision:** Add `WorkflowMigrationService` to upgrade v0.1.0 workflow JSON payloads cleanly to v2.0 schemas without mutating existing assets in place.
- **Rationale:** Guarantees backward compatibility for existing XR AI Studio Developer Preview users.
