# Evaluation Guide

Use `EvaluationProfile` to declare `AllowedActions`, `AllowedTargetObjects`, `ParameterConstraints`, `RequiredPreconditions`, and `ExpectedStateConditions`.
`ActionGuardrailValidator` deterministically permits or rejects proposed actions.

## Metrics & Denominators
- `EvaluationReport.SampleSize` and rate denominators exclude `Skipped` and `Blocked` results so skipped/blocked tests never count as passed.
- `intent_accuracy`, `citation_resolution_rate`, `invalid_action_rejection_rate`, and `procedure_completion_rate` use explicit applicability denominators (only cases where the corresponding nullable flag is populated).
- Latency metrics (`mean_latency_ms`, `p50_latency_ms`, `p95_latency_ms`, `max_latency_ms`) only include observations where `HasLatency == true` (or `LatencyMs > 0` when `HasLatency` is null); missing measurements are never counted as `0` ms.
- **Percentile Method (`nearest_rank_floor`)**: `sortedLatencies[(int)Math.Floor(p * (n - 1))]` on 0-indexed ascending latencies (`p = 0.50` for P50, `p = 0.95` for P95).
- `EvaluationReport.MetricsByMode` separates `mock`, `controlled_rest`, `live`, and `deterministic` evaluations.
