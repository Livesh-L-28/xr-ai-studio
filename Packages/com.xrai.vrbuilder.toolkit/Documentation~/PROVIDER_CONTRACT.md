# Generic Provider REST Contract (`contract_version: "1.0"`)

`RestAiAssistantProvider` sends `POST <EndpointUrl>` with `Content-Type: application/json`, optional `Authorization: Bearer <token>`, and body `AiQueryRequest` (`contract_version`, `request_id`, `session_id`, `process_id`, `step_id`, `knowledge_base_id`, `language`, `question`, `context`).
Expects `AiQueryResponse` (`contract_version`, `request_id`, `status`, `answer`, `speech_text`, `citations`, `response_origin`, `verification_status`, `backend_verified`, `error`).

## Correlation & Verification Semantics
- **Required correlation fields**: `contract_version` (must equal `"1.0"`) and `request_id` (must be non-empty and match `AiQueryRequest.RequestId`). Missing or mismatched values fail validation.
- **Optional correlation fields**: `session_id` and `context_id` may be omitted by external REST providers that do not echo them (unless `requireSessionCorrelation` / `requireContextCorrelation` is enabled), **but** if present on the response, they must match the request; any mismatch is rejected.
- **Verification**: `ValidationOutcome.IsTransportSuccess`, `ValidationOutcome.IsValid` (schema + correlation), `ValidationOutcome.BackendReportedVerified` (backend self-reported flag), and `ValidationOutcome.IndependentlyVerified` (always `false` from schema validation alone) are distinct. `IsVerifiedAnswer` is obsolete and aliases `BackendReportedVerified`.
