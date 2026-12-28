# Local package acceptance and current limits

This checkpoint is **not production-ready** and is not an approved XR AI Studio 2.0 release candidate. Mandatory software work and acceptance gates remain. `AUTONOMOUS_RESUME.md` contains the complete 124-entry queue; `CURRENT_ACCEPTANCE.json` preserves authoritative grouped definitions and avoids inferring complete capability acceptance from unit-test totals.

## Repeatable validation

Run these commands from the target repository in its existing isolated vector environment. Do not replace a working environment just to reproduce results.

```powershell
& Services\.venv-vector\Scripts\python.exe Tools/release_validation.py test-python
& Services\.venv-vector\Scripts\python.exe Tools/release_validation.py package
& Services\.venv-vector\Scripts\python.exe Tools/release_validation.py init-project # once
& Services\.venv-vector\Scripts\python.exe Tools/release_validation.py refresh-project # after repackaging
& Tools\run_unity_validation.ps1 -Stage EditMode
& Tools\run_unity_validation.ps1 -Stage PlayMode
& Tools\run_unity_validation.ps1 -Stage Windows
& Tools\run_unity_validation.ps1 -Stage Android
& Services\.venv-vector\Scripts\python.exe Tools/benchmark_processing.py
& Services\.venv-vector\Scripts\python.exe Tools/release_validation.py summarize
```

The fresh project depends on a copied `.tgz`, with no source-project Assets, Library or ProjectSettings copied. UPM tests are explicitly enabled. Graphics are required by editor-window tests; `-nographics` is unsuitable for those tests. Previous logs/XML are preserved in `evidence/history`. Package metadata is mandatory for immutable-package imports. Package archives are inspected and checksummed; checksums prove artifact identity, not functional completeness.

The core install is independent of optional Python, databases, GPU, VR Builder and XR packages. The VR Builder adapter archive still needs separately authorized `co.mindport.vrbuilder.core` 5.9.0/processengine 1.0.0 and has not been accepted in the clean core project. A separate optional XR Interaction Toolkit3.0.11 adapter is now present; clean compatibility evidence is recorded separately under `ReleaseValidation/current/XritAdapterCompatibility`.

## Behavior changes and migration

- Concrete profile assets and quick components now have matching script filenames so Unity can save/reload them. Existing invalid assets created under the old combined source definitions may need recreation; preserve and inspect them rather than deleting them.
- Example scenes reference serialized TextAssets and reconstruct local indexes after loading; indexes are not transient editor-only global state. Ordinary assistant input retrieves the attached document and abstains when it has no evidence.
- Legacy default assistant/memory sessions become unique per instance; explicitly configured session IDs retain their intended sharing. Assistant knowledge indexes are local instead of overwriting a global index.
- Generated prefabs are written to `Assets/XRAI/GeneratedPrefabs`, preserving installed UPM package contents.
- Truncated multi-agent chains now fail their step budget. Caller cancellation and the total deadline are enforced even if a provider ignores cancellation; that provider's underlying work still needs cooperative cancellation to release its own resources.
- The processing backend's fabricated equipment-status MCP tool was removed. Use real `ingest_document`, `inspect_image` or `get_service_info`. Image statistics are not object detection or VLM inference. The legacy `local_mcp_vision_server.py` is a synthetic test fixture and is not offered as a production service.
- Service-manager paths, interpreter, service kind, port and health URL persist per Unity project. Only its owned process is stopped. The manager does not yet automatically install dependencies/models, manage concurrent services or complete hardware compatibility selection.

## Outstanding mandatory gates

Credentialed cloud acceptance, complete native-tool provider coverage, advanced RAG/runtime integration, complete management operations, real provider template execution, optional model/services, full security/performance hardening and adapter/device acceptance remain. The inspected management hub has 11 tabs, while the order requires 17 original interfaces; recover the missing specification and implement the remaining interfaces. Thirteen registered/schema-valid workflows do not equal 13 accepted standalone applications. Quick Builder tool/metrics instances remain disconnected from live services. The Unity CI job now executes real tests when enabled with license secrets; hosted CI execution remains unverified until run. Its setup follows [GameCI test-runner documentation](https://game.ci/docs/github/test-runner/).

The HTTP workload benchmark is limited to document processing and service restart; it measures neither model inference nor GPU/XR workloads. Voice unit tests use doubles. Cloud credentials, physical Android/XR devices and microphone/speaker acceptance remain unavailable/unverified. Successful Windows/APK builds do not establish physical-device behavior. No existing release tag, main branch or remote publication is changed.

## Resumed 2026-12-28 evidence

Dedicated cloud HTTP/SSE adapters, opt-in native tool calling, runtime retrieval configuration, memory/provider management operations and request-lifecycle security repairs have been integrated. Current package tests/builds must be rerun after the last source change. `AUTONOMOUS_RESUME.md` records the precise queue; `CURRENT_ACCEPTANCE.json` records partial evidence without converting unit totals into capability completion.

Real CPU voice HTTP roundtrip/restart evidence is in `ReleaseValidation/current/evidence/voice/voice-live-acceptance.json`. Actual isolated PostgreSQL18.6/pgvector1.0.0 four-engine/concurrency/outage/restart evidence is in `evidence/pgvector-final/pgvector-live-acceptance.json`. Use the new `Services/VoiceServices` installer and `Services/PgvectorValidation` utilities to reproduce them. No model weights, credentials, environments or database binaries are distributed.

Host applications must provide `WorkflowRunner.ToolApprovalHandler` for confirmation-gated tools. Structured actions require a token supplied by the trusted `ActionApprovalHandler` and issued through the active dispatcher's `AuthorizationService`. A serialized confirmation checkbox no longer authorizes runtime actions. Never issue these approvals directly from model output. Existing applications relying on implicit approval must connect their actual user-confirmation UI.
