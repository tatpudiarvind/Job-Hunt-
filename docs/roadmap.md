# Roadmap

## Done (Phase 3 — approval-first core)

- Domain aggregates and validated application state machine
- Payload-bound approvals with TTL, invalidation, one-shot consumption
- Single execution gateway with guard, idempotency, receipts, audit
- Agent tool registry, orchestrator, Demo + OpenAI LLM providers
- JSON persistence with recovery, runtime settings, Google OAuth, Gmail adapter
- Open XML resume automation (master read-only) and loopback worker
- Rewritten API and Angular UI; integration tests over the full pipeline

## Done (Phase 4 — gaps and roadmap items)

- Isolated API test data directory; stale `data/` excluded from build output
- DPAPI-protected DataProtection keys (Windows); optional Worker proxy for `IResumeDocumentService` via `Worker:BaseUrl`/`Worker:SharedSecret`
- Angular vitest unit tests (`npm test`)
- Import job from URL (JSON-LD `JobPosting` → fallback text; SSRF guard; preview only, user saves)
- Follow-up reminders on applications with dashboard surfacing (no auto emails)
- Interview prep: outbound-only resource links (YouTube/docs/practice sites) per job, gaps prioritized
- Data export/import (zip; secrets excluded; validated; pre-import backup; caches reloaded)

## Done (Phase 5 — observability and hardening)

- Markdown file logging for API and worker (daily files, size roll-over, retention, collapsible exceptions, secret masking), per-request log lines with `X-Correlation-Id`, correlation ids on audit events, browser error reporting — see [logging.md](logging.md)
- Bug fixes from the code review ([code-review-findings.md](code-review-findings.md)): Google OAuth callback state, master-resume upload wiping LLM settings, email approval request from the UI, DRY_RUN writing files, double execution race, unaudited executor failures, stuck RUNNING agent runs, ignored `Runtime:*` configuration, SSRF via redirects/DNS, API key in exports and in the settings response

## Done (October 2026 — discovery, browser apply, redesign)

Merged between 14 and 24 October 2026 (pull requests #4 to #14). Each item is traced to code and tests in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md).

- Password reset requires the current password and revokes open sessions
- LLM API key and Google client secret moved into the protected secret store
- First-run seeding of a profile removed; a fresh install starts empty
- Job discovery on request from the public Greenhouse, Lever and Arbeitnow APIs; skill-demand summary of the stored jobs
- Master resume upload as `.docx` or `.pdf`, with facts extracted from it. Those versions marked the facts verified automatically; Phase 1 below replaced that with a review
- Sponsorship evidence and recruiter contact recorded on a job; frozen application packages with consistency checks
- Country resume conventions, an optional master resume per country, and a keyword-matched resume library
- Resume preview with a template check; cover letters generated as Word and PDF after approval
- Browser application forms: filled in the Worker's visible browser and submitted only through an approved `SUBMIT_APPLICATION` action, with per-site switches and daily caps
- Job capture from the page open in the visible browser, and saved searches that list the job links on one page
- Follow-up email drafts from a template; sending goes through approval
- Angular UI moved to PrimeNG and redesigned; "Analyze all", sorting and filtering on the Jobs page
- Gemini through its OpenAI-compatible endpoint

## Next

The direction is the [Global Career Agent plan](GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md), delivered one phase at a time with a review between phases. The plan numbers its phases from 0; the phase numbers in the headings above are the older ones.

| Phase | Goal | State |
| --- | --- | --- |
| 0 | Rebaseline: build and test baseline, status document, documentation accuracy, CI | Done |
| 1 | Trust and security: extracted facts are never verified automatically, safe re-import with provenance, generated content needs evidence, password recovery code, audited account changes, host filtering | Implemented. Facts and resume import, generated content needs evidence, fact editing, neutral onboarding with an opt-in sample workspace, account recovery code with audited and rate-limited account requests, host filtering, a complete backup, and a notice of what is sent to an AI provider ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), sections 10 and 11). Not started: the housekeeping in group F, which needs approval |
| 2 | Global discovery and explainable fit: editable preferences, evidence-backed sponsorship statuses, score breakdown, source status, de-duplication, stale jobs | Implemented and committed ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), section 13) |
| 3 | Candidate profile inbox, review of pasted LinkedIn text, public GitHub and portfolio review | Implemented: fact merging and rewording before import, profile history, the LinkedIn review (pasted text or LinkedIn's export) and the GitHub review (section 15). Committed. Not done: reading a portfolio website |
| 4 | Resume studio and ATS keyword estimate, with acceptance of individual edits | Implemented: each resume change accepted or rejected on its own, claim checks of resume changes, letters and emails, a keyword estimate by fixed rules, the master and the tailored copy side by side with the estimate before and after, country guidance that describes and is configurable, and golden documents ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), section 17). Committed |
| 5 | Pipeline board, follow-up proposals, interview questions, offer notes | Implemented: a board over the applications' state machine with moves checked and audited, the application moving with the approval of its resume changes, follow-up drafts proposed for due reminders and never sent without approval, offer notes side by side in their own currencies, interview questions with outlines made only of verified facts, and a timeline of each application ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), section 19). Committed |
| 6 | Local analytics, LLM resilience and structured output, diagnostics, packaging | Implemented: reasons for dismissing a job and for an application that closed, the role family kept on a job, an Insights page counted from the records and checked against the audit log, retries and time limits for the AI provider with answers read as the shape asked for, versioned prompts and local AI usage with costs from the user's prices, a setup check with a diagnostics file, the error reference in messages, the smoke test in CI, and decision records for these and for distribution, assessed but not built ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), section 21; [adr/](adr/README.md)). Not committed yet |

Deliberately out of scope: mass or unattended applying, background scraping, scraping LinkedIn or Indeed, and any external action without approval of its exact content.
