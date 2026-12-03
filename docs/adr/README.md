# Architecture Decision Records

| Record | Status | Decision |
|---|---|---|
| [ADR-002](ADR-002-json-persistence.md) | Accepted | JSON files in a local data directory, no database. |
| [ADR-006](ADR-006-llm-provider-resilience.md) | Accepted (Phase 6) | Calls to the AI provider: bounded retries, answers read as the shape asked for, versioned prompts, usage counted locally, costs only from the user's prices. |
| [ADR-007](ADR-007-distribution.md) | Proposed (Phase 6) | Distribution: the API to serve the built web app first, then a self-contained publish with a launcher; no container. |
| [ADR-009](ADR-009-analytics-from-records.md) | Accepted (Phase 6) | Analytics counted from the records on each request, nothing stored, small numbers labelled, reconciled with the audit log. |
| [ADR-010](ADR-010-no-telemetry.md) | Accepted (Phase 6) | No telemetry; any future telemetry opt-in and anonymised. |

The engineering review of 8 October 2026 ([2026-10-08-engineering-review.md](../2026-10-08-engineering-review.md)) reserved numbers for records not written yet: ADR-003 Markdown logging, ADR-004 the approval engine and execution gateway, ADR-005 persistence evolution, and ADR-008 single-user constraints and the multi-user path. ADR-006 and ADR-007 use the numbers it reserved for the AI provider and for distribution.
