# ArvindJobHunter Architecture Guide

## 1. Purpose

This document describes the high-level architecture of ArvindJobHunter, including its major runtime boundaries, project responsibilities, workflow controls, persistence model, and security constraints.

It is intended to serve as the architectural reference for developers and maintainers.

What is implemented today, with file and test references, is recorded in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md). The target architecture for the next phases is section 3 of the [Global Career Agent plan](GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md); it keeps the structure described here.

---

## 2. Architectural Principles

The system is designed around the following principles:

- verified candidate facts are authoritative and separate from generated output
- external content is treated as untrusted data
- tailored resume output is produced from copies, never by editing the master source in place
- preview, approval, execution, and audit are distinct stages
- demo-safe behavior is the default development posture
- operations should be observable, restartable, and idempotent where practical

---

## 3. Logical System Structure

```text
Angular 22 Web
    -> ASP.NET Core API
        -> Application use cases and authorization
            -> Domain entities and invariants
            -> Contracts (API/tool schemas)
            -> Infrastructure (JSON persistence, providers, secrets, audit)
            -> Agents (orchestration only through explicit tools)
        -> Local JSON files

Worker (separate process, loopback only)
    <- localhost HTTP channel authenticated with a shared secret
    -> ResumeAutomation (Open XML and PDF text extraction)
    -> visible Playwright browser with configurable form adapters
```

The API is the central orchestration boundary. The Angular frontend interacts with the API, while worker-based operations remain isolated behind a loopback boundary. The Worker is optional: when it is not configured, the API handles documents in-process through the same `ResumeAutomation` library and the browser features are unavailable.

---

## 4. Solution and Project Responsibilities

| Project | Responsibility |
| --- | --- |
| `ArvindJobHunter.Domain` | Domain entities, value objects, status transitions, and invariants with no infrastructure coupling. |
| `ArvindJobHunter.Contracts` | API contracts, DTOs, request/response shapes, and cross-boundary schemas. |
| `ArvindJobHunter.Application` | Use cases, validation, ports, approval checks, and authorization-aware workflow coordination. |
| `ArvindJobHunter.Infrastructure` | JSON persistence, provider adapters (Google, Gmail, job discovery sources, posting fetcher), secret handling, and audit storage. |
| `ArvindJobHunter.Agents` | Agent prompts, structured outputs, tool-selection workflows, and safety-bounded orchestration. |
| `ArvindJobHunter.Api` | HTTP authentication, endpoint composition, middleware, rate limiting, and public API behavior. |
| `ArvindJobHunter.Logging` | Markdown file logger, request logging, correlation ids, and secret redaction. |
| `ArvindJobHunter.Worker` | Loopback worker for document operations and for the visible browser used to capture job pages and fill application forms. |
| `ArvindJobHunter.ResumeAutomation` | Resume reading and editing on copies, cover-letter documents, template comparison, and optional PDF export. |
| `ArvindJobHunter.Web` | Angular user interface and feature navigation boundary. |

Tests mirror the major boundaries across domain, application, API, agents, integration, logging, and worker layers.

---

## 5. Domain and Workflow Model

Primary business areas include:

- candidate profile and verified facts
- jobs and job analysis
- applications and application tracking
- tailored resume and email artifacts
- approvals and execution receipts
- integration connections and audit records

The workflow states in the code are:

- Job: `DISCOVERED -> ANALYZED -> QUALIFIED`, or `DISMISSED`
- Application: `DISCOVERED -> MATCHED -> SHORTLISTED -> RESUME_PREPARED -> AWAITING_APPROVAL -> APPROVED -> APPLIED`, then `RECRUITER_CONTACTED`, `RECRUITER_REPLIED`, `INTERVIEW`, `TECHNICAL_INTERVIEW`, `HR_INTERVIEW` and `OFFER`, ending in `REJECTED`, `WITHDRAWN` or `CLOSED`
- Approval: `PENDING -> APPROVED | REJECTED | EXPIRED | INVALIDATED`; an approved request becomes `CONSUMED` when it is executed, or `INVALIDATED` when its content changes first
- Execution receipt: `SUCCESS | FAILED | UNKNOWN`
- Browser submission: `PREPARED | NEEDS_ANSWERS -> AWAITING_APPROVAL -> SUBMITTED | FAILED`

Workflow transitions are validated and audited. Any approval-sensitive change to payload, recipient, attachment, or generated content invalidates the prior approval and returns the flow to an approval-required state.

A candidate fact has its own small lifecycle: it is created unverified, by hand or from a document, and it becomes verified only when the user marks it so. Rewording a fact withdraws its verification, because the new wording is not what was verified. `CandidateFactService.SetVerificationAsync` is the single place that changes this, it is reached only from the verify and invalidate endpoints, and a test fails the build if other code tries. A fact is used only while `CandidateFact.IsTrusted()` holds: it is verified and, if it was read from a document, names the user who verified it. Every consumer reads facts through `CandidateFactService.ListVerifiedAsync`, which applies that test, so a fact that a data file marks verified without a user is not used. A job stores the skills it was matched on; before that match is used for a resume change, a cover letter or an email, the orchestrator checks it against the facts as they are now and matches the job again if a skill is no longer verified or a skill was verified since. A resume change stores the names of the facts it rests on; they are checked again when the change is approved and when it is applied (`ResumeEvidenceCheck`), so it cannot go ahead after one of them lost its verification. A fact read from a document also records where it was found (`FactProvenance`). Resume import is two steps: a preview that reads the resume and saves nothing, and a confirmation that stores only what the user accepted, unverified. Text a model returns is never stored: it is only used to find the resume's own text, which is what is proposed.

---

## 6. API Boundary

The API is organized around product use cases rather than provider-specific implementations.

Key areas include:

- candidate profile management, facts, and resume import (preview, then confirm)
- jobs, discovery, import, analysis, and matching
- resumes and resume changes
- applications, application packages, and follow-up workflows
- browser submissions, site switches, and saved searches
- approvals and execution
- email drafts and send operations
- dashboard, activity, audit, and read-model endpoints
- integrations such as Google OAuth and Gmail

The integrations surface is intentionally designed so raw secrets and tokens are not exposed through ordinary read endpoints.

---

## 7. Agent and Tool Boundaries

The orchestrator runs three agent workflows:

- analyze a job and match it against verified facts
- prepare an application: propose resume changes and draft a cover letter
- draft a recruiter email

They use five tools: `AnalyzeJobTool`, `MatchJobTool`, `ReadResumeTool`, `CustomizeResumeTool` and `GenerateCoverLetterTool`. Three further tools (`SendGmailEmailTool`, `CreateGmailDraftTool`, `SubmitApplicationTool`) are registered as high-risk markers; the registry refuses to hand them to an agent.

Job discovery, follow-up drafts, interview-prep links and the skill-demand summary are deterministic Application services, not agents. Recruiter discovery and market intelligence do not exist.

Agents do not directly invoke infrastructure. They operate through explicit tools and structured outputs controlled by the orchestrator.

High-risk actions require an approval context and must satisfy action, target, content, and user validation constraints before execution.

---

## 8. Persistence and Local Storage

The current implementation uses JSON-based local persistence rather than a database dependency.

Characteristics:

- versioned JSON document storage
- local data directory under configured storage settings
- backup and corruption-recovery support owned by infrastructure
- application/domain layers remain unaware of file and serialization details

Sensitive integration data such as refresh tokens and API keys must be protected using the supported secret-protection mechanisms rather than plain ordinary storage.

Related document:

- `docs/json-storage.md`

---

## 9. Resume Automation Boundary

Resume automation is intentionally constrained.

Key rules:

- the master resume is never edited in place
- all tailoring occurs on working copies
- worker-side processing validates source/destination safety rules
- generated changes remain bounded and evidence-driven
- change reporting records what was modified and why

This protects the source resume while preserving traceability over generated output.

---

## 10. Security Architecture

Security expectations include:

- authenticated access for the single local user, with a one-time recovery code for a forgotten password
- host filtering: the API and the Worker answer only requests addressed to this computer (`localhost`, `127.0.0.1`, `[::1]`), which is what stops a web page from reaching them through a re-pointed domain
- DTO and URL validation, including the address of the AI provider, whose redirects are not followed
- upload type and size restrictions
- rate limiting for account setup, sign-up, login, password reset and recovery codes, and an audit event for each account change
- secret redaction in logs
- strict separation between untrusted external data and trusted instructions: in every prompt the data is closed by a marker and the instruction follows it
- generated resume changes are proposed only when they quote the resume and name a verified fact; letters and emails are written only when a fact is verified
- approval and audit around externally impactful side effects

The execution mode decides what executing an approved action does. In DEMO and DRY_RUN nothing is written, sent or submitted. It does not decide who analyses jobs: an AI provider other than Demo is called in every mode, and the pages that start such work say what is sent.

Open gaps against these expectations are listed in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), sections 5 and 11.

---

## 11. Configuration Model

Configuration may be layered through:

- `appsettings.json`
- environment-specific appsettings
- development user secrets
- environment variables
- production secret managers

Secret values must not be committed to source control.

Examples of configuration areas include:

- LLM provider configuration
- Google OAuth credentials
- worker endpoint and shared secret
- storage configuration
- future provider and deployment settings

---

## 12. Local Development Context

Local development expects:

- .NET 10 SDK
- Node.js
- Angular-compatible frontend tooling
- no SQL Server or database service for the current JSON-backed workflow

Microsoft Word is not required. PDF export of generated documents uses Word or LibreOffice when one is installed and is skipped otherwise.

Related document:

- `docs/local-development.md`

---

## 13. Testing Strategy

The architecture supports layered testing across:

- domain invariants and state transitions
- approval and payload hashing behavior
- API authorization and validation
- integration behavior with isolated temporary JSON storage
- end-to-end workflow checks for approval and execution boundaries
- security-oriented cases such as SSRF, hostile content, and secret redaction

---

## 14. Governance and Product Decisions

Some architectural areas require explicit owner decisions before production hardening or later implementation phases. These include:

1. authentication strategy
2. local data-directory and backup policy
3. worker transport credential model
4. resume source and working-directory policy
5. approved provider integrations and sources
6. Google OAuth and Gmail consent/scopes
7. LLM deployment and budget constraints
8. follow-up automation policy
9. retention and deletion policy
10. user-sensitive default answers and compliance behavior

---

## 15. Summary

ArvindJobHunter is designed as a local-first, approval-first system with clear boundaries between UI, API, orchestration, storage, integrations, and worker-backed execution. Its architecture prioritizes safety, observability, and controlled side effects while supporting structured automation across the job-search workflow.
