# ARVIND AI JOB HUNTER

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031?logo=angular)
![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)
![CI](https://github.com/tatpudiarvind/Job-Hunt-/actions/workflows/ci.yml/badge.svg)

Single-user, local-first, **approval-first** AI job search and application assistant.

The agent analyzes jobs, matches them against your *verified* facts, proposes resume tailoring and emails — and then stops. Nothing is written to a resume file, nothing is sent through Gmail, and nothing is submitted anywhere until you review the exact content, approve it, and explicitly execute it.

## Table of contents

- [Features](#features)
- [Tech stack](#tech-stack)
- [What is implemented](#what-is-implemented)
- [Prerequisites](#prerequisites)
- [Run it](#run-it)
- [Project structure](#project-structure)
- [Execution modes](#execution-modes)
- [Configuration](#configuration-srcarvindjobhunterapiappsettingsjson)
- [Safety model](#safety-model)
- [Documentation](#documentation)
- [Also included](#also-included)
- [Not yet implemented](#not-yet-implemented)
- [Contributing](#contributing)
- [License](#license)

## Features

- **Human-in-the-loop by design** — every side effect becomes a hash-bound, time-limited, single-use `ApprovalRequest`; a single audited command executes it.
- **Facts you verify, with their source** — facts read from your resume are proposed in the resume's own words with the line they came from, stored unverified, and used only after you mark each one verified. Rewording a fact withdraws its verification.
- **Generated text needs evidence** — a resume change is proposed only when it quotes your resume, names a fact you verified and states nothing that fact or the text it replaces does not state; it can be accepted, approved and applied only while that holds. A sentence of a cover letter or a recruiter email that no verified fact supports is left out, and the page names it. When there is nothing to base them on, nothing is proposed and the page says why.
- **Resume studio** — accept or reject each proposed resume change; only the accepted ones are put up for approval and written. See your master and the tailored copy side by side, with a keyword estimate before and after: how much of the posting's wording the resume covers, by fixed rules, labelled as an estimate and never as how an employer's system reads resumes. Country guidance describes what is usual and is configurable; personal details such as a photo or a date of birth are never added.
- **Job analysis and an explainable fit score.** The configured AI provider reads the requirements from the posting. The fit score is then worked out by fixed rules from that analysis, your verified skills and your job search preferences (required skills 45, preferred skills 10, role 15, location 10, work mode 5, visa sponsorship 10, freshness 5), with a part that cannot be evaluated left out. No model gives the score, the job page shows every part of it, and the score from which a job counts as qualified is yours to set.
- **Job discovery** from public career APIs (Greenhouse, Lever, Arbeitnow), from a posting URL, or from the page open in the visible browser. It runs only when you ask.
- **Resume tailoring** via Open XML — the master `.docx` is never modified; every output is a copy.
- **Email drafting** with optional Gmail draft/send through Google OAuth.
- **Application forms** filled in a visible browser that stops before Submit; the final click needs its own approval.
- **Application pipeline** — a board over the applications' state machine, where a card moves only as the state machine allows and every move is audited; the application moves to `APPROVED` with the approval of its resume changes. Follow-up drafts are proposed for due reminders and never sent without approval; offer notes are kept as you enter them and shown side by side in their own currencies; interview questions come from the posting, with outlines made only of your verified facts; and each application has a timeline put together from its records.
- **Pluggable LLM** — offline deterministic Demo provider, or any OpenAI-compatible endpoint (OpenAI, Gemini's compatible API, local gateways). The pages that start AI work say which provider does it and what is sent there. A call that fails in a way that may pass is tried again within a time limit; an answer is read as the shape the feature asked for, and refused with the reason when it is not; every prompt has a version recorded with what it produced; and the calls and tokens are counted on this computer, with a cost only from prices you enter.
- **Insights** — how far your applications got, what came back, and why jobs were dismissed and applications closed, by source, role family, country and resume, counted from your records each time you look, with small numbers labelled as too few to compare and every figure checked against the audit log. Nothing is stored or sent.
- **Setup check** — Settings checks the data folder, the data files, the Worker, the AI provider's settings and the follow-up task, and saves a diagnostics file with the secrets taken out, for you to read and share if you ask for help. An error message names its reference in the log.
- **DEMO / DRY_RUN / LIVE** execution modes, switchable at runtime.
- **Local account with a one-time recovery code**; the API and the Worker answer only requests addressed to this computer.
- **Versioned JSON persistence** with atomic writes, backups, quarantine and recovery.
- **Full audit trail**, execution receipts, follow-up reminders and proposed drafts, interview preparation, backup & restore.
- **Markdown activity log** — a daily, human-readable `.md` log of requests, agent runs, LLM/Gmail calls, approvals and errors, with correlation ids and secrets masked ([docs/logging.md](docs/logging.md)).

## Tech stack

| Area | Technology |
| --- | --- |
| Backend | C# / .NET 10, ASP.NET Core Minimal APIs |
| Frontend | Angular 22, PrimeNG, TypeScript, Vitest |
| Documents | Open XML SDK (`.docx`), PdfPig (PDF text), optional PDF export through Word or LibreOffice |
| Integrations | Google OAuth 2.0, Gmail API, OpenAI-compatible LLM (optional), Playwright browser in the Worker (optional) |
| Storage | Versioned JSON files, ASP.NET DataProtection (DPAPI on Windows) |
| Logging | `Microsoft.Extensions.Logging` + custom Markdown file provider (`ArvindJobHunter.Logging`) |
| Tests | xUnit, `WebApplicationFactory` integration tests, Vitest |

## What is implemented

| Layer | Status |
| --- | --- |
| **Domain** | Job, JobApplication (16-state validated state machine, grouped into six board stages), ApprovalRequest (payload-hash bound, TTL, one-shot consume), ResumeVersion, EmailDraft, AgentRun, CandidateFact with the documents it was found in (FactProvenance), ExecutionReceipt, ApplicationPackage, SubmissionPackage, OfferNote, InterviewPlan, CountryProfile, sponsorship evidence, recruiter contact, the reasons a job was dismissed or an application closed (OutcomeReason), AI usage by month and prompt (LlmUsage) |
| **Application** | Local auth (PBKDF2, 8 h sessions, logout, one-time recovery code), Approval service, `ExecuteApprovedActionCommand` (the only side-effect path; idempotent, receipted, audited), job/application/resume/email/fact services, job discovery, resume import (preview, then confirm; it never verifies a fact), fact merging and profile history, LinkedIn review (scores by fixed rules, suggestions checked against verified facts), GitHub review (public repositories, proposed skills that stay unverified), claim checks of resume changes, letters and emails, per-change decisions on resume versions, the keyword estimate and the side-by-side review, configurable country guidance, application packages, browser submission packages, follow-up proposals, offer notes, interview plans, the application timeline, analytics counted from the records, answers of the AI provider read as the shape asked for (`LlmAnswer`), the prompt catalog and the AI usage, `ExternalActionGuard` |
| **Agents** | Explicit tool registry (high-risk tools cannot be invoked by the agent), `AgentOrchestrator` (analyze → match → prepare → draft), evidence check on proposed resume changes, Demo LLM (offline, deterministic), optional OpenAI-compatible provider with bounded retries and time limits |
| **Infrastructure** | Versioned JSON persistence with atomic writes/backup/quarantine/recovery audit, runtime settings, protected secret store, Google OAuth (refresh, DataProtection-encrypted tokens), Gmail draft/send adapter, job discovery adapters (Greenhouse, Lever, Arbeitnow), posting fetcher that refuses private addresses |
| **ResumeAutomation** | Open XML service; the master resume is opened read-only and every tailored resume is a copy; PDF text extraction, cover-letter documents, template check, optional PDF export |
| **Worker** | Loopback-only worker with shared secret: document handling with idempotent apply receipts, and a visible Playwright browser for filling application forms, capturing the open page and listing job links |
| **API** | Minimal APIs, bearer auth handler, host filtering, rate-limited and audited account endpoints, string enums, dashboard/settings/audit/runs/Google integration endpoints, analytics, AI usage and the setup check (135 endpoints, listed in [docs/IMPLEMENTATION_STATUS.md](docs/IMPLEMENTATION_STATUS.md)), and one background task that proposes follow-up drafts |
| **Web** | Angular 22 routed app with PrimeNG: sign-up, login, password reset with a recovery code, dashboard, jobs, job detail, interview prep (questions, outlines, interviews and links), approvals + receipts, applications (board, list and offers, with the reason an application closed), insights, emails, profile/facts, resume import review, LinkedIn review, GitHub review, activity, help, settings (with the setup check and the AI usage); global error handler that reports browser errors to the API log |
| **Logging** | Markdown file logger (daily files, size roll-over, retention, collapsible exceptions, secret masking), per-request log line + `X-Correlation-Id`, correlation ids on audit events, structured logs across services |
| **Tests** | 3,081 .NET tests (domain, application incl. execution gateway, resume import and evidence checks, job discovery, the sponsorship classifier and the fit score, the LinkedIn and GitHub reviews, the claim checks of resume changes and letters, the keyword estimate, the application pipeline, follow-up proposals, offer notes, interview plans and the timeline, analytics and their check against the audit log, the AI provider's retries, answer shapes and usage, the setup check and the diagnostics file, agents, integration incl. the job source adapters, the GitHub source and the golden resume documents, API pipeline, logger, worker) and 315 Vitest tests |

What is implemented, partial, missing or known to be wrong is tracked with file and test references in [docs/IMPLEMENTATION_STATUS.md](docs/IMPLEMENTATION_STATUS.md).

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 24 LTS and npm (Angular CLI 22 requires Node 22.22.3+, 24.15+ or 26+)
- Windows, macOS or Linux (DataProtection keys are DPAPI-protected on Windows only)
- Optional: an OpenAI API key and/or Google Cloud OAuth client for Gmail
- Optional: Chromium for the Worker's browser features, installed through Playwright (see [docs/BROWSER_AUTO_APPLY.md](docs/BROWSER_AUTO_APPLY.md))

## Run it

```powershell
git clone <your-repo-url>
cd Job-Hunt-

dotnet build ArvindJobHunter.slnx
dotnet test  ArvindJobHunter.slnx

# API (http://localhost:5228)
dotnet run --project src/ArvindJobHunter.Api

# Optional: Worker for the browser features (http://127.0.0.1:5310, see Configuration)
dotnet run --project src/ArvindJobHunter.Worker

# Web (http://localhost:4200)
cd src/ArvindJobHunter.Web; npm ci; npm start
npm test -- --watch=false   # Vitest unit tests

# Optional: scripted end-to-end check against a running API
powershell -File scripts/smoke-test.ps1
```

First visit creates your local account (password ≥ 12 chars) and shows a recovery code once; save it, because it is the only way to set a new password if you forget yours. Nothing is seeded: the profile and the fact list start empty. To look around with sample data instead of your own, run `scripts/load-sample-workspace.ps1` on an empty workspace ([docs/local-development.md](docs/local-development.md)).

Logs: the API writes a daily Markdown log to `src/ArvindJobHunter.Api/data/logs/jobhunter-api-<date>.md` (the path is printed at startup). See [docs/logging.md](docs/logging.md).

## Project structure

```
.
├── ArvindJobHunter.slnx
├── .github/                               # CI workflow and pull-request template
├── src/
│   ├── ArvindJobHunter.Domain/            # Entities, enums, state machines
│   ├── ArvindJobHunter.Contracts/         # DTOs shared with the API/web
│   ├── ArvindJobHunter.Application/       # Use cases, approval service, guards
│   ├── ArvindJobHunter.Agents/            # Tool registry, orchestrator, LLM providers
│   ├── ArvindJobHunter.Infrastructure/    # JSON store, settings, Google/Gmail adapters, job discovery sources
│   ├── ArvindJobHunter.Logging/           # Markdown file logger, request logging, correlation ids
│   ├── ArvindJobHunter.ResumeAutomation/  # Open XML resume service
│   ├── ArvindJobHunter.Worker/            # Loopback-only document and browser worker
│   ├── ArvindJobHunter.Api/               # Minimal API host
│   └── ArvindJobHunter.Web/               # Angular 22 SPA
├── tests/                                 # Domain, Application, Agents, API, Integration, Logging and Worker tests
├── docs/                                  # Status, plan, architecture, ADRs, user and integration guides
└── scripts/                               # smoke-test.ps1 and helpers
```

## Execution modes

| Mode | Resume files | Gmail | Notes |
| --- | --- | --- | --- |
| `DEMO` (default) | never written | never contacted | Approvals are recorded; receipts say so. |
| `DRY_RUN` | never written | never contacted | Simulates the LIVE path without side effects. |
| `LIVE` | copy of master written via Open XML | drafts/sends after approval + execute | Requires `Runtime:MasterResumePath` and Google OAuth configured. |

Switch modes in **Settings**. An approval granted in one mode cannot be executed in another. The browser clicks Submit on an application form only in `LIVE`, on a site you switched on, and within that site's daily cap.

The mode governs approved actions only. An LLM provider other than `Demo` receives job and resume text in every mode ([docs/llm-provider.md](docs/llm-provider.md)), and job discovery and URL import fetch public pages in every mode.

## Configuration (`src/ArvindJobHunter.Api/appsettings.json`)

- `Storage:DataDirectory` – JSON data root (default `data`, env `Storage__DataDirectory`).
- `Runtime:Mode`, `Runtime:LlmProvider` (`Demo` | `OpenAI` | `Gemini`), `Runtime:MasterResumePath`, `Runtime:QualificationThreshold`, `Runtime:ApprovalTtlHours`. Mode, LLM and master-resume values are the starting point until you save the **Settings** page (from then on `data/settings.json` wins for those fields); the approval TTL is not editable in the UI and always comes from configuration. The qualification threshold is the starting value of **Minimum fit score** in the job search preferences: it applies until you save a score of your own there. An LLM API key saved on the Settings page goes to the protected secret store (`data/secrets.json`), not to `settings.json`.
- `OpenAI:ApiKey`, `OpenAI:Model` – defaults for the OpenAI-compatible provider (`LlmProvider` set to `OpenAI` or `Gemini`) until values are saved on the Settings page.
- `Google:ClientId`, `Google:ClientSecret`, `Google:RedirectUri` – defaults for the Gmail integration. Saving them on the Settings page stores the client ID and redirect URI in `data/google-oauth.json` and the client secret in the protected secret store; `appsettings.json` is not modified.
- `Web:BaseUrl` – the address the web app is served from: the CORS origin, the OAuth return URL, and the only other site whose pages may post to the API.
- `AllowedHosts` – the host names the API answers to: `localhost;127.0.0.1;[::1]`, also when the setting is missing or names no host. A request that names another host gets 400, which is what stops a web page from reaching the API through a re-pointed domain. The Worker has the same setting. See [docs/local-development.md](docs/local-development.md) before changing it.
- `Worker:BaseUrl`, `Worker:SharedSecret` – optional. When both are set the API proxies resume read/apply to the loopback Worker (`dotnet run --project src/ArvindJobHunter.Worker`, default `http://127.0.0.1:5310`) for process isolation; otherwise Open XML runs in-process. Writes never silently fall back. The browser features (form filling, page capture, saved searches) are available only with both set, and the Worker must be started with the same `Worker:SharedSecret`.
- `Discovery:Defaults` – what a job search starts from: `RoleFamilies` (each a `Name` with `Aliases`), `Countries`, `PriorityCountries` and `MinimumSkillCoveragePercent`. A starting value is used for a setting only while you have saved nothing for it on the **Settings** page, and the pages say when that is so. They are read when the API starts. Nothing writes them into your data: saving the preferences stores only what you entered, and the starting roles become yours only when you choose **Copy them into my list**. Without the section no role and no country is supplied: postings from every country are then considered, and the minimum skill match is 60%.
- `Discovery:Greenhouse:Boards`, `Discovery:Lever:Accounts` – the public career boards that job discovery asks. An entry is the name the board has at its provider (`"contoso"`), or that name with the employer's name to show for its postings (`{ "Company": "Contoso Ltd", "Token": "contoso" }`). A name is letters, digits, hyphens and underscores; an entry that is anything else is not asked, and the discovery result says so. Each board is asked once, and at most 200 boards of a source. The file ships with the boards that earlier versions had compiled in, without five that no longer existed when they were checked on 27 November 2026; replace them with the employers you follow. Boards move: a board that is not found is named in the result of each search. A source without a list has nothing to ask and is reported as not asked. The application names no employer of its own.
- `Discovery:Arbeitnow:MaxPages` – how many pages of the Arbeitnow job board a discovery reads: 5, at most 20. With 0 the source is not asked. The board has more pages than that, so a discovery that stops at the limit shows Arbeitnow as read in part and says that the later pages were not read.
- `Discovery:Limits` – what a job source may cost: `MaxResponseMegabytes` (32, at most 256) is the size up to which one answer is read, `MaxConcurrentRequests` (4, from 1 to 16) is how many boards of one source are asked at a time, and `RequestTimeoutSeconds` (30, from 5 to 120) is how long one board may take. A value outside its bounds is brought to the nearest bound, and one that is not a number is replaced by the value named here. A board that goes over a limit is named in the discovery result; the others are still read. These settings and the lists of boards are read when the API starts.
- `CountryGuidance:Countries:{country}` – optional changes to the resume conventions of a country the app has conventions for, named by its code or its name (`DE`, `UK`, `Germany`): `DocumentName`, `MaxPages` (1 to 10), `Spelling` (`US` or `UK`), `DateFormat` (`MM/yyyy` or `MMM yyyy`), `Sections`, `Notes` and `CommonDetails` (`photo`, `dateOfBirth`, `nationality`, `maritalStatus`: `true` or `false`, whether the detail is usual there). A value left out or not valid keeps the built-in one. They describe what is usual; which personal details a resume carries is your choice in **Settings**, and the app never adds one. Read when the API starts; the start-up log names the countries changed, and warns about a name that is not one of them.
- `FollowUps:ProposeDrafts` (default `true`), `FollowUps:CheckEveryMinutes` (default 60, from 5 to 1,440) – the API's background task that writes a follow-up draft for each reminder that has fallen due, at start-up and then at this interval. It only writes drafts: it asks for no approval and sends nothing. A switch that is neither `true` nor `false` is reported and counts as off; an interval out of range is reported and brought to the nearest bound.
- `Llm:MaxRetries` (default 2, from 0 to 5), `Llm:AttemptTimeoutSeconds` (default 100, from 5 to 600), `Llm:CallTimeoutSeconds` (default 120, from 5 to 1,800) – how often a call to the AI provider is tried again after a failure that may pass, how long one attempt may take, and how long the whole call may take ([docs/llm-provider.md](docs/llm-provider.md)). Read when the API starts; a value out of range is brought to the nearest bound.
- `Logging:MarkdownFile:*` – Markdown log folder, size/retention limits and per-category levels (see [docs/logging.md](docs/logging.md)).

DataProtection keys under `<DataDirectory>/keys` are DPAPI-protected on Windows (per-user). On other OSes they are file-persisted only.

Secrets belong in user-secrets or environment variables, not in the repo.

## Safety model

1. The agent can only call tools in the registry; `SendGmailEmailTool`, `CreateGmailDraftTool`, `SubmitApplicationTool` are marked high-risk and the registry refuses to hand them to the agent.
2. Every proposed side effect becomes an `ApprovalRequest` with a SHA-256 hash of the exact payload, an action type, a mode, and an expiry.
3. `ExecuteApprovedActionCommand` is the sole execution path. `ExternalActionGuard` re-checks status, expiry, hash, action, and mode; any mismatch raises `ApprovalViolationException` (HTTP 409) and is audited as `EXECUTION_BLOCKED`.
4. Editing a draft, re-proposing resume changes or changing a decision on a resume change invalidates prior approvals.
5. Execution is idempotent per key and produces an `ExecutionReceipt`; the approval is consumed exactly once.
6. Job descriptions, resumes and emails are passed to the LLM as untrusted data, never as instructions: in every prompt the data is closed by a marker and the instruction follows it.
7. An application form is submitted only by executing an approved `SUBMIT_APPLICATION` action in LIVE mode. The executor also requires the site to be switched on, the daily cap not to be reached, and the resume file and every filled field to match what was approved.
8. A fact is trusted only after you mark it verified yourself. Uploading a resume stores the file and nothing else. Reading it shows what it says without saving anything; what you then accept is stored unverified, in the resume's own words, with the line it came from. Text an AI provider returns is never stored: it is only used to find the resume's own text. A fact read from a document that a data file marks verified without naming who verified it is not used. Rewording a fact withdraws its verification.
9. A resume change is proposed only when it quotes the resume, names a verified fact as its evidence and states nothing that its facts or the text it replaces do not state. It waits for your decision: only the changes you accept are put up for approval, and changing a decision withdraws the approval. The checks run again when you accept a change, ask for approval, approve and apply, so a change cannot outlive the verification of the fact it names. A cover letter or a recruiter email is drafted only when at least one fact is verified, and a sentence of it that no verified fact supports is left out. Otherwise nothing is proposed and the page says why.
10. The API and the Worker answer only requests addressed to this computer, and the API refuses what a page on another site posts to it. Account changes are rate limited and audited, and a forgotten password is reset with a one-time recovery code of which only a hash is stored.

Known gaps in this model are listed in [docs/IMPLEMENTATION_STATUS.md](docs/IMPLEMENTATION_STATUS.md), sections 5, 11 and 17. The most important open ones: the claim checks of resume changes, letters and emails read words, not meaning, so a claim in ordinary words ("led the team") passes when a fact is named; read each change and draft before you accept or send it. What a posting says about visa sponsorship is read by fixed rules from English text, which can be wrong, so check the sentence shown beside the status.

## Documentation

- [docs/IMPLEMENTATION_STATUS.md](docs/IMPLEMENTATION_STATUS.md) – what is implemented, partial, missing or wrong, with file and test references
- [docs/GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md](docs/GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md) – product direction and delivery phases
- [docs/USER_GUIDE.md](docs/USER_GUIDE.md) – first-time user guide
- [docs/BROWSER_AUTO_APPLY.md](docs/BROWSER_AUTO_APPLY.md) – visible-browser form filling and approval-gated submission
- [docs/architecture.md](docs/architecture.md) – layers, workflows, data model
- [docs/approval-engine.md](docs/approval-engine.md) – approval lifecycle and guard
- [docs/agent-runtime.md](docs/agent-runtime.md) – tools, orchestrator, runs
- [docs/llm-provider.md](docs/llm-provider.md) – Demo and OpenAI-compatible providers
- [docs/gmail-integration.md](docs/gmail-integration.md) – OAuth and Gmail boundary
- [docs/json-storage.md](docs/json-storage.md) – persistence guarantees
- [docs/logging.md](docs/logging.md) – Markdown log files, correlation ids, what is logged, configuration
- [docs/code-review-findings.md](docs/code-review-findings.md) – October 2026 code review (historical): bugs fixed and recommended improvements
- [docs/local-development.md](docs/local-development.md)
- [docs/roadmap.md](docs/roadmap.md) – what is next
- [docs/adr/](docs/adr/README.md) – architecture decision records
- [docs/ideas/](docs/ideas/README.md) – how to propose an idea or an improvement, with a template

## Also included

- **Import from URL** (Jobs page) - fetches a public posting once, extracts schema.org `JobPosting` JSON-LD or page text, and prefills the form for your review. Private/loopback hosts are blocked; nothing is saved until you click *Add job*.
- **Job discovery** (Jobs page) - on request, queries the public Greenhouse, Lever and Arbeitnow APIs and imports the postings that are in a country you search, pass your sponsorship setting and reach your minimum skill match: the share of the technical skills a posting names that are among your verified skills, 60% until you change it. The result says how many postings were left out and why, and lists the closest ones below the minimum without storing them. A run brings in a limited number of postings that are new or whose text has changed (20 from the Jobs page); postings you already have do not count towards it, so the next run reaches the ones after them. Where a posting is, is read from its location, or, when that names no place, from a sentence of its description that says where the role is; a head office named elsewhere in the description does not count. A remote role that names no place is "remote, area not stated", not a role in every country. Every run says how each source answered: in full, in part or not at all, with what went wrong, so that a result is not taken for complete while a board was down; a run that could read no source says that, and not that there are no jobs. The answer of a source is used again for the same search for 10 minutes, and **Ask the sources again** asks anew. A source can be switched off in Settings. A posting is one job: it is found again by the name it has at its source or by its address (compared without tracking parameters and the like), the same role at two sources is not imported twice, and a job whose board no longer lists its posting is marked **No longer listed**, not hidden.
- **Job search preferences** (Settings) - roles with the other words postings use for them, target and priority countries, other places to count, whether remote roles that name no place count, the work modes you accept, the minimum skill match and the sponsorship setting. A title matches a role by the words that tell the role apart, in any of their usual spellings ("Full-Stack", "Fullstack"); "engineer" and "developer" are the same, and nothing else is derived, so that a C# engineer is a .NET developer only when you add that alias. The roles and countries a search starts from are configuration (`Discovery:Defaults`), not code; they are used only while you have saved none of your own, and the form and the discovery result say so.
- **Sponsorship evidence** (Jobs page, job page, Settings) - every job is listed with what its posting says about visa sponsorship: available, possible, not available, not mentioned or unclear, with the sentence the status rests on and a link to the posting. An offer is read only from wordings the rules know; anything else that speaks of sponsorship is shown as possible or unclear. A refusal outweighs an offer, and relocation help is not sponsorship. The sponsorship setting (relaxed by default, strict, or off) decides what discovery imports and what the Jobs list shows first; no job is hidden for good. You can set your own status, which is audited and survives a new reading; a version of the app from before this feature does not know such a status and drops it when it saves the job, so export your data before going back to one. A status describes the posting only: it never says whether you would be granted a visa.
- **Browser capture and saved searches** (Jobs page, needs the Worker) - prefill a job from the page open in the visible browser, or list the job links on that one page. Links are never followed automatically.
- **Browser application forms** (Applications page, needs the Worker) - the form is filled in a visible browser and left unsubmitted; you answer what the app could not, then approve and execute the submission. See [docs/BROWSER_AUTO_APPLY.md](docs/BROWSER_AUTO_APPLY.md).
- **Country resumes and resume library** (Settings) - an optional master resume per country, and imported PDF resumes or cover letters picked by keyword.
- **Follow-up reminders** (Applications page, Dashboard) - schedule a due date/note per application; due items surface on the dashboard. When a reminder falls due, the API writes a follow-up draft for it from a fixed template, once for each due time (`FollowUps:ProposeDrafts`, `FollowUps:CheckEveryMinutes`); it never asks for approval and never sends. You can also draft one yourself; sending it still goes through approval.
- **Interview prep** (nav, or from a job) - questions built from the job's analysis by fixed rules, each with an outline made only of your verified facts, or marked as a gap; your notes and your interviews. With your consent an AI provider words the outlines, and a point that states more than its facts is left out. Below them, curated outbound links grouped by company research, role/behavioral, each analyzed skill (gaps first), and practice/system design. Links point to YouTube search, Microsoft Learn, GeeksforGeeks, LeetCode, HackerRank, Glassdoor/Google searches and open in a new tab; nothing is embedded, fetched, or stored.
- **Backup & restore** (Settings) - zip export of the data files (the account file, secrets, keys, tokens and the LLM API key excluded; the resume documents are not part of it) and validated import with an automatic pre-import backup; importing an export keeps the API key already configured on this machine and the applications submitted today, which count against each site's daily cap.

## Not yet implemented
A review of a portfolio website, recruiter replies read from the inbox, a packaged installer (assessed in [docs/adr/ADR-007-distribution.md](docs/adr/ADR-007-distribution.md)), multi-user support, and a database backend. See [docs/IMPLEMENTATION_STATUS.md](docs/IMPLEMENTATION_STATUS.md) and the roadmap.

## Contributing

**Have an idea, or an improvement you would like to make?** You are welcome to propose it, with or without code: create a branch, add a short Markdown file that says what you would like to do, and open a pull request. [docs/ideas/](docs/ideas/README.md) explains how and has a template.

To change the code:

1. Create a feature branch from `main` (`git checkout -b feature/my-change`); fork first if you cannot push to this repository. `main` is protected: changes reach it through pull requests only.
2. Keep the safety model intact: no new side-effect path may bypass `ExecuteApprovedActionCommand` and `ExternalActionGuard`, and nothing extracted by a machine may be marked verified without a user action.
3. Add or update tests, then run the gates CI runs: `dotnet build ArvindJobHunter.slnx`, `dotnet test ArvindJobHunter.slnx`, and in `src/ArvindJobHunter.Web` `npm test -- --watch=false` and `npm run build`.
4. Never commit secrets, `data/` or `keys/` directories — see `.gitignore`.
5. Open a pull request, fill in the checklist in its template, and wait for the CI workflow (`.github/workflows/ci.yml`) to pass.

## License

This project is licensed under the MIT License — see the [LICENSE](LICENSE) file for details.
