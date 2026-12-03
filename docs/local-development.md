# Local Development Guide

## 1. Purpose

This guide describes the standard local development workflow for ArvindJobHunter. It covers prerequisites, backend and frontend startup, local data behavior, smoke testing, and secret management expectations.

---

## 2. Prerequisites

The recommended local development environment includes:

- .NET 10 SDK
- Node.js 24 LTS (Angular CLI 22 needs Node.js 22.22.3 or later, 24.15 or later, or 26)

Microsoft Word is not required for the current local workflow because resume automation uses Open XML in the present implementation path. Word or LibreOffice is needed only to export a tailored resume as PDF. Chromium, installed through Playwright, is needed only for the browser features and for the Worker's browser tests (see [BROWSER_AUTO_APPLY.md](BROWSER_AUTO_APPLY.md)).

---

## 3. Backend Development Workflow

Use the following commands from the repository root:

```powershell
dotnet build ArvindJobHunter.slnx
dotnet test ArvindJobHunter.slnx
dotnet run --project src/ArvindJobHunter.Api
dotnet run --project src/ArvindJobHunter.Worker
```

Expected local endpoints:

- API: `http://localhost:5228`
- Worker (optional): `http://127.0.0.1:5310`

The worker is optional unless the development scenario requires worker-based capabilities. The API uses it only when both `Worker:BaseUrl` and `Worker:SharedSecret` are configured, with the same secret on the Worker.

Both hosts answer only requests whose `Host` header names this computer. `AllowedHosts` is `localhost;127.0.0.1;[::1]` in `src/ArvindJobHunter.Api/appsettings.json` and `src/ArvindJobHunter.Worker/appsettings.json`. A request that names any other host is answered with 400 before authentication runs. This is what stops a web page from reaching the API through a domain that is re-pointed at 127.0.0.1 (DNS rebinding). When the setting is missing or names no host, the same three names apply; the framework on its own would answer every host then. To reach the API under another name on purpose, add that name, for example with the environment variable `AllowedHosts=localhost;127.0.0.1;[::1];myhost`. `*`, `0.0.0.0` and `[::]` each stand for every host and switch the check off; the API and the Worker then log a warning at every start.

The API also refuses, with 403, a request that is not a GET, HEAD or OPTIONS and whose `Origin` header names another site than the web app (`Web:BaseUrl`) or the API itself. A browser adds that header to what a page posts, so a page on another site cannot use up the limit on sign-in attempts. A script, `curl` or a test sends no `Origin` header and is not affected. If you serve the web app from another address, set `Web:BaseUrl` to it.

If `dotnet build` stops with `NU1301`, a package source configured on your machine (not in this repository) could not be reached. Either fix that source, or run `dotnet restore ArvindJobHunter.slnx --ignore-failed-sources` followed by `dotnet build ArvindJobHunter.slnx --no-restore`.

The API host runs one background task: it proposes follow-up drafts for reminders that have fallen due, at start-up and then at a fixed interval (`FollowUpProposalHostedService`). It only writes drafts; it asks for no approval and sends nothing. Two settings in `src/ArvindJobHunter.Api/appsettings.json` control it, and can be set as environment variables like any other (`FollowUps__ProposeDrafts=false`):

| Setting | Default | Meaning |
|---|---|---|
| `FollowUps:ProposeDrafts` | `true` | Whether the task runs. A value that is neither `true` nor `false` is reported at start-up and counts as `false`. |
| `FollowUps:CheckEveryMinutes` | `60` | Minutes between checks, from 5 to 1,440. A value outside that range is reported and the nearest allowed value is used; a value that is not a whole number is reported and 60 is used. |

The start-up log says whether the task runs, and how often.

---

## 4. Frontend Development Workflow

## Logs

The API writes a Markdown log per day to `<data directory>/logs/jobhunter-api-<yyyy-MM-dd>.md`; the worker writes `src/ArvindJobHunter.Worker/logs/jobhunter-worker-<yyyy-MM-dd>.md`. Open them with VS Code's Markdown preview. Each API response has an `X-Correlation-Id` header that you can search for in the log. Details and settings: [logging.md](logging.md).

Note: `dotnet build ArvindJobHunter.slnx` also builds the Angular app (`npm run build`) through the web project. Run `npm ci` in `src/ArvindJobHunter.Web` first so that build uses the locked dependency versions.

## Frontend

```powershell
cd src/ArvindJobHunter.Web
npm ci
npm start
npm test -- --watch=false
npm run build
```

Expected local endpoint:

- Frontend: `http://localhost:4200`

The frontend expects the backend API to be available on the configured API base URL, which is typically `http://localhost:5228` for local development.

---

## 5. Local Data and Storage Behavior

The application currently uses JSON-based local persistence.

- Default data directory: `./data` under the API content root
- Override setting: `Storage__DataDirectory`

Nothing is seeded: a fresh data directory has no account, profile, facts or jobs, and the app opens on the sign-up page. To start again from that state, stop the application, remove the data directory and start it again.

Sample data is loaded only on request, by `scripts/load-sample-workspace.ps1`. Create the account in the app, keep DEMO mode, then run the script; it asks for the account, or takes `-Token`. It uploads the resume of a fictional "Sample Candidate", runs the same import preview and confirmation as the app, with the built-in rules whatever provider is selected, and adds two jobs. It refuses to run when the mode is not DEMO or when anything has been entered in the workspace: a profile, a fact, a master or country resume, a resume library entry, a job or a job search preference. It never verifies a fact. Sample facts carry the source `master-sample-resume.docx` and sample jobs the source `SAMPLE`. Use a data directory of its own for it and delete that directory afterwards.

Related document:

- `docs/json-storage.md`

---

## 6. Runtime Mode Expectations

The default local mode is `DEMO`.

The execution mode decides what happens when an approved action is executed. In `DEMO` and `DRY_RUN`, execution records a receipt and nothing else: no document is written, Gmail is not contacted and no form is submitted. `LIVE` performs the action.

The mode does not switch off other outbound requests. These happen in every mode when the feature is used:

- job discovery and import from a URL fetch public job pages and feeds
- the visible browser opens the pages you ask it to
- an LLM provider other than `Demo` receives job text, the names of verified facts and resume text (see `docs/llm-provider.md`)
- connecting a Google account contacts Google

Those are the backend's only outbound clients. The web page itself loads its fonts and icons from Google Fonts on every load.

`DRY_RUN` and `LIVE` should be enabled intentionally and only when the related setup is understood.

Related documents:

- `docs/approval-engine.md`
- `docs/llm-provider.md`

---

## 7. End-to-End Smoke Testing

A local smoke test script is available for validating the primary workflow.

Run:

```powershell
powershell -File scripts/smoke-test.ps1
```

With the API running, this script validates a representative end-to-end path including:

- local account creation or login
- on a fresh install: loading the sample workspace, then verifying the sample skills the way a user would
- job creation
- analyze and prepare workflow execution, with the evidence of the proposed resume change
- accepting each proposed change, and asking for approval of the accepted ones
- approval enforcement before execution
- approval and execution behavior, and the application moving to `APPROVED` with the approval
- idempotency checks
- the moves the board may offer (`GET /api/applications/transitions`)
- dismissing a job with a reason from its list, and the refusal of a reason the list does not have
- the Insights figures of this run's jobs, and that every move in their histories has its audit event and every audit event its move (`GET /api/analytics`)
- the setup check: no failure of the data folder or the data files (`GET /api/diagnostics`)
- audit coverage
- logout flow

A resume change needs a master resume and verified facts, so on a data directory that has neither the script loads the sample workspace first. Every check stops the script with an error when it does not hold, so a run that ends with "smoke test passed" has proved each of them: 401 without a session and after signing out, evidence on every proposed change, no approval right after preparing and 409 for asking before any change is accepted, the application waiting for approval once it is asked for, 409 for an execution before the approval, the application at `APPROVED` after the approval and after the execution, the result of the execution, the same receipt for a repeated key, and the moves allowed from `APPROVED`. It also stops when no resume change is proposed, because there is then no approval to test.

The script signs up, or signs in as, a fixed test account and adds a job on every run. Point the API at a throw-away data directory first (`$env:Storage__DataDirectory`); against a data directory that already has a different account, the sign-in fails.

---

## 8. Continuous Integration

`.github/workflows/ci.yml` runs on every pull request and on pushes to `main`: `npm ci`, the Vitest suite, the Angular build, `dotnet build`, the .NET tests (with Chromium installed so the Worker's browser tests run), a NuGet vulnerability check and `npm audit`. After the tests, a smoke-test step starts the API built by the run, in DEMO mode with the Demo provider and on a fresh data directory, waits for `/health`, and runs `scripts/smoke-test.ps1` against it; the API is stopped afterwards whatever the result. Run the same commands locally before opening a pull request.

The Angular CLI's usage analytics are switched off for this workspace (`"cli": { "analytics": false }` in `angular.json`), so neither a build nor CI asks about them or sends any. The app itself sends no telemetry ([ADR-010](adr/ADR-010-no-telemetry.md)).

### AI provider calls

How long a call to the AI provider may take, and how often a failure that may pass is tried again, is configuration (`appsettings.json` or environment variables such as `Llm__MaxRetries`):

| Setting | Default | Meaning |
|---|---|---|
| `Llm:MaxRetries` | `2` | Attempts made again after a `408`, `429` or `5xx` answer (but `501` and `505`), no answer in time, or no connection (0 to 5). |
| `Llm:AttemptTimeoutSeconds` | `100` | How long one attempt may take (5 to 600). |
| `Llm:CallTimeoutSeconds` | `120` | How long a call may take, its attempts and the waits between them included (5 to 1800). |

Values outside the bounds are brought within them. See [llm-provider.md](llm-provider.md) for what is tried again and what is counted.

---

## 9. Secret and Configuration Management

Use either:

- `dotnet user-secrets` for development
- environment variables for local overrides and testing

Typical sensitive values include:

- `OpenAI:ApiKey`
- `Google:ClientId`
- `Google:ClientSecret`
- `Worker:SharedSecret`

Do not commit real secrets to source control.

---

## 10. Recommended Local Development Sequence

1. build the solution
2. run tests
3. start the backend API
4. start the optional worker if needed
5. start the Angular frontend
6. verify the UI loads and the API responds
7. run the smoke test when end-to-end validation is required

---

## 11. Related Documentation

- `docs/IMPLEMENTATION_STATUS.md`
- `docs/STARTUP_GUIDE.md`
- `docs/architecture.md`
- `docs/json-storage.md`
- `docs/approval-engine.md`
- `docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md`

---

## 12. Summary

The standard local development workflow is centered around a .NET 10 API, an Angular frontend, optional worker execution, and JSON-based local persistence. Developers should keep local secrets out of source control and use Demo mode by default unless a scenario explicitly requires more advanced runtime behavior.
