# Implementation status

Phase 0 rebaseline of the repository against the [Global Career Agent plan](GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md). Every status below was checked against source, tests or a live run. Nothing is taken from older documentation.

| | |
|---|---|
| Baseline commit | `808da83` on `main` ("Arvind/analyze all jobs (#14)") |
| Measured | 21–23 November 2026 on Windows 11, .NET SDK 10.0.402, Node 24.18.1, npm 11.16.0 |
| Scope | 10 source projects, 7 test projects, the Angular app, scripts and docs |
| Since the baseline | Phase 1 is implemented, has been reviewed and verified (sections 10.5 and 11.6), and is committed on the branch `arvind-tatpudi-global-career-agent`, one commit per step. It consists of PR 1, candidate facts and resume import trust ([section 10](#10-phase-1-pr-1-candidate-facts-and-resume-import-trust)), and the rest of the phase ([section 11](#11-phase-1-the-rest-of-the-phase)). [Section 12](#12-phase-2-file-level-plan) was the plan for Phase 2. Phase 2 is built, reviewed and verified ([section 13](#13-phase-2-as-built)) and is committed on the same branch, one commit per step. [Section 14](#14-phase-3-file-level-plan) was the plan for Phase 3. Phase 3 is built, reviewed and verified ([section 15](#15-phase-3-as-built)) and is committed on the same branch, one commit per step. [Section 16](#16-phase-4-file-level-plan) was the plan for Phase 4. Phase 4 is built, reviewed and verified ([section 17](#17-phase-4-as-built)) and is committed on the same branch, as two commits. [Section 18](#18-phase-5-file-level-plan) was the plan for Phase 5. Phase 5 is built, reviewed and verified ([section 19](#19-phase-5-as-built)) and is committed on the same branch, as two commits. [Section 20](#20-phase-6-file-level-plan) was the plan for Phase 6. Phase 6 is built, reviewed and verified ([section 21](#21-phase-6-as-built)) and is committed on the same branch, as two commits. No phase is pushed yet: this computer has no GitHub login for the repository. Sections 2 to 9 describe the baseline unless a line says otherwise. |

**Reading the references.** Code paths are relative to `src/ArvindJobHunter.<Project>/`, so `Application/Features/JobService.cs` means `src/ArvindJobHunter.Application/Features/JobService.cs`. Tests are written `Suite · Class.Method`, where the suite is a project under `tests/` (`Api.Tests` is `tests/ArvindJobHunter.Api.Tests`). Line numbers (`L92`) refer to the baseline commit.

**Status words.**

- **Implemented**: works as the plan describes and is covered by tests.
- **Partial**: exists, but is narrower than the plan.
- **Missing**: no code.
- **Risky**: exists, but breaks a product rule or its own documentation. It needs a change, not an extension.

## 1. Summary

1. **The baseline is green.** 312 .NET tests and 28 Vitest tests pass, and the full solution builds, including the Worker and the Angular app. The only build failure is caused by a NuGet feed configured on the development machine, not by the repository (section 2.2).
2. **The approval-first kernel is implemented and well tested.** Approvals are bound to a payload hash, an action, a mode and an expiry. They are consumed once, and every execution goes through `ExecuteApprovedActionCommand` and `ExternalActionGuard`.
3. **The trust gap named in the plan is real, and wider than one line.** CV import marks extracted facts verified, overwrites the profile, deletes earlier CV facts, and turns keywords found in the CV into verified preferences. A nine-line sample CV produced ten verified facts, two of them certifications the CV does not contain (section 6). **Closed by Phase 1, PR 1 (section 10).**
4. **Generated resume text is not required to carry evidence.** On a fresh install with no verified facts, "Prepare application" proposed a resume change with an empty evidence list and the invented phrase "verified experience in modern .NET technologies", and requested approval for it (R3). **Closed by Phase 1 (section 11.1).**
5. **Job discovery and browser apply exist.** The README and roadmap said they did not. Discovery is hard-wired for a sponsorship-required search: sponsorship is always required, the 60% skill threshold is a constant, and the default Jobs list hides every job that does not mention sponsorship, including jobs the user adds by hand (R5). The sponsorship check itself can read a refusal as an offer (R6). **Closed by Phase 2 (section 13).**
6. **Missing entirely:** LinkedIn profile audit, GitHub and portfolio review, ATS keyword estimate, per-edit accept/reject, Kanban board, offer tracker, funnel analytics. **The LinkedIn and GitHub reviews are built in Phase 3 (section 15); a portfolio website is not read. The keyword estimate and per-edit accept/reject are built in Phase 4 (section 17). The board, the offer notes and the rest of the pipeline are built in Phase 5 (section 19). Funnel analytics is built in Phase 6 (section 21).**
7. **First-run seeding of the author's profile is already gone** and has a regression test. Some author-specific strings remain (R21). **Removed in Phase 1 (section 11.3).**
8. **Security has improved since the October review.** Secrets are in a protected store and password reset needs the current password. Still open: host filtering is off (R4), account setup is not rate limited and authentication changes are not audited (R12). **All three closed by Phase 1 (section 11.4).**
9. **There was no CI.** Phase 0 adds a workflow and a pull-request template (section 7).

## 2. Baseline

### 2.1 Commands and results

| # | Command | Result |
|---|---|---|
| 1 | `npm ci` in `src/ArvindJobHunter.Web` | Passed. 815 packages. |
| 2 | `dotnet build ArvindJobHunter.slnx` | **Failed on this machine.** Restore error NU1301 in 12 projects: a user-level NuGet source returns 401. See 2.2. |
| 3 | `dotnet restore ArvindJobHunter.slnx --ignore-failed-sources` | Passed. All 16 .NET projects restored from nuget.org. |
| 4 | `dotnet build ArvindJobHunter.slnx --no-restore` | Passed. 0 errors, 43 warnings: 16 from the unreachable feed, 25 npm advisories reported by the JavaScript SDK, plus `CS8604` (`JobDiscoveryService.cs` L332) and `CA1416` (`OfficeDocumentExporter.cs` L71). |
| 5 | `dotnet test ArvindJobHunter.slnx --no-build` | **312 passed**, 0 failed, 0 skipped, in 47 s. |
| 6 | `npm test -- --watch=false` | **28 passed** in 7 spec files. |
| 7 | `npm run build` | Passed. Initial bundle 789 kB raw, 182 kB estimated transfer. |
| 8 | `dotnet list <project> package --vulnerable --include-transitive` for each of the 16 `.csproj` files, nuget.org only | No vulnerable NuGet packages. |
| 9 | `npm audit` | 25 advisories. See 2.3. |
| 10 | API started on an empty data directory, then `scripts/smoke-test.ps1` | **Failed** at `GET /api/candidate-profile` (404). Fixed in Phase 0. See 2.2. |
| 11 | `curl -H "Host: evil.example:5228" http://127.0.0.1:5228/api/auth/status` | 200. The API accepts any `Host` header (R4). |
| 12 | A scratch console program calling `JobDiscoveryService.EvaluateSponsorship` with seven sample sentences | "We do not provide visa sponsorship" is classified `MENTIONED` (R6). |
| 13 | A nine-line sample CV uploaded to the same throw-away API, then uploaded again after edits | Ten facts, all verified, no `FACT_VERIFIED` audit event (section 6). |
| 14 | `dotnet test ArvindJobHunter.slnx --no-build` with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, after the Phase 0 changes | **312 passed.** See 2.2, "Culture". |

.NET tests per suite: Domain 71, Application 78, Agents 15, Integration 54, Logging 42, Api 32, Worker 20.

**The Worker is in the build and test path.** `ArvindJobHunter.slnx` lists the Worker and `Worker.Tests`, and `Worker.Tests` references the Worker, so both `dotnet build` and `dotnet test` on the solution compile it. The solution also builds the Angular app through `ArvindJobHunter.Web.esproj`, which runs `npm run build`.

### 2.2 Failures and caveats

- **NuGet restore depends on the machine's feeds.** The repository `nuget.config` adds nuget.org but does not clear inherited sources, so a user-level source is also queried. On the development machine that source rejects unauthenticated requests and restore fails. It also means a package could in principle be resolved from a feed the project never chose. CI is unaffected. Proposed fix (decision D7): add `<clear />` and package source mapping.
- **The smoke test assumed seeded data.** `scripts/smoke-test.ps1` read the candidate profile, which no longer exists on a fresh install, and stopped there. Phase 0 makes the script tolerate a missing profile and use a new idempotency key on each run; with the fixed key it had, a second run replayed the first run's receipt. The rest of the flow was run by hand against the same instance and behaved as documented: executing before approval returns 409, the receipt is idempotent, and the token is rejected after logout.
- **Worker browser tests can pass without running.** The four tests in `Worker.Tests · LocalFormAdapterTests` return early when Chromium is not installed (L59, L75, L97, L111). On this machine Chromium revision 1243 was installed, so they ran. CI installs it explicitly.
- **The PDF export test can pass without running.** `IntegrationTests · OfficeDocumentExporterTests.ExportsPdfWithHash_WhenAnEngineIsInstalled` returns early when neither Word nor LibreOffice is installed (L30). Word is installed on this machine, so it ran here. The CI runner has neither, so PDF export is not exercised in CI.
- **Culture.** The measuring machine uses the `en-IN` culture and CI uses `en-US`. The .NET suite was also run with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` and all 312 tests passed (row 14), which makes a failure in CI caused by number or date formats unlikely. The time zone differs too (UTC+05:30 here, UTC in CI) and could not be varied locally.

### 2.3 Dependency audit

| Ecosystem | Result |
|---|---|
| NuGet | Clean. Nine packages have newer versions, none flagged. |
| npm, runtime dependencies (`--omit=dev`) | 2 high: `@angular/router` 22.0.0–22.2.0 (three denial-of-service advisories that apply to server-side rendering, which this app does not use) and `zod` below 4.6.6. |
| npm, all dependencies | 25 advisories: 4 critical, 11 high, 9 moderate, 1 low. All are in build tooling and all have a non-breaking fix through `npm audit fix`. |

`@angular-devkit/build-angular` (the deprecated Webpack builder) is a direct dev dependency but `angular.json` only uses `@angular/build`, which is installed transitively. Replacing the former with the latter removes most of the Webpack-related advisories.

## 3. Inventory

### 3.1 API endpoints

96 endpoints in `Api/Endpoints/*.cs` and `Api/Program.cs` at the baseline. 87 require a session token; 9 are anonymous. The OpenAPI document is served in Development only. Phase 1 adds four that require a token (100 in total), marked below. The later phases list the endpoints they add in their own sections (13.3, 15.4, 17.6, 19.4 and 21.4) and do not change this table: after Phase 4 the API has 116 endpoints, after Phase 5 it has 128, after Phase 6 it has 135.

| Group | Count | Endpoints |
|---|---|---|
| `/api/auth` | 7 | Anonymous: `GET status`, `POST setup`, `POST signup`, `POST reset-password`, `POST login`, `POST logout`. With a token: `POST recovery-code` (Phase 1). At the baseline `signup`, `reset-password` and `login` were limited to 10 requests a minute per address and `setup` was not; since Phase 1 `setup` and `recovery-code` are limited too. |
| `/api/candidate-profile` | 2 | `GET`, `PUT` |
| `/api/candidate-profile/facts` | 6 | `GET`, `POST`, `PUT {id}` (Phase 1), `POST {id}/verify`, `POST {id}/invalidate`, `DELETE {id}` |
| `/api/candidate-profile/import` (Phase 1) | 2 | `POST preview` (`?builtInRulesOnly=true` reads the resume without the configured model), `POST confirm` |
| `/api/jobs` | 15 | `GET` (`?all=true` for every job), `GET skill-demand`, `GET {id}`, `POST`, `POST import-preview`, `POST discover`, `POST {id}/analyze`, `POST {id}/prepare`, `POST {id}/recruiter-email`, `PUT {id}/recruiter-contact`, `GET {id}/interview-prep`, `PUT {id}/country`, `GET {id}/country-profile`, `POST {id}/dismiss`, `DELETE {id}` |
| `/api/approvals` | 6 | `GET`, `GET {id}`, `POST {id}/approve`, `POST {id}/reject`, `POST {id}/execute`, `GET receipts` |
| `/api/applications` | 11 | `GET`, `GET {id}`, `POST {id}/transition`, `GET {id}/review`, `GET {id}/packages`, `POST {id}/packages`, `GET statuses`, `GET follow-ups/due`, `PUT {id}/follow-up`, `DELETE {id}/follow-up`, `POST {id}/follow-up-email` |
| `/api/submissions` | 5 | `GET`, `GET {id}`, `POST jobs/{jobId}/prepare`, `POST {id}/answers`, `GET {id}/screenshot` |
| `/api/sites` | 2 | `GET`, `PUT` |
| `/api/browser` | 8 | `POST open`, `GET downloads`, `POST downloads/import`, `POST capture-job`, `GET resume-library`, `GET searches`, `PUT searches`, `POST links` |
| `/api/resumes` | 5 | `GET`, `GET {id}`, `GET {id}/preview`, `POST {id}/request-approval`, `PUT {id}/template` |
| `/api/emails` | 7 | `GET`, `GET {id}`, `POST`, `PUT {id}`, `POST {id}/request-approval`, `POST {id}/request-document-approval`, `DELETE {id}` |
| `/api/settings` | 8 | `GET`, `PUT`, `GET job-search-preferences`, `PUT job-search-preferences`, `GET google-oauth`, `PUT google-oauth`, `POST master-resume`, `DELETE country-resumes/{country}` |
| `/api/data` | 2 | `GET export`, `POST import` |
| `/api/integrations/google` | 4 | `GET status`, `GET authorize`, `GET callback` (anonymous), `POST revoke` |
| `/api/integrations/gmail` | 4 | `GET labels`, `GET messages`, `GET messages/search`, `GET messages/{id}`. Not called by the web app. |
| Read models | 4 | `GET /api/agent-runs`, `GET /api/agent-runs/{id}`, `GET /api/audit-logs`, `GET /api/dashboard` |
| Diagnostics | 2 | `POST /api/client-logs` (anonymous, 30 a minute), `GET /health` (anonymous) |

### 3.2 Worker endpoints

12 endpoints in `Worker/Program.cs`. The Worker listens on loopback only and every request except `/health` must carry the shared secret.

`GET /health`, `POST /resume/read`, `POST /resume/apply`, `POST /resume/export-pdf`, `POST /apply/prepare`, `POST /apply/bind`, `POST /apply/submit`, `DELETE /apply/{sessionId}`, `POST /browser/open`, `GET /browser/downloads`, `POST /browser/capture`, `POST /browser/links`.

The API only uses the Worker when both `Worker:BaseUrl` and `Worker:SharedSecret` are configured (`Infrastructure/Resume/WorkerResumeDocumentService.cs`, `WorkerOptions.Enabled`). Without them, documents are handled in-process and the browser features are unavailable: the `/api/browser` endpoints that drive the browser (`open`, `capture-job`, `links` and `downloads/import`) answer 503, and preparing a submission answers 409.

### 3.3 Job discovery sources

| Source | Endpoint | Configuration |
|---|---|---|
| Greenhouse | `boards-api.greenhouse.io/v1/boards/{token}/jobs?content=true` | 26 boards hard-coded in `Infrastructure/Jobs/SupportedCareerBoards.cs` |
| Lever | `api.lever.co/v0/postings/{account}?mode=json` | 6 accounts hard-coded in the same file |
| Arbeitnow | `www.arbeitnow.com/api/job-board-api?page=N` | First 5 pages |

All three are always registered (`Infrastructure/DependencyInjection.cs`). There is no per-source switch, the sources are queried one after another with a 20-second timeout per request, and none has a test. **Since Phase 2** (section 13.1, step 2.5) the boards are configuration (`Discovery:Greenhouse:Boards`, `Discovery:Lever:Accounts`, `Discovery:Arbeitnow:MaxPages`, `Discovery:Limits`), each source can be switched off in Settings, they are asked side by side within limits, each reports how it answered, and `IntegrationTests · JobSourceTests` tests each of them.

### 3.4 Settings

| Where | Keys |
|---|---|
| `Api/appsettings.json` | `Storage:DataDirectory`, `Web:BaseUrl`, `Runtime:*` (mode, LLM provider, model, base URL, master resume path, `QualificationThreshold`, `ApprovalTtlHours`), `OpenAI:*`, `Google:*`, `Worker:BaseUrl`, `Worker:SharedSecret`, `Logging:MarkdownFile:*`, `AllowedHosts` |
| `settings.json` (`RuntimeSettings`) | Mode, LLM settings, master resume path, country resumes, resume library, site switches and daily caps, saved searches. `RoleResumePaths` is read but no endpoint or page writes it. `QualificationThreshold` and `ApprovalTtlHours` always come from configuration. |
| `job-search-preferences.json` (`JobSearchPreferences`) | Preferred countries, preferred roles, work mode, salary expectation (free text), work authorisation (free text), LinkedIn URL, LinkedIn URL detected in the CV |
| `Worker/appsettings.json` | `Worker:Port`, `SharedSecret`, `OutputDirectory`, `BrowserDirectory`, `Headless`, `DownloadsDirectory` |
| Constants in code | Sponsorship always required (`JobDiscoveryService.cs` L224), 60% skill threshold (L17), default country list (L20), country keywords, technology vocabulary (L73), sponsorship phrases (L83, L89), 11 country resume profiles (`Domain/Entities/CountryProfile.cs`), site selectors (`Worker/Browser/sites.json`) |
| Since Phase 2 | `appsettings.json` gains `Discovery:Defaults` (starting roles, countries, priorities, minimum skill match) and the source keys above. `job-search-preferences.json` gains role families with aliases, priority countries, places, work modes, the sponsorship setting, the two minimums, the decision about remote roles without a place and the sources switched off (section 13.1, step 2.2). Of the constants in the row above, the sponsorship requirement and the country list are gone, and the 60% threshold is only the value used when configuration names none. The country keywords and the sponsorship phrases are replaced by the location normaliser's country catalogue and the classifier's rules, which are code. The rest is unchanged. |

### 3.5 Web routes

`Web/src/app/app.routes.ts`: `login`, `signup`, `forgot-password`, and behind the session guard `dashboard`, `jobs`, `jobs/:id`, `jobs/:id/interview-prep`, `interview-prep`, `approvals`, `applications`, `emails`, `profile`, `profile/import` (PR 1), `activity`, `help`, `settings`.

### 3.6 Data files

Under the data directory: `account.json`, `candidate.json`, `candidate-facts.json`, `jobs.json`, `applications.json`, `approvals.json`, `receipts.json`, `resumes.json`, `emails.json`, `agent-runs.json`, `application-packages.json`, `submissions.json`, `audit.json`, `settings.json`, `job-search-preferences.json`, `google-oauth.json`, `google-token.json`, `secrets.json`, and the folders `keys/`, `logs/`, `resumes/` and `backups/`. `backups/` holds a `pre-import-<time>` folder for each data import and, since PR 1, a `pre-fact-review-<time>` folder with the facts file as it was before automatically verified facts were reset (section 10.4). Since Phase 1 `account.json` also holds the salt and hash of the recovery code, and an export holds every data file except the three that hold secrets: `account.json`, `google-token.json` and `secrets.json` (section 11.5). Phase 3 adds `profile-reviews.json` and `portfolio-reviews.json` (section 15.5), and Phase 5 adds `offers.json` and `interview-plans.json` (section 19.5); all four are part of an export.

## 4. Capability matrix

### 4.1 Candidate profile and evidence (plan 4.1)

Status after Phase 3. Rows marked PR 1, Phase 1 or Phase 3 changed since the baseline; sections 10, 11 and 15 have the details.

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Profile: name, role, company | Implemented | `Application/Features/CandidateProfileService.cs`, `Api/Endpoints/CandidateProfileEndpoints.cs`. `Application.Tests · CandidateProfileServiceTests`. Phase 3 (section 15): times, a revision and the history of each change are stored and every change is audited, typed or accepted from a resume. `Domain.Tests · CandidateProfileTests`, `IntegrationTests · CandidateProfileStoreCompatibilityTests`, `Api.Tests · CandidateProfileApiTests` | A profile saved by an earlier version has no times and no history until it next changes. `Version` is kept for earlier clients and stays empty. |
| Manual facts: add, edit, verify, revoke, delete, each audited | Implemented | `Domain/Entities/CandidateFact.cs`, `Application/Features/CandidateFactService.cs`, `Api/Endpoints/CandidateFactEndpoints.cs`. `Application.Tests · CandidateFactServiceTests` (PR 1), `Api.Tests · ApprovalFirstWorkflowTests.FullPipeline_RequiresApprovalBeforeExecution_AndIsIdempotent`. Editing (Phase 1, section 11.2): `PUT facts/{id}` rewords a fact and withdraws its verification. `Domain.Tests · CandidateFactTests.Edit_*`, `Application.Tests · CandidateFactServiceTests.EditAsync_*`, `Api.Tests · CandidateFactEditApiTests`. Phase 3 (section 15): merge (`POST facts/{id}/merge`, `CandidateFact.MergeFrom`, audited `FACT_MERGED`), a hint for facts that may say the same (`GET facts/similar`, `SimilarFacts`), and a deletion that keeps in the audit trail what the fact said and where it came from. `Domain.Tests · CandidateFactTests.MergeFrom_*`, `Application.Tests · CandidateFactServiceTests.MergeAsync_*`, `SimilarFactsTests` | Two facts can have the same type and name until the user merges them; the hint names only facts whose words are the same once case, a plural, a full stop, a version or a note in brackets are set aside. |
| Only verified facts reach matching, discovery, tailoring and form answers | Implemented | `CandidateFactService.ListVerifiedAsync` is the only source used by `Agents/AgentOrchestrator.cs`, `JobDiscoveryService.cs` and `ApplicationSubmissionService.cs`. PR 1: it returns only facts for which `CandidateFact.IsTrusted()` holds, so a document fact that a file marks verified without naming a user is left out as well (`Application.Tests · CandidateFactServiceTests.ADocumentFactMarkedVerifiedWithoutAUser_IsNotUsed_WhetherOrNotTheMigrationHasRun`). `Api.Tests · ResumeImportApiTests.ImportedFacts_StayOutOfMatchingDiscoveryAndFormAnswers_UntilTheUserVerifiesThem`; `Application.Tests · FactVerificationGuardTests` fails the build if any code outside `CandidateFactService` verifies a fact. | |
| CV import from DOCX and PDF | Implemented (PR 1; was **Risky**) | `Application/Features/ResumeAnalysisService.cs` (`PreviewAsync`, `ConfirmAsync`), `ResumeTextExtractor.cs`, `ResumeEvidenceLocator.cs`, `Api/Endpoints/ResumeImportEndpoints.cs`. `Application.Tests · ResumeAnalysisServiceTests`, `ResumeTextExtractorTests`, `ResumeEvidenceLocatorTests`; `Api.Tests · ResumeImportApiTests` (Word and PDF) | A PDF is read as text lines, so a resume laid out in columns can give lines in an odd order and coarser proposals. Phase 3: a new proposed fact can be put in the user's own words before it is accepted; it is stored unverified with the resume's line as its evidence (`EditedItems`). |
| Provenance for each fact | Implemented (PR 1; was Partial) | `Domain/Entities/FactProvenance.cs`; `CandidateFact.Provenance` keeps the last 10 source documents. `Domain.Tests · CandidateFactTests` | Facts typed in by hand and facts imported by earlier versions have none. |
| Import preview, duplicate detection, conflict handling | Implemented (PR 1; was Missing) | `ResumeAnalysisService.cs`, `Web/src/app/features/profile/resume-import.component.ts` | A duplicate is the same fact type and name (ignoring case and spacing). Phase 3: facts that may say the same are pointed out on the Profile page and can be merged; "ASP.NET" and "ASP.NET Core" are not pointed out, because they name two frameworks. |
| Review of facts imported by earlier versions | Implemented (PR 1) | `Application/Features/AutoVerifiedFactMigration.cs`. `Application.Tests · AutoVerifiedFactMigrationTests`, `IntegrationTests · CandidateFactStoreCompatibilityTests`, `Api.Tests · ResumeImportApiTests.Start_PutsFactsVerifiedWithoutTheUserBackToUnverified_AndLeavesEverythingElseAlone` and `WhenTheStoredFactsCannotBeTidiedUp_TheApplicationStillStarts_AndUsesNoFactTheUserDidNotVerify` | Decision D1 was applied as recommended; confirm it. |
| LinkedIn content as a profile source | Implemented (Phase 3; was Missing) | The LinkedIn review reads pasted sections or LinkedIn's export (section 15). It scores and suggests; it adds no fact. | |
| GitHub and portfolio as a profile source | Partial (Phase 3; was Missing) | The GitHub review proposes skills from public repositories; each becomes an unverified fact only when the user adds it (section 15). | A portfolio website is not read. |
| Neutral first run | Implemented | No seeding code. `Api.Tests · ApprovalFirstWorkflowTests.FirstRun_StartsWithoutProfileOrVerifiedFacts`. Phase 1 (section 11.3): the author's name, employer and LinkedIn address are gone from tests, scripts and docs, and sample data exists only as `scripts/load-sample-workspace.ps1`, which the user runs. | No button in the app loads the sample workspace (decision D3). |

### 4.2 Job discovery (plan 4.2)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Manual entry and import preview from a URL | Implemented | `Api/Endpoints/JobEndpoints.cs`, `Infrastructure/Jobs/HttpJobPostingFetcher.cs`. `IntegrationTests · HttpJobPostingFetcherTests` (10 tests) | |
| Capture from the visible browser and saved searches, one page at the user's request | Implemented | `Api/Endpoints/SubmissionEndpoints.cs` (`/api/browser/*`), `Worker/Browser/BrowserSessionManager.cs`, `Worker/Browser/JobLinkFilter.cs`. `Api.Tests · BrowserEndpointsTests`, `Worker.Tests · JobLinkFilterTests` | Saved searches may point at LinkedIn or Indeed result pages (R10). |
| Source abstraction with three adapters | Implemented (Phase 2; was Partial) | `Application/Abstractions/IJobDiscoverySource.cs`, `Infrastructure/Jobs/*JobDiscoverySource.cs`, `JobSourceHttp.cs`, `JobSourceOptions.cs`. `IntegrationTests · JobSourceTests`, `Api.Tests · JobSourceApiTests` | No source was added (section 13.8). |
| Filter, rank, de-duplicate, import | Implemented (Phase 2; was Partial) | `Application/Features/JobDiscoveryService.cs`. `Application.Tests · JobDiscoveryServiceTests`, `Api.Tests · JobDiscoveryApiTests`, `JobIdentityApiTests` | Across sources the same role is matched by title, employer and place (section 13.9). |
| Source status and failure visibility | Implemented (Phase 2; was Partial) | `JobSourceStatus` in the result; **Sources of this search** on the Jobs page. `Application.Tests · JobDiscoveryServiceTests`, `Api.Tests · JobSourceApiTests` | |
| Editable preferences | Implemented (Phase 2; was Partial) | `Application/Features/JobSearchPreferencesService.cs`, `Web/src/app/features/settings/job-search-preferences.component.ts`. `Application.Tests · JobSearchPreferencesServiceTests`, `Api.Tests · JobSearchPreferencesApiTests`, `IntegrationTests · JobStoreCompatibilityTests` | No language, seniority, salary range or freshness window. |
| Sponsorship evidence | Implemented (Phase 2; was **Risky**) | `Domain/Entities/JobEvidence.cs`, `Application/Features/SponsorshipClassifier*.cs`, `JobService.SetSponsorshipAsync`. `Application.Tests · SponsorshipClassifierTests`, `Api.Tests · SponsorshipApiTests` | A reading of English text, with the known limits of section 13.2. |
| Language, work mode, seniority and salary from the posting | Partial (Phase 2; was Missing) | Work mode is a part of the fit score, read from the posting's words; seniority exists in `JobAnalysis.SeniorityLevel`. | Language and salary are not read. |
| External ID, canonical URL, posted date, first and last seen, stale handling | Implemented (Phase 2; was Missing) | `Domain/Entities/Job.cs`, `JobUrl.cs`, `JobDiscoveryService.cs`. `Domain.Tests · JobIdentityTests`, `Application.Tests · JobDiscoveryServiceTests`, `Api.Tests · JobIdentityApiTests` | Only a board that was read to its end can tell that a posting is gone. |
| Discovery runs only when the user asks | Implemented | No hosted services exist; discovery starts from `POST /api/jobs/discover`. | |
| Jobs list | Implemented (Phase 2; was **Risky**) | `JobEndpoints.cs`, `Web/src/app/features/jobs/jobs.component.ts`. `Api.Tests · SponsorshipApiTests`, Vitest `jobs.component.spec.ts` | Every job is listed. No filter by country or source yet. |

### 4.3 Job fit ranking (plan 4.3)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Discovery ranking | Implemented (Phase 2; was Partial) | `JobDiscoveryService.Rank` orders the postings in scope by skill share, role, place and work mode; postings below the minimum are counted and the closest returned. | The order is not stored with a job; the fit score is, once the job is analysed. |
| Match score for a job | Implemented (Phase 2; was **Risky**) | `Application/Features/JobFitScoring.cs`, called by `MatchJobTool`. `Application.Tests · JobFitScoringTests`, `Api.Tests · FitScoreApiTests` | The weights are versioned constants, not settings. |
| Preferred-country bonus | Replaced (Phase 2) | A priority country earns the most points of the location part of the fit score. `CountryProfiles.BoostForPreferredCountry` and its tests are gone. | |
| Thresholds the user can choose | Implemented (Phase 2; was Partial) | Minimum fit score and minimum skill match in Settings; `Runtime:QualificationThreshold` and `Discovery:Defaults` give the starting values. | |
| Reasons shown to the user | Implemented (Phase 2; was Partial) | The job page shows each part of the score with what it rests on; the list shows the main reasons; discovery says what it left out and why. | |
| Separate fit score and ATS score | Missing | | |

### 4.4 LinkedIn audit and 4.5 GitHub and portfolio review (plan 4.4, 4.5)

At the baseline both were **Missing**. Phase 3 builds the LinkedIn review (**Implemented**) and the GitHub review (**Partial**: no portfolio website, no case-study drafts); section 15 has the details. Neither signs in anywhere or changes anything outside the app: the LinkedIn review reads only what the user pastes or uploads, and the GitHub review reads public data from GitHub's API without a token. Elsewhere LinkedIn still appears as a stored profile URL, an outbound search link in interview prep, a site adapter for application forms and a possible saved-search target (R10).

### 4.6 Resume tailoring and ATS (plan 4.6)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Master resume is read-only; tailored output is a copy | Implemented | `ResumeAutomation/Word/OpenXmlResumeDocumentService.cs`, `ExecuteApprovedActionCommand.ApplyResumeAsync`. `IntegrationTests · OpenXmlResumeDocumentServiceTests`, `Application.Tests · ExecuteApprovedActionCommandTests.Live_WithAnExistingMaster_WritesTheTailoredCopy` | |
| Proposed edits linked to evidence | Implemented (Phase 1; was **Risky**; claim by claim since Phase 4) | `Agents/Tools/Tools.cs` `CustomizeResumeTool`: a change is kept only when it quotes a paragraph of the resume, its evidence names a verified fact, and its new text states nothing that those facts or the text it replaces do not state (`Application/Features/ClaimEvidence.cs`); `Agents/AgentOrchestrator.cs`: no resume version without a surviving change; `Application/Features/ResumeEvidenceCheck.cs`: evidence and claims are checked again when a change is accepted, when approval is requested, when the user approves and when the change is applied. `Agents.Tests · EvidenceGuardTests`, `Application.Tests · ResumeEvidenceCheckTests`, `ClaimEvidenceTests`, `ExecuteApprovedActionCommandTests`, `Api.Tests · GeneratedContentEvidenceApiTests` (sections 11.1, 17) | The check reads words, not meaning (section 17.12). |
| Accept or reject each edit | Implemented (Phase 4) | `Domain/Entities/ResumeVersion.cs` (`WithDecision`, `AcceptedChanges`, `PayloadForApproval`), `ResumeService.DecideAsync`, `POST /api/resumes/{id}/changes/{changeId}/decision`, the job page. `Domain.Tests · ResumeChangeDecisionTests`, `Api.Tests · GeneratedContentEvidenceApiTests`, `Application.Tests · ExecuteApprovedActionCommandTests.Live_WritesOnlyTheChangesTheUserAccepted` | |
| Before and after preview | Implemented (Phase 4) | `Application/Features/ResumeReviewService.cs`, `TailoredText.cs`, `GET /api/resumes/{id}/review`: master and copy side by side with the estimate before and after; `ResumeService.PreviewAsync` as before. `Api.Tests · GeneratedContentEvidenceApiTests.TheReview_*`, `Application.Tests · TailoredTextTests`, Vitest `resume-review.component.spec.ts` | |
| Cover letter from verified facts | Implemented (Phase 4; was **Partial**) | `Tools.cs` `GenerateCoverLetterTool` with `Application/Features/LetterEvidence.cs`: a sentence that no verified fact supports is left out and named. `Agents.Tests · EvidenceGuardTests`, `Application.Tests · LetterEvidenceTests` | |
| Cover letter as a document, approval-gated | Implemented | `GENERATE_COVER_LETTER` in `ExecuteApprovedActionCommand`. `IntegrationTests · CoverLetterWriterTests` | |
| ATS keyword estimate | Implemented (Phase 4) | `Application/Features/AtsKeywordMap.cs`, `AtsEstimator.cs`, `AtsService.cs`, `ResumeAutomation/Word/OpenXmlResumeLayoutInspector.cs`, `GET /api/jobs/{id}/ats-estimate`. `Application.Tests · AtsEstimatorTests`, `IntegrationTests · OpenXmlResumeLayoutInspectorTests` | An estimate by fixed rules, labelled so (section 17.4). |
| Country conventions | Implemented (Phase 4; was **Partial**) | `Domain/Entities/CountryProfile.cs` (11 countries, neutral notes, optional personal details), `CountryResumeAdvisor.cs`, `Application/Features/CountryGuidance.cs` (configuration `CountryGuidance:Countries`), the user's choice in the job search preferences. `Domain.Tests · CountryProfileTests`, `CountryResumeAdvisorTests`, `Application.Tests · CountryGuidanceTests` | |
| Choice of resume file for a job | Implemented | `Application/Features/ResumeSelector.cs`. `Application.Tests · CoverLetterSelectionTests` | `RoleResumePaths` cannot be set from the app. |
| PDF export | Implemented | `ResumeAutomation/Word/OfficeDocumentExporter.cs` (needs Word or LibreOffice). `IntegrationTests · OfficeDocumentExporterTests` | |
| Golden-file tests | Implemented (Phase 4) | `tests/ArvindJobHunter.IntegrationTests/Golden/`: a stored master and the expected document of six cases. `IntegrationTests · GoldenDocumentTests` | |

### 4.7 Applications, outreach and interviews (plan 4.7)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Application state machine with history | Implemented | `Domain/Entities/JobApplication.cs` (16 states). `Domain.Tests · JobApplicationStateMachineTests`, `JobApplicationFollowUpTests` | |
| Pipeline view | Implemented (Phase 5) | `Web/.../applications/application-board.component.ts`: a board with a column for each stage (`Domain/Entities/ApplicationStage.cs`); the moves come from `GET /api/applications/transitions`. Vitest `application-board.component.spec.ts`, `Api.Tests · PipelineApiTests` | At the baseline: a list whose status selector offered every status. |
| Timeline | Implemented (Phase 5) | `Application/Features/ApplicationTimelineService.cs`, `GET /api/applications/{id}/timeline`. `Application.Tests · ApplicationTimelineServiceTests` | At the baseline: status transitions only. Recruiter replies are not read from the inbox (section 19.9, Q6). |
| Recruiter contact with its source, never guessed | Implemented | `RecruiterContact.Create`, `JobService.SetRecruiterContactAsync`. `Api.Tests · ApprovalFirstWorkflowTests.RecruiterEmail_RequiresARecordedContact_AndNeverGuessesOne` | |
| Follow-up reminders and drafts | Implemented | `JobApplication.ScheduleFollowUp`, `Application/Features/FollowUpDraftService.cs` (fixed template). Since Phase 5 `FollowUpProposalService` and `Api/FollowUpProposalHostedService.cs` propose one draft for each reminder that falls due. `Application.Tests · FollowUpDraftServiceTests`, `FollowUpProposalServiceTests`, `Api.Tests · FollowUpProposalHostedServiceTests` | At the baseline the user started every draft. |
| Interview preparation | Implemented (Phase 5) | `Application/Features/InterviewPrepService.cs` builds outbound links; since Phase 5 `InterviewPlanService.cs` builds questions from the posting with outlines made only of verified facts, and keeps notes and interviews. `Application.Tests · InterviewPrepServiceTests`, `InterviewPlanServiceTests` | At the baseline: links only. |
| Offer tracker | Implemented (Phase 5) | `Domain/Entities/OfferNote.cs`, `Application/Features/OfferNoteService.cs`, `offers.json`. `Domain.Tests · OfferNoteTests`, `Application.Tests · OfferNoteServiceTests` | Notes as entered; nothing is converted or compared with a market (Q5). |
| Email drafts; Gmail draft and send behind approval | Implemented | `EmailDraftService.cs`, `ExecuteApprovedActionCommand.EmailAsync`, `Infrastructure/Google/GmailClient.cs`. `Application.Tests · ExecuteApprovedActionCommandTests` | The Gmail and OAuth adapters have no tests. |
| Frozen application package with consistency checks | Implemented | `Application/Features/ApplicationPackageService.cs`. `Application.Tests · ApplicationPackageServiceTests`, `PackageFileTests` | Refuses any job whose posting excludes sponsorship (L110), which assumes the candidate needs it. |
| Browser application: visible browser, stops before submit, approval bound to URL, adapter, resume hash, cover letter and every field | Implemented | `ApplicationSubmissionService.cs`, `Domain/Entities/SubmissionPackage.cs`, `ExecuteApprovedActionCommand.SubmitApplicationAsync`, `Worker/Browser/*`. `Application.Tests · ExecuteApprovedActionCommandTests.Submit_*` (6 tests), `Domain.Tests · SubmissionPackageTests`, `Worker.Tests · LocalFormAdapterTests` | See R10. |
| Unknown required questions go to the user | Implemented | `Worker/Browser/FieldMatcher.cs`. `Worker.Tests · FieldMatcherTests.PickOption_NeverInventsFreeText` | Every verified fact is offered as an answer under its own name (`ApplicationSubmissionService.cs` L110). |
| Uncertain outcome is reported as `UNKNOWN` and never retried silently | Implemented | `ExecuteApprovedActionCommand.cs`. `Application.Tests · ExecuteApprovedActionCommandTests.GmailException_IsUnknown_AndConsumesTheApprovalSoItCannotBeBlindlyRetried` | |

### 4.8 Analytics (plan 4.8)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Skills asked for in stored jobs against verified skills | Implemented | `JobDiscoveryService.SkillDemandAsync` (L319). `Application.Tests · JobDiscoveryServiceTests.SkillDemand_CountsSkillsFromEligibleSponsoredPostings_AndFlagsGapsAgainstTheResume` | Counts only jobs that mention sponsorship. |
| Dashboard counters | Implemented | `GET /api/dashboard` | |
| Funnel, response rates, dismissal reasons, sample-size labels | Implemented (Phase 6; was Missing) | `Application/Features/AnalyticsService.cs`, `GET /api/analytics`, the Insights page; reasons in `Domain/Entities/OutcomeReason.cs`. `Application.Tests · AnalyticsServiceTests`, `OutcomeReasonServiceTests`, `Api.Tests · PipelineApiTests`, Vitest `insights.component.spec.ts`, `insights.spec.ts` (section 21.2) | Counted on request from the records; reasons only where the user gave them; a job of an earlier version has no role family until it is analysed again. |
| Telemetry | None (Phase 6: decided, ADR-010) | No application telemetry exists. Any in the future must be opt-in and anonymised. | R24 is closed: the Angular CLI's usage analytics are off for the workspace. |

### 4.9 Cross-cutting (plan 3, 7, 8)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Approvals: payload hash, expiry, single use, mode binding, invalidation on change | Implemented | `Domain/Entities/ApprovalRequest.cs`, `ApprovalService.cs`, `ExternalActionGuard.cs`, `ExecuteApprovedActionCommand.cs`. `Domain.Tests · ApprovalRequestTests`, `Application.Tests · ExternalActionGuardTests`, `ExecuteApprovedActionCommandTests`. Phase 1: resume changes are approved and applied only while their evidence is verified (section 11.1). | Expiry and supersede are logged but not audited. |
| Agents can only propose | Implemented | `Agents/Tools/ToolFramework.cs` `ToolRegistry.Get`. `Agents.Tests · DemoLlmProviderTests.HighRiskTools_CannotBeResolvedByAgents` | |
| DEMO, DRY_RUN and LIVE modes | Implemented | `Application.Tests · ExecuteApprovedActionCommandTests.DryRun_RecordsTheApproval_WithoutWritingADocument`, `ExternalActionGuardTests.Blocks_ModeMismatch_DemoApprovalCannotRunLive` | |
| Local account and sessions | Implemented (Phase 1; was Partial) | `Application/Features/LocalAuthenticationService.cs`: PBKDF2-SHA512 with 210,000 iterations, 8-hour sessions in memory, a one-time recovery code stored as a hash, a reset by current password or by code, every account change audited and rate limited (`Api/Endpoints/AuthEndpoints.cs`). What a page on another site posts is refused before it is counted (`Api/Auth/OwnWebAppOnly.cs`). `Application.Tests · LocalAccountRecoveryTests`, `Api.Tests · AccountAndHostHardeningApiTests`, `ApprovalFirstWorkflowTests.ResetPassword_WithWrongCurrentPassword_IsRejected` (section 11.4) | Sessions end when the API restarts. Response time differs for an unknown user name (R28). |
| Host header filtering | Implemented (Phase 1; was **Risky**) | `AllowedHosts` is `localhost;127.0.0.1;[::1]` in `Api/appsettings.json` and `Worker/appsettings.json`, and the same three names stand in when the setting is missing or names no host (`Api/Program.cs`, `Worker/Program.cs`). `Api.Tests · AccountAndHostHardeningApiTests.ARequestThatNamesAnotherHost_IsRefused_BeforeItReachesAnEndpoint`, `WithoutAnyAllowedHost_OnlyThisComputerIsAnswered`, `Worker.Tests · WorkerHostTests` | `*`, `0.0.0.0` and `[::]` can still be configured; the API and the Worker warn at every start. |
| Server-side request forgery protection for URL import | Implemented | `HttpJobPostingFetcher.cs` (`IsPublicAddress` L97, `ConnectToPublicAddressAsync` L127, 2 MB limit). `IntegrationTests · HttpJobPostingFetcherTests` | The discovery adapters do not have it; they call fixed hosts (section 11.5). |
| Secrets at rest and in logs | Implemented | `Infrastructure/Persistence/DataProtectionSecretStore.cs`, `JsonRuntimeSettingsProvider.cs`, `Infrastructure/Google/JsonGoogleOAuthSettingsProvider.cs`, `Logging/LogRedactor.cs`. `Api.Tests · ApprovalFirstWorkflowTests.GoogleOAuthSettings_DoNotReturnOrPersistTheClientSecretInPlainText`, `IntegrationTests · JsonRuntimeSettingsProviderTests`. Phase 1: the redactor also masks a recovery code and a current password (`Logging.Tests · MarkdownLogFormatterTests`). | |
| JSON storage: versioned envelope, atomic replace, backup, quarantine | Implemented | `Infrastructure/Persistence/JsonFileStore.cs`. `IntegrationTests · JsonFileStoreTests`, `JsonFileStoreRecoveryTests` | No migration mechanism. `audit.json` grows without limit (R22). |
| Backup and restore | Implemented (Phase 1; was Partial) | `Infrastructure/Persistence/DataPortabilityService.cs` exports every data file except the three that hold secrets. An import keeps the API key saved on this computer and the applications submitted today. `IntegrationTests · DataPortabilityServiceTests`, `Api.Tests · DataHandlingApiTests.ABackup_HoldsEveryDataFileAndNoSecret_AndBringsBackTheSearchPreferencesAndTheBrowserApplications` (section 11.5) | The documents under `resumes/` are not part of it. A restore trusts its archive (R27). |
| Logging and correlation ids | Implemented | `src/ArvindJobHunter.Logging`. `Logging.Tests` | |
| LLM providers: offline Demo and any OpenAI-compatible endpoint | Implemented (Phase 6; was Partial) | `Agents/Llm/*`. `Agents.Tests · DemoLlmProviderTests`. Phase 1: the provider's address must be a web address without credentials, query or fragment, and its redirects are not followed (`Agents/Llm/LlmEndpoint.cs`; `Agents.Tests · LlmEndpointTests`, `Api.Tests · DataHandlingApiTests`). Phase 6: bounded retries and time limits, answers read as the shape asked for, versioned prompts recorded with what they produced, usage and cost from the user's prices (`OpenAiLlmProvider.cs`, `Application/Features/LlmAnswer.cs`, `LlmUsageService.cs`; `Agents.Tests · LlmResilienceTests`, `Application.Tests · LlmAnswerTests`, `LlmUsageServiceTests`, `Api.Tests · LlmUsageApiTests`; section 21.3) | Usage only on this computer; a cost only from prices the user enters. |
| Untrusted content in prompts | Partial | `Tools.cs` `Prompts`: every prompt closes its data with `### END_OF_DATA` before the instruction, and text from outside cannot open a section or close the data (Phase 1; `Agents.Tests · EvidenceGuardTests.TextFromOutside_CanNeitherOpenASectionNorEndTheData`). Matched skills are filtered against verified facts. PR 1: resume import uses a model's answer only to find text in the resume and proposes that text (`ResumeEvidenceLocator.cs`), so nothing a model writes can be stored. | The text of a letter, an email or a resume change is not checked claim by claim. |
| Personal data sent to the LLM | Implemented (Phase 1; was Partial) | The Jobs pages and Settings say which provider does the work and what each action sends (`Web/src/app/shared/llm-notice.component.ts`); the import page names the provider before the read and offers to read the resume on this computer instead (`ResumeAnalysisService.PreviewAsync(…, builtInRulesOnly)`); the audit trail says who read a resume and whether its text was sent. `Api.Tests · DataHandlingApiTests.AResumeReadOnThisComputer_IsNotSentToTheConfiguredModel_AndTheAuditTrailSaysWhoReadIt`, `AResumeSentToAModelThatGaveNoUsableAnswer_IsNotRecordedAsReadOnThisComputerOnly`, Vitest specs for the notice and the import page (section 11.5) | Contact details in the resume text are not masked before it is sent. |
| API conventions | Partial | Authentication on all but 9 endpoints; OpenAPI in Development | Three error shapes; data annotations on contracts are not enforced; several endpoints return domain records. |
| Deterministic time | Missing | Only the logger, the import preview store (`ResumeImportPreviewStore.cs`, PR 1) and the data import (`DataPortabilityService.cs`, Phase 1) use `TimeProvider`. | |
| Health and diagnostics | Implemented (Phase 6; was Partial) | `GET /health` says only that the API answers. `GET /api/diagnostics` checks the data folder, the data files, the Worker, the AI provider's settings and the follow-up task; `GET /api/diagnostics/bundle` saves a diagnostics file without secrets (`Api/Diagnostics/DiagnosticsService.cs`). A 5xx message names its correlation id. `Api.Tests · DiagnosticsTests`, Vitest `setup-check.component.spec.ts`, `auth.interceptor.spec.ts` (section 21.3) | The checks run on request; nothing watches the app while it runs. |
| CI | Added in Phase 0 | `.github/workflows/ci.yml`. Phase 6: the smoke test runs against the API the workflow built. | `main` is a protected branch on GitHub. No workflow existed, so no check could be required; make the new ones required once they have run. |
| Packaging | Missing (Phase 6: assessed in ADR-007) | Launcher scripts start three development processes. | ADR-007 proposes the API serving the built web app first, then a self-contained publish with a launcher. |

## 5. Risky or incorrect behaviour

Ordered by impact on the product's promise that nothing untrue or unapproved leaves the machine.

### High

**R1. CV import marks extracted facts verified.** `ResumeAnalysisService.cs` L92 calls `SetVerification(true)` on every fact produced by the LLM or by heuristics. Those facts immediately feed matching, discovery, tailoring and application forms. With the default Demo provider, some of them are wrong (section 6). **Fixed in Phase 1, PR 1** (section 10).

**R2. CV import overwrites the profile and replaces earlier CV facts.** It writes the extracted name, role and company over the saved profile (L49) and deletes every fact whose source is `RESUME` before creating new ones (L52–L55). Observed: a fact the user had marked unverified came back verified on the next upload, and a hand-edited profile was overwritten. **Fixed in Phase 1, PR 1** (section 10).

**R3. Resume edits without evidence are accepted, and the Demo provider invents text.** `CustomizeResumeTool` removes evidence references that do not name a verified fact but keeps the edit even when none remain (`Tools.cs` L93–L96). `DemoLlmProvider.ProposeResumeChanges` writes "verified experience in modern .NET technologies" when there are no matched skills (L87). When the resume has no paragraph longer than 60 characters, it rewrites a stock sentence or the prompt's own instruction line instead (L86). Observed on an empty install: one proposed edit with no evidence whose text began with the prompt instruction, an approval requested for it, and a cover letter reading "My verified experience includes , which aligns directly with your requirements". Phase 1 for the guard, Phase 4 for the full evidence map. **The guard is in place since Phase 1** (section 11.1): a change without a quote from the resume or without evidence that names a verified fact is not proposed, the Demo provider invents nothing, and a prompt's instruction is no longer read as data. The evidence is checked again when a change is approved and when it is applied, so a change does not outlive the verification of the fact it names. Still open for Phase 4: the new text is not checked against the evidence claim by claim.

**R4. Host filtering is off.** `AllowedHosts` is `*` (`Api/appsettings.json` L48) and a request with `Host: evil.example` is served. A web page whose domain is re-pointed at 127.0.0.1 can therefore call the anonymous endpoints: create the account before the user does, guess passwords within the rate limit, or write to the log. Phase 1. **Fixed in Phase 1** (section 11.4), for the API and the Worker.

### Medium

**R5. The Jobs list hides jobs.** `GET /api/jobs` returns only jobs in a target country whose text matches a sponsorship phrase unless `?all=true` is passed (`JobEndpoints.cs` L17–L23), and the Jobs page never passes it (`jobs.component.ts` L256). Observed: a job added by hand for "Berlin, Germany" was saved and then absent from the listing the Jobs page uses. The Dashboard, Applications and Interview prep pages do pass `all=true`, so such a job stays reachable only indirectly, through the job picker on the Interview prep page. Phase 2, or Phase 1 if you prefer (decision D6). **Fixed in Phase 2** (section 13.1, step 2.1): every job is listed.

**R6. Sponsorship logic is hard-coded and overstates.** Discovery always requires sponsorship (`JobDiscoveryService.cs` L224), and `ApplicationPackageService.cs` L110 blocks any job that excludes it. The classifier matches fixed phrases: 16 positive (L83–L87) and 5 negative (L89–L92). Measured against the baseline code:

| Posting text | Classified as |
|---|---|
| "We offer visa sponsorship for this role." | `MENTIONED` |
| "We do not provide visa sponsorship for this role." | `MENTIONED`: a refusal read as an offer |
| "Relocation package available for candidates moving within Germany." | `MENTIONED`: relocation is not sponsorship |
| "We are not able to sponsor visas." | `UNKNOWN` |
| "Sponsorship is not available." | `UNKNOWN` |
| "Unfortunately we cannot sponsor work permits." | `EXCLUDED` |

A job classified `MENTIONED` is imported by discovery and shown in the Jobs list. Phase 2. **Fixed in Phase 2** (section 13.1, step 2.1, and section 13.2): each of the six sentences above is read as what it says, and the user chooses whether sponsorship counts.

**R7. Preferences and certifications are guessed from keywords.** `DetectPreferences` (`ResumeAnalysisService.cs` L229–L235) creates a preference fact for each of "Remote", "UK", "Europe", "Visa Sponsorship", "Relocation" and others that appears anywhere in the CV. `IsCertificationLine` (L257) treats up to three lines that mention "cert", "aws", "azure" or "scrum" as certifications. Both fill in when the model returns none, and R1 then verifies them. **Fixed in Phase 1, PR 1** (section 10): both scans are gone, and a certification or preference is proposed only from a section with that heading.

**R8. The match score is produced by the LLM.** `MatchJobTool` asks the model for the score and clamps it (`Tools.cs` L50). With a real provider the same job can score differently on each run. Phase 2. **Fixed in Phase 2** (section 13.1, step 2.4): rules work the score out; the model only reads the posting.

**R9. Gmail read access is requested but unused.** The OAuth scope list includes `gmail.readonly` (`GoogleOAuthService.cs` L39) and four read endpoints exist (`ReadModelEndpoints.cs` L283), but the web app calls none of them. `docs/gmail-integration.md` used to say the mailbox is never read; it now states what the code does. Decision D4.

**R10. Automation on LinkedIn and Indeed.** `Worker/Browser/sites.json` defines form adapters for both; they are off by default (`SiteSettings.Defaults`). The form filler imitates a person's typing rhythm (`JobSiteAdapters.cs` L46, L147), and the user guide suggests LinkedIn and Indeed result pages as saved searches, which reads job links from a page behind the user's login. The plan forbids scraping these sites and working around anti-bot controls. Decision D5.

**R11. Saving preferences twice merges the roles.** The Settings page shows roles joined by commas (`settings.component.ts` L432) but splits only on new lines when saving (L461). After the second save, "Backend Engineer, .NET Developer" is one role. Phase 2. **Fixed in Phase 2** (section 13.1, step 2.2).

**R12. Authentication gaps.** `POST /api/auth/setup` creates the account and is not rate limited (`AuthEndpoints.cs` L17). Sign-up and password reset are logged but not written to the audit trail. "Forgot password" requires the current password, so a forgotten password cannot be recovered. Phase 1. **Fixed in Phase 1** (section 11.4): a one-time recovery code, rate limits on every account request, an audit event for each account change and each refused reset, and a refusal, before anything is counted, of what a page on another site posts.

**R13. Discovery failures are invisible and adapters are untested.** Each adapter catches a failing board, logs it and continues, so the result looks complete. Responses are read whole with no size limit. Phase 2. **Fixed in Phase 2** (section 13.1, step 2.5).

**R14. CV text goes to the configured LLM without notice.** The first 8,000 characters, including contact details, are sent on upload (`ResumeAnalysisService.cs` L104–L114), and each "Prepare application" sends the text of every paragraph of the master resume (`Tools.cs` L87–L90). The provider is chosen independently of the execution mode, so with a cloud provider this text leaves the machine in DEMO and DRY_RUN as well. Phase 1: say so before upload and offer heuristics only. **Partly addressed in PR 1:** an upload no longer sends anything, and the import page says which provider will read the resume before the user starts the read. Still open: the same notice before "Prepare application", and a switch to read with the built-in rules only while a provider is configured (task 21). **Closed in Phase 1** (section 11.5): the Jobs pages and Settings say which provider does the work and what each action sends, and the import page can read the resume on this computer although a provider is configured. What remains is minimisation: contact details in the resume text are not masked before it is sent.

**R15. Backups omit two data files.** `DataPortabilityService.ExportableFiles` (L21) lacks `job-search-preferences.json` and `submissions.json`. Phase 1. **Fixed in Phase 1** (section 11.5); a test now fails when the application writes a data file that is neither exported nor a secret file.

### Low

**R16.** Worker browser tests pass without running when Chromium is absent, and the PDF export test does the same when neither Word nor LibreOffice is installed (section 2.2).

**R17.** The smoke test assumed seeded data. Fixed in Phase 0.

**R18.** NuGet restore inherits machine-level feeds (section 2.2).

**R19.** npm advisories in build tooling (section 2.3).

**R20.** A Worker log file is tracked in this public repository: `src/ArvindJobHunter.Worker/logs/jobhunter-worker-2026-10-09.md` contains a machine name and local paths. `.gitignore` already excludes `**/logs/`; the file predates the rule. **Removed from the tree in Phase 1** (section 11.3). It is still in the history (commit `279673a`); taking it out of there means rewriting history, which is a decision for the repository's owner.

**R21.** Author-specific strings remain: "Healthcare", "DICOM" and "Medical Imaging" in the Demo provider's skill list (`DemoLlmProvider.cs` L15), the fallback sentences in R3, the owner's name and LinkedIn URL in test fixtures (`Api.Tests · LoggingAndRegressionTests`, `Agents.Tests · DemoLlmProviderTests`, `Application.Tests · CandidateProfileServiceTests`, `IntegrationTests · JsonJobSearchPreferencesProviderTests`), and a placeholder file name in Settings that carried the author's first name (`settings.component.ts`). PR 1 rewrote `Application.Tests · ResumeAnalysisServiceTests` with a fictional candidate, and the Demo provider no longer answers "Candidate" and "Software Engineer" when a resume gives no name or title. **Removed in Phase 1** (section 11.3). The product's name, the namespaces and the repository address still carry the author's first name; that is the project's name, not profile data.

**R22.** `audit.json` is rewritten in full for every event and never trimmed (`Infrastructure/Persistence/JsonAuditStore.cs`).

**R23.** Stale strings and unused code: the `/health` payload says `phase-3-approval-first-core` (`Program.cs` L114); `SubmitApplicationTool` describes itself as "Disabled in this build" (`Tools.cs` L152); `ArvindJobHunter.Api.http` calls `/weatherforecast`; `ISiteSettingsProvider` and `IDocumentExporter.TryConvertPdfToDocxAsync` have no callers; the Worker's `/resume/export-pdf` is not used by the API. **Phase 6:** `/health` answers `{"status":"ok"}` and names no phase (section 21.3); the rest stands.

**R24.** `angular.json` enables Angular CLI usage analytics (`cli.analytics`). This affects developers running `ng`, not users of the app. **Closed in Phase 6:** `"cli": { "analytics": false }` (section 21; ADR-010).

**R25.** `Arvind/external-templates` (on `origin`) and the local branch `Arvind/trust-sprint-1` point at the same commit, `5955256`, which moves every component template and style into separate files. 61 files differ from `main`; the work is not merged and has no pull request, and merging it into `main` today already produces two conflicts. Every further Angular change on `main` adds to them. Decision D2.

**R26.** The web app loads its text font and its icons from Google Fonts at run time (`Web/src/styles.scss` L6). Every page load therefore contacts Google, and without a connection the icons render as their names. Bundling the two fonts removes both effects.

**R27. A restore trusts its archive.** Found in the Phase 1 review of data handling. `POST /api/data/import` checks file names and that each file is a JSON envelope, and nothing about the content. Verifications, approvals and file paths in the archive are taken as the user's own: a path recorded there (master resume, resume library, tailored resume, screenshot) is opened when its page is shown, also when it names a file on another computer. This was so for `settings.json` and `resumes.json` before Phase 1 and now also holds for `submissions.json`. A pre-approved action in an archive still needs the user's explicit execution, and a browser application needs a live Worker session. The guides say to restore only an export made by this application for this user. Checking paths at import is a decision (section 11.7).

**R28. Response time shows whether a user name exists.** Sign-in and password reset refuse a wrong user name before any hash is computed (`LocalAuthenticationService.cs`), so that answer comes faster than the answer to a wrong password. The response itself is the same in both cases, the requests are limited to 10 a minute, and since Phase 1 they are reachable only under this computer's own host names. The name of the one local account is not treated as a secret.

## 6. `ResumeAnalysisService`: current behaviour and the Phase 1 fix

> **Status: fixed in Phase 1, PR 1.** "What happens today" and "What that produces" describe the baseline and are kept as the record of the defect. Section 10 describes what replaced it and where the implementation differs from the design below.

### What happens today

`POST /api/settings/master-resume` stores the file and, for the default master resume only, calls `ResumeAnalysisService.AnalyzeAndSaveAsync` (`ReadModelEndpoints.cs` L212). That method:

1. Reads the document and asks the configured LLM for name, role, company, skills, experience, education, certifications and preferences, falling back to heuristics (L36–L39).
2. Overwrites the saved profile when a name and a role were extracted (L47–L50).
3. Deletes every fact whose source type is `RESUME` (L52–L55).
4. Creates a fact for each extracted item and marks it verified (L92). No `FACT_VERIFIED` audit event is written, because the user verified nothing.
5. Saves the LinkedIn URL found in the CV as `ResumeLinkedInProfileUrl`, which is used as a form answer when no manual URL is set (L65).
6. Writes one `MASTER_RESUME_ANALYZED` audit event.

The only test, `Application.Tests · ResumeAnalysisServiceTests.AnalyzeAndSaveAsync_StoresResumeLinkedInUrl_WithoutOverwritingManualPreference`, covers step 5.

### What that produces

Measured on a throw-away instance with the default offline Demo provider. The sample CV had nine lines: a name, a title, three section headings, a skills line ("C#, Azure, Kubernetes"), one job, the sentence "Worked remotely with UK clients on a relocation project.", and one degree. It listed no certifications and no preferences.

| Step | Result |
|---|---|
| First upload | 10 facts created, all verified. The audit trail records the upload and the analysis, and has no `FACT_CREATED` or `FACT_VERIFIED` event. |
| Certifications | 2 verified, both false: the skills line, and the text of the extraction prompt itself ("Return JSON: {…}"). |
| Preferences | 3 verified: "Remote", "UK" and "Relocation", taken from the sentence about a past project. |
| Profile | Created from the CV: name, title, and "Contoso" as the current company. |
| The user then marks the false certification unverified, edits the profile by hand, adds and verifies a manual fact, and uploads the same file again | The false certification is back and verified. The profile edit is gone. All ten CV facts have new ids. The manual fact is kept. |

The false certifications come from the Demo provider, which treats any line containing "cert", "azure" or "aws" as a certification and reads the instruction at the end of the prompt as part of the CV (`Agents/Llm/DemoLlmProvider.cs`, `ResumeProfile` and `ParseSections`). The problem is not limited to that provider. The heuristic fallback applies the same rule (`ResumeAnalysisService.cs` L257) and fills in whenever a model returns no certifications or no preferences (L321–L322), so a correct "none" from a real model is replaced by guesses. Whatever the source of a mistake, the defect is that it is stored as verified.

### Design for Phase 1

The rule: **a fact becomes verified only through `CandidateFactService.SetVerificationAsync`, which is reached only from a user action and writes an audit event.** Import proposes; it never verifies, deletes or overwrites.

1. **Provenance on the fact.** Add an optional `Provenance` record to `CandidateFact`: document hash (SHA-256 of the uploaded file), location (paragraph index or section), excerpt (the source text, capped at 300 characters), extraction method (`HEURISTIC`, or `LLM` with provider and model) and import time. It is optional so that existing `candidate-facts.json` files load unchanged.
2. **Preview, then confirm.** Split `AnalyzeAndSaveAsync` into:
   - `PreviewAsync`, which persists nothing and returns each proposed fact classified as *new*, *duplicate* of an existing fact (same type and normalised name), or *conflict* (same type and name, different value), together with the proposed profile fields beside the saved ones.
   - `ConfirmAsync`, which stores the items the user accepted as **unverified** facts with provenance, attaches a duplicate's provenance to the existing fact instead of creating a second one, leaves conflicts untouched unless the user chose a side, and changes the profile only where the user accepted the change.
3. **Nothing is deleted on re-import.** Facts from an earlier upload stay. The preview lists the ones that no longer appear in the new document so the user can remove them.
4. **No guessed facts.** Remove the keyword scans in `DetectPreferences` and `IsCertificationLine`, and stop replacing an empty answer from the model with heuristic guesses. A preference or certification is proposed only from a section of the CV with that heading, and stays unverified like everything else.
5. **The LinkedIn URL is proposed too.** The URL found in the CV appears in the preview and becomes a form answer only after the user accepts it.
6. **Existing data.** Facts that earlier versions verified automatically are indistinguishable from user-verified ones except through the audit trail: only a user action writes `FACT_VERIFIED`. A one-time migration can therefore reset every `RESUME` fact that has no such event to unverified and tell the user to review them. This empties matching and discovery until the review is done, so it needs a decision (D1).
7. **Regression tests.**
   - `Application.Tests`: import never creates a verified fact; re-import keeps manual and verified facts; a fact the user unverified does not return verified; an existing profile is not overwritten; a differing value is reported as a conflict; duplicates are not created twice; provenance is recorded; a keyword in the CV does not create a preference or a certification; an empty answer from the model is not replaced by guesses.
   - `Api.Tests`: after an upload, no fact is verified and the dashboard's verified count is unchanged; an unverified CV fact does not appear in a match, a discovery request or a form answer set.
   - `Domain.Tests`: `CandidateFact.Create` is unverified; provenance survives a JSON round trip; a file without provenance still loads.

## 7. Changes made in Phase 0

No application behaviour changed. Phase 0 touched documentation, CI and one development script.

| Change | Files |
|---|---|
| Plan added to the repository | `docs/GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md` |
| This status document | `docs/IMPLEMENTATION_STATUS.md` |
| CI: build, .NET tests, Vitest, Angular build, NuGet and npm audits | `.github/workflows/ci.yml` |
| Pull-request template with the safety checklist | `.github/pull_request_template.md` |
| Smoke test works on a fresh install | `scripts/smoke-test.ps1` |
| Documentation reconciled with the source | `README.md`, `README-STARTUP.md`, `docs/README.md`, `docs/roadmap.md`, `docs/architecture.md`, `docs/USER_GUIDE.md`, `docs/BROWSER_AUTO_APPLY.md`, `docs/local-development.md`, `docs/approval-engine.md`, `docs/agent-runtime.md`, `docs/llm-provider.md`, `docs/gmail-integration.md`, `docs/json-storage.md`, `docs/logging.md`, `docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md`, `docs/GOOGLE_OAUTH_USER_FLOW.md`, `docs/GMAIL_GOOGLE_CLOUD_SETUP.md`, `docs/GMAIL_OAUTH_401_FIX.md`, `src/ArvindJobHunter.Web/README.md` |
| Status note added at the top, content otherwise unchanged | `docs/code-review-findings.md`, `docs/phase2.md`, `docs/primeng-migration-plan.md`, `docs/ui-ux-design.md`, `docs/PRODUCTION_DEPLOYMENT_GUIDE.md` |

The CI workflow has been linted but has not run on GitHub yet; its first run happens when this branch is pushed. The npm audit steps report without failing the build until the baseline in 2.3 is cleared.

Documents left as they were:

- `docs/STARTUP_GUIDE.md` was checked against `jobhunter-start.bat` and `start.js` and is accurate for those two launchers. It does not cover `jobhunter.ps1` or the Worker.
- `docs/GMAIL_INTEGRATION_LOCAL_TESTING.md`: its endpoint paths exist. Its sample responses were not verified.
- `docs/OAUTH_IMPLEMENTATION_SUMMARY.md` and the two reviews dated 8 October 2026 are historical records.
- The Help Center text in `Web/src/app/features/help/help-content.ts` is source code and was not changed. One entry is inaccurate: it says the execution mode controls "whether the app stays offline" (L126–L128), but the mode only decides what executing an approved action does (R14). It is on the Phase 1 list. **Corrected in Phase 1** (section 11.5).

Where a historical record disagrees with this document, this document is current.

## 8. Proposed Phase 1 task list

Phase 1 is the plan's "trust and security foundation". Each group below is one pull-request-sized change. **Groups A to E are implemented; group F waits for approval.** Section 10 describes group A, section 11 the rest.

**A. Facts are verified only by the user.** Done in PR 1 (section 10); the fact-editing endpoint in item 4 followed (section 11.2).

1. `Domain/Entities/CandidateFact.cs`: add the optional `Provenance` record. *Done.*
2. `Application/Features/ResumeAnalysisService.cs`: replace `AnalyzeAndSaveAsync` with `PreviewAsync` and `ConfirmAsync` as designed in section 6; remove the automatic verification, the delete loop, the profile overwrite and the keyword scans. *Done.*
3. `Contracts/Api`: add `ResumeImportPreviewResponse`, `ConfirmResumeImportRequest` and a `CandidateFactResponse` that includes provenance. *Done.*
4. `Api/Endpoints/ReadModelEndpoints.cs`: the upload returns the preview. `Api/Endpoints/CandidateFactEndpoints.cs`: add the confirm endpoint and `PUT {id}` to edit a fact, which resets its verification. *Done differently: the upload only stores the file, and preview and confirm are two endpoints under `/api/candidate-profile/import`. `PUT {id}` was added after PR 1.*
5. Migration for facts verified by earlier versions, according to decision D1. *Done, following the recommendation.*
6. Web: after an upload, `settings.component.ts` shows what was proposed and links to the review; `profile.component.ts` shows source and excerpt and adds a "needs review" filter; `models.ts` and `api.service.ts` follow the contracts. *Done; the review is its own page, `profile/import`.*
7. The tests listed in section 6, plus Vitest specs for the two components. *Done.*

**B. Generated content needs evidence.** Done (section 11.1).

8. `Agents/Tools/Tools.cs`: `CustomizeResumeTool` drops an edit whose evidence list is empty after filtering; `GenerateCoverLetterTool` fails cleanly when there are no verified facts. *Done. A change must also quote the resume, and no model is asked when nothing is verified.*
9. `Agents/AgentOrchestrator.cs`: no resume version and no approval request when no edit survives. *Done; the result also says what was left out and why.*
10. `Agents/Llm/DemoLlmProvider.cs`: remove the invented fallback text, and stop `ParseSections` from reading the instruction at the end of a prompt as content. *Done; every prompt now closes its data with a marker.*
11. `Agents.Tests`: a test for each of the three. *Done, and through the API.*

**C. Neutral onboarding.** Done (section 11.3).

12. Remove the strings listed in R21 and remove the tracked log file (R20). *Done; the log file is still in the history.*
13. Sample data, according to decision D3. *Done as a script the user runs; there is no button in the app.*

**D. Account and host hardening.** Done (section 11.4).

14. `Application/Features/LocalAuthenticationService.cs`: issue a one-time recovery code at sign-up, store only its hash in `account.json`, and accept either the current password or the code for a reset. *Done.*
15. Audit `ACCOUNT_CREATED`, `PASSWORD_RESET` and `PASSWORD_RESET_REJECTED`. *Done, with `RECOVERY_CODE_ISSUED` and `RECOVERY_CODE_REJECTED`.*
16. `Api/Endpoints/AuthEndpoints.cs`: rate limit `setup`. *Done.*
17. `Api/appsettings.json`: `AllowedHosts` becomes `localhost;127.0.0.1;[::1]`. The Worker rejects other hosts as well. *Done.*
18. Web: `signup.component.ts` shows the recovery code once; `forgot-password.component.ts` accepts it. *Done; Settings can replace the code.*
19. `Api.Tests`: a spoofed `Host` header is rejected; `setup` is rate limited; a reset writes an audit event; a wrong recovery code is rejected. *Done.*

**E. Data handling.** Done (section 11.5).

20. `Infrastructure/Persistence/DataPortabilityService.cs`: export and import `job-search-preferences.json` and `submissions.json`, with tests. *Done.*
21. Tell the user, before a CV upload and before an application is prepared, that CV text is sent to the configured LLM, and offer extraction by heuristics only (R14). Correct the Help Center entry that says DEMO mode keeps the app offline (`help-content.ts` L126–L128). *Done.*
22. Review the discovery adapters and the LLM base URL against the URL-import protections, and record the result here. *Done; the record is in section 11.5.*

**F. Housekeeping, if approved.** Not started.

23. `npm audit fix`, and replace `@angular-devkit/build-angular` with `@angular/build`; then make the npm audit step in CI blocking.
24. `nuget.config` according to decision D7.
25. Bundle the Inter and Material Symbols fonts with the web app instead of loading them from Google Fonts (R26).

Phase 1 is done when no extracted fact can become verified without a user action, a fresh install contains nobody's data, and every test passes.

## 9. Decisions needed before Phase 1

None of these was answered before Phase 1 was built. The last column says what was done in the meantime; where Phase 1 followed a recommendation, saying so is enough to keep it, and the other option can still be taken.

| # | Question | Recommendation | State after Phase 1 |
|---|---|---|---|
| D1 | Facts that earlier versions verified automatically: reset them to unverified, or leave them? | Reset them and show a review prompt. Leaving them keeps unconfirmed claims in use. | **Built as recommended** (section 10.4). To be confirmed. |
| D2 | Should Phase 1 build on `main` or on `Arvind/external-templates`? | Merge `Arvind/external-templates` into `main` first, then branch from `main`. | **Open.** Phase 1 was built on the Phase 0 branch, with inline templates. It changes seven components that the other branch also changes and adds four new ones with inline templates (section 11.7). Decide before Phase 2, which changes the Jobs and Settings pages heavily. |
| D3 | Sample data for trying the app: none, or an explicit "load sample workspace" action? | An explicit action whose facts are labelled as samples. Never loaded automatically. | **Built as a script** the user runs (`scripts/load-sample-workspace.ps1`, section 11.3). A button in the app is left open: it would put sample facts into a workspace that can later be switched to LIVE. |
| D4 | Gmail read access (`gmail.readonly` and four endpoints): remove it, or keep it for reply tracking in Phase 5? | Remove it now and request it again when a feature needs it. | **Open.** Not touched. |
| D5 | LinkedIn and Indeed form adapters, typing that imitates a person, and saved searches on their result pages: keep, restrict or remove? | Remove the two adapters and the typing imitation, and stop recommending those sites for saved searches. Keep the generic adapter for company career sites. | **Open.** Not touched. |
| D6 | Show every job in the Jobs list with sponsorship as a badge and a filter: now or in Phase 2? | Phase 1. It is a small change and jobs currently disappear. | **Not built in Phase 1. Built in Phase 2** (section 13.1, step 2.1), together with the sponsorship statuses it needs for the badge. |
| D7 | Add `<clear />` and package source mapping to `nuget.config`? | Yes, unless a private feed is required for this repository. | **Open.** Not touched (group F). |
| D8 | Password recovery: one-time recovery code, or current password only? | Recovery code, shown once at sign-up. | **Built as recommended** (section 11.4). To be confirmed. |

## 10. Phase 1, PR 1: candidate facts and resume import trust

Implemented on the branch `arvind-tatpudi-global-career-agent` between 23 and 25 November 2026. It covers group A of section 8 and nothing else. Groups B to F are untouched. Two independent code reviews were run, one on the first version and one on its fixes. Together they found ten defects. All are fixed, and 10.5 lists each one with its tests.

### 10.1 The rule

**A fact is used only when the signed-in user has marked it verified.** Nothing read from a resume, by a model or by the built-in rules, is ever stored as verified, and nothing is stored at all until the user has seen it and accepted it.

The rule is enforced in six places:

| Where | What it guarantees |
|---|---|
| `Domain/Entities/CandidateFact.cs` | `Create` and `CreateImported` always return an unverified fact. `SetVerification(true, userId)` records who verified. Replacing a fact's value with a document's wording withdraws its verification. `IsTrusted()` says whether a fact may be used: it must be verified, and a fact read from a document must also name the user who verified it. |
| `Application/Features/CandidateFactService.cs` | `SetVerificationAsync` is the only method that verifies. It is reached only from `POST facts/{id}/verify` and `POST facts/{id}/invalidate`, and it writes `FACT_VERIFIED` or `FACT_INVALIDATED`. `ListVerifiedAsync`, which matching, discovery, tailoring, emails and form answers all read, returns trusted facts only. A document fact that the file marks verified without a user is therefore not used, whether or not the migration below has run. |
| `Agents/AgentOrchestrator.cs` | A job keeps the skills it was matched on. Before that stored match is used for a resume change, a cover letter or an email, it is checked against the facts as they are now; if it names a skill that is no longer verified, the job is matched again first (`MatchIsOutOfDateAsync`). |
| `Application/Features/CandidateFactMapper.cs` | The API reports `isVerified` from `IsTrusted()`, so every page shows a fact the way the application treats it. |
| `Application/Features/AutoVerifiedFactMigration.cs` | At every start and after a data import, it makes the stored data agree with that. A document fact that is marked verified without naming a user is set back to unverified, unless the audit trail shows that the user verified it (10.4). |
| `Application.Tests · FactVerificationGuardTests` | Reads the production source and fails if a file other than the fact service verifies a fact (the migration may only withdraw a verification), if any file assigns `IsVerified` or `VerifiedBy` or constructs a `CandidateFact` directly, if code other than the migration reads the stored `IsVerified` flag instead of asking `IsTrusted()`, or if the verifying service method is called from anywhere but the two routes. It is a tripwire for the ways this went wrong before, not a proof. |

### 10.2 The import flow

1. **Upload** (`POST /api/settings/master-resume`) stores the file and sets the master resume path. It reads nothing, sends nothing to a model, and changes no profile, fact or preference.
2. **Preview** (`POST /api/candidate-profile/import/preview`) reads the master resume and returns what it would add. It writes nothing; the endpoint records one `RESUME_IMPORT_PREVIEWED` audit event. The preview is kept in memory for two hours (`ResumeImportPreviewStore.cs`).
3. **Confirm** (`POST /api/candidate-profile/import/confirm`) names the preview and lists what the user accepted. Only those items are stored, as unverified facts with their source.

What a preview contains:

| Part | Content |
|---|---|
| Items | Each proposed fact with its type, the text, the section, the paragraph and the source line (at most 300 characters), and a status: `NEW`, `DUPLICATE` (the profile has a fact with the same type, name and value) or `CONFLICT` (same type and name, different value). |
| Profile | Name, current role and current company as the resume gives them, beside the saved values: `NEW`, `SAME`, `CONFLICT`, or `NONE` when none was found. |
| LinkedIn | The address written in the resume, beside the one the user entered and the one accepted from an earlier resume. |
| Unsupported | Text a model returned that the resume does not support as it stands, each with the reason. It has no id and cannot be confirmed. |
| Imported earlier, not in this document | Facts from an earlier resume that this one does not contain word for word. For information only; nothing is deleted. |
| Warnings | For example that the AI provider failed and the built-in rules were used, that it returned no facts, that the resume was longer than the 8,000 characters sent, or that a line was too long to store as one fact. |

How text becomes a proposal:

- **Every proposed fact is the resume's own text.** When a model is used, each value it returns is looked up in the document (`ResumeEvidenceLocator.cs`), and what is proposed is what the document says, never what the model said.
  - *Names.* A skill, and the profile's name, role and company, are names. A name is proposed only when it stands word for word within one line, and in that line's spelling. Words that meet only across a line break ("Azure" ending one line and "DevOps" starting the next), or as separate items of a list, are not a name.
  - *Sentences.* Experience, education, certifications and preferences are sentences. The proposal is the whole line the sentence stands in, never a part of it. A part can say something else than the line does: "visa sponsorship required" is a part of "No visa sponsorship required". If the model reworded a line, or put a sentence together from up to three consecutive lines, those lines are proposed one by one, provided the model's wording accounts for at least 60% of their words. Lines are never joined into a new text. If fewer than 75% of the value's words are found together, the value is listed as unsupported.
  - *Lists.* A preference line that is a plain list ("Remote, UK, Europe") is proposed item by item, by the built-in rules and after a model alike. A line with a label in front ("Locations: UK, Europe"), one that rules something out, or one with a part that is only a number stays whole. A comma inside brackets or inside a number separates nothing: "Salary expectation £60,000" is one item, and so is "Kubernetes (1,000+ nodes)".
  - *Ruling out.* A line that rules something out says "no", "not", "without", "except" or the like (the words are in `ResumeTextExtractor.cs`, `RulingOutRegex`; "no-code" and "non-profit" do not count). Such a line is never taken apart and is not evidence for a name. "Java" is not proposed as a skill from "No Java experience", "Paris" not as a preference from "Anywhere except London, Paris", and "Contoso" not as the current company from "Not at Contoso since 2020". The same holds for what such a line announces: under "Not open to:", the lines that follow are not read until the next heading or the next line that announces something, because where the list ends cannot be told. A heading or a label that rules something out ("Certifications (not completed)", "Skills (not used professionally): Rust, Go") does not start a section of facts. A model's value that is written only in such a place is listed as unsupported with that reason.
- **A certification or a preference needs its own section.** Both the built-in rules and the check on a model's answer accept one only from a part of the resume under a "Certifications" or "Preferences" heading (or one of the synonyms listed in `ResumeTextExtractor.cs`). The words "remote", "Azure" or "UK" elsewhere in the resume produce nothing.
- **How the built-in rules read a resume.** A heading is a line of at most 40 characters that names a known section; a short remark in brackets after it ("Work Experience (10+ years)") is not part of the name. Headings for facts start a section; other known headings ("Languages Known", "Personal Details", "Projects" and so on) end the section above them, and what stands under them is not read as facts. Every line of a section that has a letter in it is proposed; there is no cap per section. "Skills: C#, Azure" on one line labels that line; in a resume that has no heading on a line of its own, such a label starts a section instead, and a label for something else ("Languages: English, German") ends it. A short line that only announces what follows ("Tools:") is not a fact. Under "Experience", "Responsibilities" and "Key achievements:" are labels inside a job and do not end the section; "Projects" or "Achievements" without a colon is a section of its own. Without an Experience or Education section, at most four dated lines and three lines naming a degree are proposed, and only from the part before the first heading. Without a Skills section, a skill is proposed only where one of a fixed list of names is written as a word. A current company is taken only from a line whose dates say that the job goes on ("2021 - Present", "since 2021"); the word "current" elsewhere in a line is not enough.
- **Nothing is filled in.** An empty answer from a model stays empty, and the preview says that the provider returned no facts instead of showing an empty result as if it described the resume. The Demo provider no longer invents a name or a role. When no model is configured, or the configured one fails or answers with something other than the requested JSON, the built-in rules read the resume and the preview says so.
- **A Word paragraph is read as it shows on the page.** Word stores a tab and a line break as elements, so the paragraph's plain text runs the words together ("Engineer at Contoso", a tab, "2021" reads "Engineer at Contoso2021"). The reader now also returns the paragraph as displayed (`ResumeParagraph.DisplayText`): a tab becomes a space and a line break starts a new line with the same paragraph number. Text deleted with change tracking on, the instructions of a field, and the paragraphs of a text box (which are read as paragraphs of their own) are left out of it. The plain text is unchanged, because resume edits are matched against it.
- **The resume is data in the prompt.** The instruction comes first, the resume sits between two markers, and lines in the resume that look like a marker are neutralised. The offline Demo provider is not called at all; the built-in rules are used directly and the method is recorded as `HEURISTIC`.

What a confirmation does, in this order:

1. Refuses with 409 when the preview is unknown or expired, or when the resume file no longer has the hash the preview was made from.
2. Refuses with 400 when an item id or profile field was not proposed, when nothing is selected, when the LinkedIn URL is accepted but none was found, when the accepted fields would leave a profile without a name or a current role, or when a chosen item has no text. All of this is checked, and the evidence for every chosen item is built, before the first write. A refused request therefore stores nothing.
3. From the first write on, the request runs to the end even if the browser goes away, so an import is not left half done.
4. For each accepted item, compared with the facts as they are now: a new fact is stored unverified with its source; a fact that already exists with the same value gains the resume as a source (or is skipped if that resume is already recorded); a fact with a different value is replaced only when its id is in `replaceValueItemIds`, and is otherwise kept and reported as skipped.
5. Updates only the accepted profile fields, and stores the LinkedIn URL only when accepted. A URL the user entered in Settings is never overwritten.
6. Writes `FACT_CREATED`, `FACT_SOURCE_ADDED`, `FACT_VALUE_REPLACED`, `PROFILE_UPDATED_FROM_IMPORT`, `LINKEDIN_URL_ACCEPTED_FROM_IMPORT` as they apply, and one `RESUME_IMPORT_CONFIRMED`.

Confirming the same preview twice, or importing the same file again, stores nothing twice. Confirmations run one at a time. No path in the import deletes a fact.

### 10.3 Changes by layer

| Layer | Change |
|---|---|
| Domain | New `FactProvenance` (document name, SHA-256, section, paragraph, excerpt, method, provider, model, time). `CandidateFact` gains `Provenance` (source history, last 10 documents), `VerifiedBy`, `CreateImported`, `WithSource`, `ReplaceValue`, `IsTrusted()`, `NeedsReview()` and `WithVerifier`. Both new stored properties are optional, so existing files load unchanged. |
| Application | `ResumeAnalysisService` rewritten as `PreviewAsync` and `ConfirmAsync`; `AnalyzeAndSaveAsync` and `ResumeAnalysisSummary` removed. New `ResumeTextExtractor`, `ResumeEvidenceLocator`, `ResumeImportPreviewStore`, `AutoVerifiedFactMigration`, `CandidateFactMapper`, `ICandidateFactBackup`, `ResumeImportUnavailableException`, `ResumeImportSelectionException`. `CandidateFactService` gains `AddImportedAsync`, `AddSourceAsync`, `ReplaceValueFromSourceAsync`, `CountNeedingReviewAsync`, and `ListVerifiedAsync` now returns trusted facts. `ResumeParagraph` gains the optional `DisplayText`. |
| Agents | `DemoLlmProvider.ResumeProfile` uses the same rules as the application: no invented name or role, no keyword guesses, and an instruction after the resume is not read as part of it. `AgentOrchestrator` matches a job again before "Prepare application" or a recruiter email when its stored match names a skill that is no longer verified. |
| ResumeAutomation | `OpenXmlResumeDocumentService.ReadAsync` fills `DisplayText` for a paragraph that does not read as its plain text: one with a tab, a line break, tracked deletions, a field or a text box. Writing a tailored resume is unchanged. |
| Infrastructure | `JsonCandidateFactBackup` copies the facts file before the migration changes it. |
| Contracts | New `ResumeImportContracts.cs`: `CandidateFactResponse` (adds `needsReview` and `provenance`), `ResumeImportPreviewResponse`, `ConfirmResumeImportRequest`, `ResumeImportResultResponse` and their parts. `DashboardResponse` gains `factsNeedingReview`. |
| API | New `ResumeImportEndpoints.cs`. The fact endpoints return `CandidateFactResponse`. The upload no longer analyses. `POST /api/data/import` runs the migration and reports `factsResetForReview`. `Program.cs` runs the migration before the first request. |
| Web | New page `profile/import` (`resume-import.component.ts`): an explicit "Find facts in this resume" step that names who reads the resume, then a review in which nothing is ticked in advance. Profile: source, excerpt and reader for each imported fact, a "Needs review" filter and a banner. Dashboard: a prompt while facts are waiting. Settings: says after an upload that nothing was added, and no longer puts a resume's LinkedIn URL into the field for the user's own. |

Two response shapes changed for existing endpoints. `POST /api/settings/master-resume` no longer returns `analysis`; it returns `importReviewAvailable`. The fact endpoints return the same properties as before plus `needsReview` and `provenance`, and `isVerified` is now true only for a fact that is in use (10.1).

### 10.4 Existing data

Decision D1 was applied as recommended: reset and prompt.

Earlier versions verified every fact they read from a resume. Such a fact looks like this in `candidate-facts.json`: read from a document (`sourceType` other than `MANUAL`), `isVerified: true`, and no `verifiedBy`, a property that did not exist then. This version does not use such a fact, whatever else happens (10.1). `AutoVerifiedFactMigration` then makes the file say so. For each one it looks at the latest audit event that records a decision about the fact's verification (`FACT_VERIFIED`, `FACT_INVALIDATED`, `FACT_VALUE_REPLACED` or `FACT_VERIFICATION_RESET`):

| The latest decision | Result |
|---|---|
| `FACT_VERIFIED`. Only the user's own action ever wrote that event, so the user verified the fact and has not withdrawn it since. | Stays verified. `verifiedBy` is filled in from the event. |
| Anything else, or no event at all | Set to unverified. A `FACT_VERIFICATION_RESET` event is written. |

Before the first change, `candidate-facts.json` is copied byte for byte to `backups/pre-fact-review-<time>/`. If the store found that file damaged and read its own last good copy (`candidate-facts.json.bak`) instead, that copy is the one kept. One `AUTO_VERIFIED_FACTS_RESET` event records how many facts were reset, how many were kept, and where the copy is.

Never changed: facts the user typed in (`MANUAL`), facts that are already unverified, the profile in `candidate.json`, preferences, and any other file. No fact is deleted, and no value, name, source or timestamp of a kept fact changes.

It runs at every start, before the first request is served, and after a data import, so an older export cannot bring automatically verified facts back. After an import it runs to the end even if the browser goes away. A second run finds nothing to do and takes no second copy. After the first run it no longer depends on the audit trail, because verification now records the user on the fact itself.

If it fails, for example because the copy cannot be written, the error is logged and the application starts or the import completes all the same. Nothing is lost by that: the facts in question are unused and show as needing review in any case, and the check runs again at the next start. Until it has run, a fact the user verified in an earlier version also shows as needing review, because nothing in the file names who verified it yet.

For the user: the Dashboard and the Profile page show how many facts need review, and say when they come from an earlier version. Matching, discovery and form answers use fewer facts until the review is done. That is the intended effect of D1.

Measured on a data directory in the earlier format with five facts (three verified automatically, one verified by the user, one typed in): three reset, one kept, one untouched, profile unchanged, and the copy had the same SHA-256 as the original file.

### 10.5 Verification

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **562 passed**, 0 failed, 0 skipped (312 at the baseline). Domain 98, Application 277, Agents 18, Integration 60, Logging 42, Api 47, Worker 20. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **562 passed.** |
| `npm test -- --watch=false` | **48 passed** in 11 spec files (28 in 7 at the baseline). |
| `npm run build` | Passed. Initial bundle unchanged at 789 kB raw; the import page is a 22 kB lazy chunk. |
| `scripts/smoke-test.ps1` against an empty data directory | Passed. |
| Live run in a browser against a throw-away API | On the final code, with the offline provider: upload, preview, confirm, review and verify in the browser, then a job matched on the verified skill, the verification withdrawn, and the application prepared. The resume was a Word file with a tab, a line break, a number with a thousands separator, a hyphenated employer, a three-letter certification and a "Not open to:" block; the preview read each of them as 10.2 describes. Nothing was ticked in advance, 14 facts were stored unverified, and the prepared letter did not name the skill whose verification had been withdrawn. An earlier run on the first version also covered a second resume, a restart and a data directory in the earlier format. |
| Deliberate defects | 24 defects were put into the production code one at a time and removed again. Examples: listing facts by the stored flag, matching a name across lines, proposing a part of a line, reading what "Not open to:" announces, splitting a number at its comma, counting any earlier verification, letting a confirmation be cancelled midway, stopping the start when the check fails, using a stored match as it stands. The tests failed for every one. |

One existing test changed. `Api.Tests · LoggingAndRegressionTests.MasterResumeUpload_KeepsTheConfiguredLlmProviderAndApiKey` asserted the defect: that an upload returns an analysis and creates a profile and facts. Its assertions about the LLM settings are unchanged. The others now assert that the upload creates nothing and that the same resume reaches the profile through preview and confirmation, unverified. `Application.Tests · ResumeAnalysisServiceTests` was rewritten because the method it tested no longer exists; its one earlier case continues as `Confirm_StoresTheResumeLinkedInUrl_OnlyWhenAccepted_WithoutOverwritingTheManualOne`.

The regression tests required by section 6, item 7:

| Required | Test |
|---|---|
| Import never creates a verified fact | `Application.Tests · ResumeAnalysisServiceTests.Confirm_StoresOnlyTheAcceptedFacts_AndNeverVerifiesThem`, `ImportedFacts_AreNotUsed_UntilTheUserVerifiesThem` |
| Re-import keeps manual and verified facts | `…Reimport_KeepsManualAndVerifiedFacts_AndDeletesNothing` |
| A fact the user unverified does not return verified | `…Reimport_AFactTheUserUnverified_DoesNotComeBackVerified` |
| An existing profile is not overwritten | `…Confirm_DoesNotChangeTheProfile_UnlessAFieldIsAccepted`, `Preview_ShowsProfileFieldsBesideTheSavedProfile_WithoutChangingIt` |
| A differing value is reported as a conflict | `…Preview_TellsNewFactsFromOnesAlreadyOnTheProfile_AndFromOnesWithADifferentValue`, `Confirm_LeavesADifferentExistingValueAlone_UnlessTheUserChoosesTheResumeValue` |
| Duplicates are not created twice | `…Confirm_DoesNotStoreAFactTwice_AndRecordsTheResumeAsASourceInstead`, `Confirm_ImportingTheSameResumeAgain_CreatesNothingNew`, `Confirm_SentTwiceAtTheSameTime_StoresEachFactOnce` |
| Provenance is recorded | `…Preview_ProposesEachFactWithTheLineItWasReadFrom`, `Confirm_OfAFactExtractedByAModel_RecordsTheProviderAndModel_AndCapsTheExcerpt` |
| A keyword does not create a preference or a certification | `…Preview_AKeywordInTheResume_DoesNotBecomeAPreferenceOrACertification`, `Preview_WithAModel_DoesNotTakeACertificationOrPreferenceFromOutsideItsSection`; `Agents.Tests · DemoLlmProviderTests.ResumeProfile_DoesNotTurnWordsInTheResumeIntoCertificationsOrPreferences` |
| An empty answer from the model is not replaced by guesses | `…Preview_WithAModel_AnEmptyAnswerIsNotReplacedByGuesses`, `Preview_WithAModelThatAnswersNothing_SaysSo_AndFillsNothingIn` |
| After an upload no fact is verified and the dashboard's verified count is unchanged | `Api.Tests · ResumeImportApiTests.Upload_StoresTheResume_AndAddsNothingToTheProfile`, `Confirm_SavesOnlyWhatWasAccepted_AsUnverifiedFactsWithTheirSource` |
| An unverified CV fact does not appear in a match, a discovery request or a form answer set | `Api.Tests · ResumeImportApiTests.ImportedFacts_StayOutOfMatchingDiscoveryAndFormAnswers_UntilTheUserVerifiesThem`. It also checks that each of the three uses the fact once the user verifies it. |
| `CandidateFact.Create` is unverified | `Domain.Tests · CandidateFactTests.Create_IsNeverVerified_WhateverTheSource` |
| Provenance survives a JSON round trip | `Domain.Tests · CandidateFactTests.Fact_WithProvenance_SurvivesAJsonRoundTrip` |
| A file without provenance still loads | `Domain.Tests · CandidateFactTests.Fact_WrittenByAnEarlierVersion_LoadsWithoutProvenanceOrVerifier`; through the real store in `IntegrationTests · CandidateFactStoreCompatibilityTests` |

The defects the first code review found, and the tests that now hold each fix:

| Finding | Fix | Tests |
|---|---|---|
| 1. A name could be matched across two lines: "Azure" ending one line and "DevOps" starting the next gave the skill "Azure DevOps". | A name must stand within one line. | `Application.Tests · ResumeEvidenceLocatorTests.AName_IsNotPutTogetherFromWordsOnDifferentLines`, `AName_IsNotPutTogetherFromSeparateItemsOfOneLine`; `ResumeAnalysisServiceTests.Preview_WithAModel_ASkillIsNotPutTogetherFromTwoLines_OrTakenFromALineThatRulesItOut` |
| 2. A part of a line could be stored without the "no" beside it: "No visa sponsorship required" gave the preference "visa sponsorship required". | A sentence is proposed as the whole line. A line that rules something out is never taken apart and is not evidence for a name. | `…ResumeEvidenceLocatorTests.ASentence_ComesBackAsTheWholeLine_NeverAsAPartOfIt`, `ALineThatRulesSomethingOut_IsNotEvidenceForAName`; `ResumeAnalysisServiceTests.Preview_WithAModel_ASentenceIsProposedAsTheWholeLine_SoWhatStandsBesideItIsNotLost`; `ResumeTextExtractorTests.OnlyAPlainListIsTakenItemByItem`, `ALineThatRulesSomethingOut_IsNeverTakenApart` |
| 3. Word paragraphs lost their tabs and line breaks, so words ran together ("Contoso2021"). | The reader returns the paragraph as it shows on the page. | `IntegrationTests · OpenXmlResumeDocumentServiceTests.Reading_GivesAParagraphWithItsTabsAndLineBreaks_BesideTheTextThatResumeEditsMatch`; `Api.Tests · ResumeImportApiTests.AWordResume_IsReadWithItsTabsAndLineBreaks_SoWordsDoNotRunTogether`; `Application.Tests · ResumeTextExtractorTests.ALineBreakInsideAParagraph_StartsANewLine_WithTheSameParagraphNumber` |
| 4. A proposal without text made a confirmation fail after it had already stored other items, and the failure was reported as a bad request. | A preview proposes no item without text. A confirmation checks everything before the first write, and cannot be cancelled after it. Selection errors have their own exception type. | `Application.Tests · ResumeAnalysisServiceTests.Confirm_OfAnItemThatCannotBeStored_IsRefusedBeforeAnythingIsWritten`, `Confirm_OnceItHasStartedWriting_WritesEverything_EvenWhenTheRequestIsCancelled`, `Confirm_OfARequestThatWasCancelledBeforeItStarted_WritesNothing`; `ResumeTextExtractorTests.Clean_RemovesBulletsAndExtraSpace_AndCleaningAgainChangesNothing` |
| 5. After a data import the reset could be skipped (the browser went away, or a write failed) while the imported facts stayed in use as verified. | Trust is decided when facts are read (`IsTrusted`), so it does not depend on the migration having run. After an import the migration is not cancellable. | `Application.Tests · CandidateFactServiceTests.ADocumentFactMarkedVerifiedWithoutAUser_IsNotUsed_WhetherOrNotTheMigrationHasRun`; `Domain.Tests · CandidateFactTests.IsTrusted_NeedsAVerifiedFact_AndForAFactReadFromADocumentTheUserWhoVerifiedIt`; `Api.Tests · ResumeImportApiTests.WhenTheStoredFactsCannotBeTidiedUp_TheApplicationStillStarts_AndUsesNoFactTheUserDidNotVerify` |

The first review's smaller notes that led to a change: the migration counts only the latest decision (`Application.Tests · AutoVerifiedFactMigrationTests.AVerificationThatWasWithdrawnLater_IsNotTheUsersDecisionAnyMore`, `TheLatestDecisionCounts_InWhateverOrderTheAuditTrailHoldsThem`); the copy is taken from the store's last good file when the facts file was damaged (`IntegrationTests · CandidateFactStoreCompatibilityTests.Migration_WhenTheFactsFileWasDamagedAndTheStoreReadItsLastGoodCopy_KeepsACopyOfThatOne`); a failed check no longer stops the start (the API test in row 5); more headings end a section (`Application.Tests · ResumeTextExtractorTests.AnyOtherHeading_EndsACertificationsSection`); an empty answer from a model is reported as such (`ResumeAnalysisServiceTests.Preview_WithAModelThatAnswersNothing_SaysSo_AndFillsNothingIn`, and the import page spec); the guard tests cover `VerifiedBy`, `WithVerifier` and reads of the stored flag.

The defects the second review found in the fixed version, two of medium and three of low severity:

| Finding | Fix | Tests |
|---|---|---|
| 6. A job keeps the skills it was matched on. After a fact was reset, or the user withdrew a verification, "Prepare application" and recruiter emails still used that stored match, so the skill reached the prompts. | The stored match is checked against the facts as they are now, and the job is matched again first when it names a skill that is no longer verified. | `Api.Tests · ResumeImportApiTests.AJobMatchedOnAFactThatIsNoLongerVerified_IsMatchedAgain_BeforeItsSkillsAreUsed` |
| 7. The check for "no" and "not" looked at one line only and at a short list of words. "Not open to:" followed by "Relocation, Night shifts" gave both as preferences, "Skills (not used professionally): Rust, Go" gave both as skills, and "Anywhere except London, Paris" gave "Paris". | What a line that rules something out announces is not read. A label or heading that rules something out starts no section of facts. The words now include "without", "except", "excluding", "other than", "avoid", "lacking" and "none". | `Application.Tests · ResumeTextExtractorTests.WhatALineSuchAsNotOpenToAnnounces_IsNotReadAtAll`, `ALabelOrAHeadingThatRulesSomethingOut_DoesNotStartAFactSection`, `RulesSomethingOut_FindsALineThatSaysNoNotWithoutOrExcept`; `ResumeEvidenceLocatorTests.WhatALineSuchAsNotOpenToAnnounces_IsNoEvidence` |
| 8. A number was split at its thousands separator: "Salary expectation £60,000" gave "Salary expectation £60" and "000". | A comma between two digits or inside brackets separates nothing, and a part without a letter is not an item. | `…ResumeTextExtractorTests.ANumberOrBracketedText_IsNotSplitAtItsComma_AndASingleLetterCanBeASkill`, `OnlyAPlainListIsTakenItemByItem` |
| 9. The built-in current company was cut at a hyphen ("Hewlett" from "Hewlett-Packard") and could come from a past job whose line contained the word "current". | The name ends at a dash only when the dash stands between spaces. The line's dates must say that the job goes on. | `…ResumeTextExtractorTests.ACurrentCompany_KeepsAHyphenInItsName_AndEndsAtADashBetweenSpaces`, `ACurrentCompany_IsTakenOnlyFromALineWhoseDatesSayTheJobGoesOn_AndThatRulesNothingOut` |
| 10. "Projects" and "Achievements" after "Experience" did not end it, and in a resume without headings on their own line "Languages: English, German" was read as skills. | Those two are labels inside a job only when written with a colon. A label for something else ends the section. | `…ResumeTextExtractorTests.ProjectsOrAchievementsWithoutAColon_IsASectionOfItsOwn_AfterExperienceToo`, `InAResumeWithoutHeadingsOnTheirOwnLine_ALabelForSomethingElseEndsTheSkills` |

The second review's notes that led to a change: section lines of three characters or fewer ("PMP", "UK") and one-letter skills ("C", "R") are proposed (`…ResumeTextExtractorTests.AShortLineInASection_IsProposed_AndALineWithoutALetterIsNot`); a job line that ends with a colon is content (`AJobLineThatEndsWithAColon_IsContent`); brackets that hold a list are content, not a remark on a heading (`BracketsThatHoldAList_AreContent_NotARemarkOnAHeading`); text deleted with change tracking on and field instructions are not read (`IntegrationTests · OpenXmlResumeDocumentServiceTests.Reading_LeavesOutOfTheDisplayedText_WhatTheReaderOfTheDocumentDoesNotSee`).

Beyond these lists: the rest of the migration (`Application.Tests · AutoVerifiedFactMigrationTests`, and through the running API in `Api.Tests · ResumeImportApiTests.Start_PutsFactsVerifiedWithoutTheUserBackToUnverified_AndLeavesEverythingElseAlone` and `DataImport_OfAnExportFromAnEarlierVersion_ResetsTheFactsItVerifiedWithoutTheUser`), the extraction rules and the evidence lookup (`Application.Tests · ResumeTextExtractorTests`, `ResumeEvidenceLocatorTests`), the model path through the API with a stand-in model (`Api.Tests · ResumeImportApiTests.Preview_KeepsOnlyWhatAModelReturnedThatTheResumeSays_AndRecordsWhichModelReadIt`), and Vitest specs for the import page, the Profile page, the Dashboard prompt, the Settings notices and the two API calls.

### 10.6 Differences from the design, open risks and decisions

This subsection is the report on PR 1 as it stood. Where the rest of the phase has dealt with an item since, the item says so.

Where the implementation differs from section 6:

- **The upload does not return a preview.** It stores the file only, and the preview is a separate request that the user starts. Otherwise the resume would still go to a model at upload, before the user is told (R14).
- **Model wording is never stored.** Section 6 said extracted items are stored with an excerpt. The implementation goes further: the stored text is the resume's, not the model's.
- **Provenance is a history**, not one record: a fact found in two resumes lists both.
- **Trust is decided when facts are read**, not only by the migration (10.1).
- **`PUT facts/{id}` is not included.** A fact still cannot be edited; a wrong one is deleted and added again. It is the remaining part of task 4. *Added since (section 11.2).*

Open risks:

| Risk | Detail |
|---|---|
| Matching uses fewer facts after the update | The intended effect of D1. An install whose facts all came from a resume starts with none verified until the review is done. |
| Facts seeded by versions before #6 | Those versions created a default profile as `MANUAL` facts and wrote `FACT_VERIFIED` events for them, so they are indistinguishable from facts the user typed in and are not reset. Group C (neutral onboarding) is the place to deal with them. |
| A profile and a LinkedIn URL written by an upload in an earlier version | The reset covers facts only. A name, role and company that an earlier upload wrote to the profile, and a LinkedIn URL it stored, are left in place. The URL is still used as a form answer when the user has entered none. Both were copied from the user's own resume and are shown on the Profile page and in Settings; there is no button to remove the stored URL yet. |
| Evidence is a match of words, not of meaning | A model's value is accepted when its words stand in a line. A short name can stand there by coincidence ("C" in "John C. Smith", "Go" in "Go to market"). With a model, the "current" in "current company" is the model's reading: "Contoso" is accepted from "Previously at Contoso (2015-2019)", where the built-in rules would propose nothing. The line is shown beside every proposal for that reason, nothing is ticked in advance, and nothing is used before the user verifies it. |
| The strict rules can leave true things out | A certification written outside a "Certifications" section, a line a model summarised heavily, a skill named only where the resume rules something out ("Migrated to Kubernetes without downtime"), and everything under a line such as "Not open to:" up to the next heading is not proposed. The user can add it by hand. The thresholds (75% and 60%) are constants in `ResumeEvidenceLocator.cs`; the ruling-out words are English only. |
| Built-in rules are simple | They read sections by heading and split skills on commas. A heading they do not know does not end the section above it, so its lines are proposed under that section's type; a heading such as "Technologies" on its own line inside a job starts a skills section; the name and the role are simply the first lines before any heading. An unusual layout gives fewer or coarser proposals for review, never unverified claims in use. |
| PDF resumes in columns | A PDF is read as text lines (`Api.Tests · ResumeImportApiTests.APdfResume_IsReadLineByLine_AndImportedTheSameWay`). A layout in columns can give the lines in an odd order, so sections and proposals may be coarser. Every proposal is still a piece of the text and still waits for review. |
| A LinkedIn address behind a link | Only an address written in the text is found. Where the page shows "LinkedIn" and the address is the target of the link, nothing is detected; the user enters it in Settings. |
| Stored matches and drafts are snapshots | A job's score and matched skills are from the time it was analysed. They are worked out again before an application is prepared or a recruiter email is drafted, and when the job is analysed again; until then the Jobs pages show the earlier values. Resume changes, cover letters and emails drafted while a fact still counted as verified keep their text; each still needs the user's approval before anything is written or sent. |
| Tailoring still reads the plain text of a Word paragraph | The import reads a paragraph as it shows on the page. "Prepare application" reads the stored text, in which a tab is missing and text deleted with change tracking on is still present. That was so before PR 1 and belongs to group B. *Still so after group B: a change must quote the stored text, because that is the text the document writer replaces.* |
| Previews are in memory | A preview is lost when the API restarts and after two hours; the user starts the read again. Nothing was saved, so nothing is lost. |
| A data export is trusted as the user's own | Restoring an export restores its facts with the verifications recorded in it. An archive edited by hand to name a verifier would be accepted as verified. This is inherent to a restore; the import already replaces every data file. |
| The guard tests are a tripwire | They match source text, so code written to get round them would pass. They catch the mistakes that are likely, and the behaviour tests cover what they cannot. |
| R14 is only partly closed | No switch yet to read with the built-in rules while a provider is configured, and no notice before "Prepare application" (task 21). *Both added since (section 11.5).* |
| Pre-existing display defects were found | A filled `<a pButton>` shows its label in the link colour on the button colour, so "Add a job" on the Dashboard is unreadable. The "Invalid PrimeUI License" badge covers the bottom-right corner of every page. Neither is changed here; the new pages use outlined link buttons and have no bar fixed to the bottom of the window. |

Decisions for you:

1. **D1**: confirm reset-and-review, which PR 1 implements.
2. **D2**: PR 1 changed `profile.component.ts`, `settings.component.ts` and `dashboard.component.ts` with inline templates and added `resume-import.component.ts`. Merging `Arvind/external-templates` later means moving these templates too. Decide the order before more Angular work.
3. **The profile and the resume LinkedIn URL written by uploads in earlier versions**: keep them as they are, or clear the stored URL so that it has to be accepted in an import review?
4. **Fact editing** (`PUT facts/{id}`): include it in the next PR, or leave it out of Phase 1? *Built since (section 11.2).*
5. **Strictness**: keep the section rule for certifications and preferences, the whole-line rule and the ruling-out rule as they are, or relax one of them? Each leaves some true statements for the user to add by hand; relaxing one shows more proposals, still unverified and still for review. In the other direction: with a model, should a current company be proposed only from a line whose dates say that the job goes on, as the built-in rules require?

## 11. Phase 1: the rest of the phase

Implemented on the branch `arvind-tatpudi-global-career-agent` on 25 November 2026, on top of PR 1 (section 10). It covers groups B to E of section 8 and the fact-editing endpoint that was left over from group A. Four independent code reviews then read the result, and a run in the browser followed; what they found and what was done about it is in 11.6, and the descriptions in 11.1 to 11.5 are of the code after those fixes. Group F is not started. PR 1, the five steps below, the review fixes and this documentation are one commit each on that branch, in that order.

### 11.1 Generated content needs evidence (group B)

**The rule.** What the application proposes about the candidate comes from facts the candidate verified. A resume change is proposed, and an approval requested for it, only when it quotes the resume and names a verified fact as its evidence. A cover letter or a recruiter email is written only when at least one fact is verified. Where nothing can be proposed, nothing is, and the user is told why.

| Where | What it does |
|---|---|
| `Agents/Tools/Tools.cs`, `Prompts` | One layout for every prompt: the data in `### NAME` sections, then the line `### END_OF_DATA`, then the instruction. `Data`, `Line` and `List` write text from a posting, a resume or the profile so that it can neither open a section nor close the data: a run of three or more `#` becomes one, and a value that belongs on one line loses its line breaks. `Facts` lists the type and name of at most 40 verified facts. `VerifiedSkills` keeps, of the skills a job was matched on, only those that are verified now. |
| `CustomizeResumeTool` | Returns `ResumeChangeProposal(Changes, WithoutEvidence, NotInResume, ReplacedByEarlierChange)`. It asks no model when no fact is verified or the resume has no text. Of what a model returns, it keeps a change only when the text to replace stands in a paragraph of the resume, when the evidence names a verified fact, and when that text is still there after the changes kept before it. The first and the last test exist because the document writer applies the changes in order and skips text it cannot find: such a change could be approved and would then change nothing. Evidence is accepted as `CandidateFact:C#`, `C#` or `SKILL: C#`, and stored as `CandidateFact:C#`. |
| `GenerateCoverLetterTool` | Fails with a message, for a letter and for an email, when no fact is verified, without asking a model. Otherwise it lists the verified facts for the model and calls matched only the skills that are verified. |
| `Agents/AgentOrchestrator.cs` | "Prepare application" creates a resume version and an approval request only for changes that passed. Its result carries notes (`JobPipelineResult.Notes`) that say what was left out and why, and the application moves to "resume prepared" only when a resume version exists; a preparation that proposes nothing leaves an application that already has a resume where it is. A master resume that is on file but cannot be opened is reported as that, and no model is asked to change it. A recruiter email is refused before a run starts when nothing is verified (`NoVerifiedFactsException`; `Api/Endpoints/JobEndpoints.cs` answers 409 "No verified facts"). |
| The same file, `MatchIsOutOfDateAsync` | A stored match is renewed before it is used when a skill it names is no longer verified, and when a skill was verified after the job was matched. Without the second rule a user who verified facts because "Prepare application" asked for it got nothing for it. |
| `Application/Features/ResumeEvidenceCheck.cs` | **Evidence is checked again each time a change moves towards the resume**, because a fact can lose its verification after the change was proposed: the user withdraws or rewords it, an import replaces its value, or a backup is restored. The rule: every change names evidence, and everything it names is a fact that is verified now. Evidence that names no fact, as earlier versions stored it, does not count. It is applied when approval is requested (`ResumeService.RequestApprovalAsync`, 409), when the user approves (`ApprovalService.DecideAsync`, 409, audit event `APPROVAL_BLOCKED`; a rejection is always recorded) and when the approved change is applied (`ExecuteApprovedActionCommand`, 409 "Execution blocked", audit event `EXECUTION_BLOCKED`). Once the fact is verified again, the same approval goes ahead. |
| `Agents/Llm/DemoLlmProvider.cs` | Reads the data sections only and stops at `END_OF_DATA`, so an instruction is never taken for a skill, a paragraph or a fact. The stock sentence and "modern .NET technologies" are gone. It proposes a resume change only when a verified skill matches the job and the resume has a paragraph to rewrite, and its letter claims no fit without a matched skill. Its analysis reads only the posting's title and description, answers "Not stated" where the posting names no seniority, and says so when the posting names no skill it knows. |
| Web | `features/jobs/prepared-result.ts` words the result, "Nothing was prepared." included. The job page shows the notes above its tabs. It shows the evidence of a change against the facts as they are now: evidence that is no longer a verified fact is marked "not verified now", and a proposed change that lost its evidence carries a note that it cannot be approved or applied. |

On a fresh install "Prepare application" now answers: "Nothing was prepared. No resume change was proposed: no fact about you is verified yet, and a change needs a verified fact as evidence. No cover letter was drafted. No fact about you is verified yet, and a cover letter is written only from verified facts. Verify the ones you want to use on the Profile page." No approval appears.

### 11.2 Editing a fact (the rest of group A)

`PUT /api/candidate-profile/facts/{id}` with `{ name, value }`, each at most 1,000 characters, rewords a fact. `CandidateFact.Edit` withdraws the verification when the wording changes, because the new wording is not what was verified. The same wording, after trimming, changes nothing and writes nothing. Type, source and provenance stay. `CandidateFactService.EditAsync` writes `FACT_EDITED` to the audit trail, and the check of section 10.4 counts that event as a decision about the fact's verification. On the Profile page the pencil opens the two fields in place, with the note that a reworded fact is unverified, and not used, until the new wording is verified.

### 11.3 Neutral onboarding (group C)

- "Healthcare", "DICOM" and "Medical Imaging" are gone from the Demo provider's skill list. The placeholder for the resume path in Settings is `Resume.docx`.
- The author's name, employer, LinkedIn address and user name were replaced in 19 test, spec, script and documentation files by a fictional "Jordan Avery" at "Contoso".
- `src/ArvindJobHunter.Worker/logs/jobhunter-worker-2026-10-09.md` is deleted from the tree (R20).
- **Sample data (D3)** is a script, `scripts/load-sample-workspace.ps1`. It runs only when the user starts it, only in DEMO mode, and only on a workspace in which nothing has been entered: no profile, fact, master or country resume, resume library, job or job search preference. A job counts, because a real posting in the same workspace would be matched and tailored from sample facts once they are verified. It uploads the resume of a fictional "Sample Candidate", runs the same preview and confirmation as the app, and adds two jobs. The preview is read by the built-in rules, also when an AI provider is configured, so the sample resume is sent nowhere and reads the same on every computer. It never verifies anything, and stops when a fact comes back verified. Sample facts carry the source `master-sample-resume.docx`, and sample jobs the source `SAMPLE`. When it fails after the upload it says that the workspace is only partly loaded and has to be discarded.
- `scripts/smoke-test.ps1` uses that script on a fresh install, verifies the sample skills the way a user would, and then runs the approval flow. Every check stops the script when it does not hold: 401 without a session and after signing out, 409 for an execution before the approval, the status after approving, the result of the execution, the same receipt for a repeated key, and evidence on every proposed change. A run that reaches "smoke test passed" has proved each of them. Before, three of them printed "FAIL" and went on.

### 11.4 Account and host hardening (group D)

**Recovery code.** Creating the account issues a code of 20 characters in four groups, such as "K7QXM-2RWHD-9TBNC-P4VGA". It is drawn with the system's cryptographic generator from 30 letters and digits that are not mistaken for one another (no I, L, O, U, 0 or 1), which gives about 98 bits. `account.json` stores a PBKDF2 hash of it with a salt of its own, never the code. A typed code is the same code in lower case, with spaces, or without its dashes.

| Request | Behaviour |
|---|---|
| `POST /api/auth/setup`, `POST /api/auth/signup` | 200 with `{ recoveryCode }`, shown once. 400 when the account exists or the input is too short. |
| `POST /api/auth/reset-password` | Takes the user name, the new password and one proof: `currentPassword` or `recoveryCode`. When both are sent, the password decides. Success is 200 with `{ recoveryCode }`: the next code after a reset by code, the first code for an account that had none, and otherwise null. Every refusal is the same 400 with the same text; the reason goes to the log and the audit trail, and what was typed goes nowhere. A reset signs out every session. |
| `POST /api/auth/recovery-code` | Needs a session and the password. Issues a new code; the earlier one stops working. |
| `GET /api/auth/status` | Reports `recoveryCodeSet` to the signed-in owner only. An anonymous caller gets null. |

The account file is written before the account in memory and the sessions change, so a failed write leaves the old password and the open sessions as they were. A session is opened under the same lock as a reset, and only when the password it was checked against is still the account's: a login that was being checked while a reset ran opens no session. All five account requests are limited to 10 a minute per address. Audit events: `ACCOUNT_CREATED`, `PASSWORD_RESET`, `PASSWORD_RESET_REJECTED`, `RECOVERY_CODE_ISSUED`, `RECOVERY_CODE_REJECTED`. The log redactor masks a recovery code and a current password in any message that would carry one.

**Host filtering.** The API and the Worker answer only requests whose `Host` header is `localhost`, `127.0.0.1` or `[::1]`: `AllowedHosts` in both `appsettings.json` files. The framework's host filtering runs before authentication, rate limiting and every endpoint, and answers 400. When the setting is missing or names no host (blank, or only separators), the framework would answer every host; both hosts put the same three names in its place (`PostConfigure<HostFilteringOptions>` in each `Program.cs`), at the start and when the file is edited while the process runs. `*`, `0.0.0.0` and `[::]` each stand for every host and are still honoured when someone configures them; the API and the Worker then log a warning at every start and when the setting changes.

**Requests from another site.** A browser lets any page post to another site without asking that site first, as long as the request looks like a form post. The account requests accept JSON only, so such a post was already refused by the endpoint (a test holds that), but it had been counted by the rate limiter by then, and enough of them would have locked the owner out of signing in. `Api/Auth/OwnWebAppOnly.cs` now runs before the rate limiter: a request that is not a GET, HEAD or OPTIONS and whose `Origin` header names neither the web app (`Web:BaseUrl`) nor the API itself gets 403, uncounted. `Origin: null`, which a browser sends for a local file or a sandboxed frame, is refused as well. A script or a tool sends no `Origin` header and is not affected.

**Web.** Sign-up shows the code once and goes on only after the user confirms that it is saved, also when the automatic sign-in fails. "Forgot password" offers the two proofs and shows the code a reset issues: "the next one" after a reset by code, "its first one" for an account that had none. Settings has an "Account recovery" card. The code is held in the page's memory only; nothing is written to browser storage.

### 11.5 Data handling (group E)

**Backup (task 20).** An export now holds `submissions.json` and `job-search-preferences.json`. The rule is: every data file except `account.json`, `google-token.json` and `secrets.json`. `Api.Tests · DataHandlingApiTests.ABackup_HoldsEveryDataFileAndNoSecret_AndBringsBackTheSearchPreferencesAndTheBrowserApplications` holds it. It uses the application until its data files are written, and fails when one of them is neither in the export nor one of the three.

An import replaces each file it carries, with two exceptions. The API key saved on this computer is kept, as before. And the applications that were submitted today (UTC, as the daily cap counts them) stay on record: an older backup does not know them, or knows them as not yet submitted, and taking its word would give the day's submissions back to each site's cap (`DataPortabilityService.KeepTodaysSubmissions`). Before this phase an import did not touch `submissions.json` at all.

**What leaves the computer (task 21).**

- A notice (`Web/src/app/shared/llm-notice.component.ts`) stands beside the buttons that start AI work: on the Jobs page, on the job page, and in Settings under the execution modes. It asks for the saved settings each time it is shown, and when they cannot be read it says so instead of repeating what it knew before.

  | Provider | What the notice says |
  |---|---|
  | One with an API key | Its name, model and host, and what each action sends. For an analysis: the job's title, company and description, and the names of the verified skills. For an application also: the candidate's name, the names of the verified facts, and the text of the master resume used for the job, contact details included. For a recruiter email: the job title, the company, the name and the names of the verified facts. That a job which was not analysed yet, or whose match is out of date, is analysed first, which sends its description as well. And that all of this holds in DEMO and DRY_RUN too. |
  | Demo | Nothing is sent to an AI provider. |
  | One without an API key | Nothing is sent to it, and the work fails until a key is saved. |

- The import page has "Read it on this computer instead". Ticked, the preview request carries `?builtInRulesOnly=true`, `ResumeAnalysisService.PreviewAsync` skips the model and the method is recorded as `HEURISTIC`. The page sends the same parameter whenever it says that nothing is sent (the Demo provider, or a provider without a key), so the request cannot do otherwise. Before it reads the resume it asks for the saved settings again, and when the provider was changed since the page was opened it stops and shows where the resume would go now.
- The audit event of a preview says who read the resume and whether its text left the computer: "read by OpenAI gpt-4o-mini", "read by built-in rules on this computer, without asking an AI provider", "read by built-in rules" (the Demo provider), or "read by built-in rules, after Gateway gave no usable answer (the resume text was sent to it, or an attempt was made)". The last one is new: a provider that failed after it was asked used to be recorded with the same words as one that was never asked. `LlmNotAskedException` marks the two cases in which nothing is sent (no API key, an address that may not be used), and the preview carries `llmAskedWithoutResult`.
- Help Center: the entry on the execution modes no longer says that DEMO keeps the app offline. Three entries are new: what is sent to the AI provider, the recovery code, and what a backup contains. The descriptions of DEMO and LIVE in Settings, and the question before LIVE is switched on, say what the mode does, application forms included.
- Three fixed sentences said more than the app does once a provider is configured, and were reworded. The sign-in page says that the data is stored on this machine and that job and resume text goes to an AI provider only if one is set up. The side navigation and the Approvals page say what an approval covers: no email is sent, no application is submitted and no document is written without one.

**Review of outbound requests (task 22).** Every place where the backend opens a connection, compared with the protections of the URL import (`Infrastructure/Jobs/HttpJobPostingFetcher.cs`: http and https only, public addresses only, every redirect checked, 2 MB, 20 seconds).

| Client | Target | Finding | Action |
|---|---|---|---|
| URL import | A URL the user enters | Protected as described. | None. |
| Greenhouse, Lever and Arbeitnow adapters | Fixed https hosts with board names from code. No user input reaches the address. | They follow redirects and read each response whole. The public-address check was deliberately not added: the hosts are fixed, and the check would break a set-up behind a proxy on a private address. | Size limit, redirect rule and a status for each source are Phase 2 (R13; section 12.3, step 2.5). |
| AI provider | The base URL from Settings or from configuration. It receives postings, resume text and the API key. | Any absolute URI was accepted, `ftp:` and `file:` included, and so was an address with a password in it. Redirects were followed, with the request body. | **Fixed.** `Agents/Llm/LlmEndpoint.cs`: http or https only; no user name or password in the address; and no query or fragment, which would be stored and never sent, because requests go to `chat/completions` under the path. Settings refuses anything else and the page shows the reason (`Web/src/app/core/auth.interceptor.ts`, `describeError`), and the provider checks again before each request. With the Demo provider selected the Settings form hides the address, so an address it still carries is saved only when it could be used; a refused one is not saved by choosing Demo next. The audit event of a save writes the address as scheme, host and path only (`LlmEndpoint.ForDisplay`), which matters for an address that an earlier version or the configuration left behind. Redirects are not followed and are reported with their target. Plain http to another computer is allowed with a warning. A loopback or private address stays allowed: a model server on the user's own computer or network is the private set-up the plan asks for. |
| Google OAuth and Gmail | Fixed Google hosts | Nothing to change. | None. |
| Worker (documents and browser) | `Worker:BaseUrl` from configuration; loopback only, shared secret | The Worker now refuses other host names as well (11.4). | Done in group D. |
| Pages opened in the visible browser | A URL the user enters, or a saved search | http and https only (`Api/Endpoints/SubmissionEndpoints.cs`, `Worker/Program.cs`). | None. |

Two things were found beside the clients. The URL of a job is stored as it was given, by hand, by import or by discovery; nothing fetches it unchecked, and making it canonical is part of Phase 2 (step 2.6). And a restore trusts the paths in its archive (R27).

Secrets were checked against the same list. The API key and the Google client secret are in the protected store, the Google tokens are encrypted, the recovery code is stored as a hash, and none of them is in an export, an API response or the audit trail.

### 11.6 Verification

After the five steps were finished, four independent code reviews read them, one each for group B, for fact editing with group C, for group D and for group E. Together they reported 25 findings: one of high severity, five of medium and nineteen of low. All are dealt with; the one part that was recorded instead of changed is named in its row. The reviews read the code and ran nothing, so each finding was confirmed before it was fixed.

| # | Finding | Fix | Tests |
|---|---|---|---|
| E1, high | A wording change left an unescaped apostrophe in `help-content.ts`, so the web app did not build. No spec imported the file, so the unit tests still passed. | Reworded. | `help-content.spec.ts` imports the Help content; the production build is part of every verification run. |
| B1, medium | Evidence was checked only when a change was proposed. After the fact was withdrawn, reworded or replaced, the change could still be approved and applied. | `ResumeEvidenceCheck`, applied when approval is requested, when the user approves and when the change is applied (11.1). The job page marks evidence that is not verified now. | `Application.Tests · ResumeEvidenceCheckTests`, `ExecuteApprovedActionCommandTests.ApprovedResumeChanges_AreNotApplied_OnceTheFactTheyNameAsEvidenceIsNoLongerVerified`, `ResumeChanges_CannotBeApproved_OnceTheirEvidenceIsNoLongerVerified_ButCanStillBeRejected`; `Api.Tests · GeneratedContentEvidenceApiTests.AChangeWhoseEvidenceWasWithdrawn_CanNeitherBeApprovedNorApplied_UntilTheFactIsVerifiedAgain`; `job-detail.component.spec.ts` |
| B2, medium | A job analysed before a skill was verified kept its empty match. "Prepare application" told the user to verify facts and then produced nothing for them. | A match is renewed when a skill was verified after it was made. | `Api.Tests · GeneratedContentEvidenceApiTests.AJobMatchedBeforeASkillWasVerified_IsMatchedAgain_SoThatVerifyingAsAskedLeadsSomewhere` |
| C1, medium | The sample loader's check for an empty workspace ignored jobs, country resumes and preferences, so sample facts could land beside real postings. | The check covers everything a user can enter. | The live run below: a second run on the loaded workspace is refused and names what it found. |
| E2, medium | A provider address with a password was refused for the OpenAI provider but saved, audited and exported when Demo was chosen next, because the form keeps the hidden field. | An address that could not be used is not saved with Demo. The audit event writes the address without anything that can hold a secret. | `Api.Tests · DataHandlingApiTests.AProviderAddress_MustBeAWebAddressWithoutCredentials_AndARefusedOneIsNotSaved`, `AnAddressThatWasNeverChecked_IsWrittenToTheAuditTrailWithoutItsPassword`; `Agents.Tests · LlmEndpointTests.WhatIsWrittenToTheAuditTrail_IsTheAddressWithoutAnythingThatCanHoldASecret` |
| E3, medium | The notice and the Help entry said what a recruiter email sends and left out that a job not yet analysed is analysed first, which sends its description. | Both say so. | `llm-notice.component.spec.ts`, `help-content.spec.ts` |
| B3 | A preparation that proposed nothing moved an application from "resume prepared" back to "shortlisted". | It moves to "shortlisted" only from "matched", or when a resume was proposed. | `…GeneratedContentEvidenceApiTests.PreparingAgainWithNothingToPropose_LeavesAnApplicationThatHasAResumeWhereItIs` |
| B4 | A master resume that could not be opened was reported as "no master resume is set". | The note says that it could not be read, and no model is asked. | `…GeneratedContentEvidenceApiTests.AMasterResumeThatCannotBeRead_IsReportedAsThat_AndNotAsMissing` |
| B5 | Two changes that quote the same sentence both passed; the writer applies the first and skips the second. After a template switch, changes are not checked against the other file. | Each change is checked against the text the earlier ones leave. **The template switch is recorded as an open risk (11.7), not changed**: it predates this phase, and the receipt says how many changes were skipped. | `Agents.Tests · EvidenceGuardTests.ASecondChangeToTextAnEarlierOneReplaces_IsLeftOut_BecauseItWouldBeApprovedAndThenSkipped`, `TwoChangesToDifferentPartsOfOneParagraph_AreBothKept_AndOneThatQuotesAnEarlierChangeIsNot` |
| B6 | `DemoLlmProviderTests.WhatFollowsTheEndOfTheData_IsNotReadAsContent` passed without the code it names. | The test puts a section after the end marker. | The test itself; a deliberate defect now fails it. |
| A1 | The fact-editing test changed the fact's name, so its matching assertion held whether or not the verification was withdrawn. | It changes only the value. | `Api.Tests · CandidateFactEditApiTests.RewordingAVerifiedFact_MakesItUnverified_AndTakesItOutOfMatching` |
| C2 | In the sample loader a filter did nothing, the preview was not tied to the built-in rules, and a failure after the upload left a half-loaded workspace without saying so. | Fixed; the preview is read by the built-in rules. | The live run below. |
| C3 | The smoke test printed "FAIL" for three checks and still ended with success. | Every check stops the script. | The live run below. |
| C4 | One quotation of the author's first name was left in this document. | Reworded. | |
| D1 | A page on another site could not get past the endpoints, but each of its posts was counted by the rate limiter, so it could lock the owner out of signing in. | Such a request is refused before it is counted (11.4). | `Api.Tests · AccountAndHostHardeningApiTests.WhatAPageOnAnotherSiteSends_IsRefused_BeforeItCountsAgainstTheAccountLimit`, `WhatTheAppsOwnPagesSend_IsAnswered` |
| D2 | A login that was being checked against the old password while a reset ran kept its session. | A session is opened under the reset's lock, and only for the password that is still the account's. | `Application.Tests · LocalAccountRecoveryTests.ALoginCheckedAgainstTheOldPassword_WhileAResetIsBeingSaved_OpensNoSession`, `ALoginThatOverlapsANewRecoveryCode_StillOpensItsSession_BecauseThePasswordIsTheSame` |
| D3 | `AllowedHosts` set to `0.0.0.0`, `[::]` or `;`, or removed while the API ran, switched host filtering off without a warning. | The three names stand in whenever the setting names no host; all three wildcard values are warned about, in both hosts. | `Api.Tests · AccountAndHostHardeningApiTests.WithoutAnyAllowedHost_OnlyThisComputerIsAnswered`, `TurningTheHostCheckOff_IsPossible_AndIsWarnedAboutAtEveryStart`; `Worker.Tests · WorkerHostTests.WithoutAnyAllowedHost_OnlyThisComputerIsAnswered` |
| D4 | "Forgot password" said that a recovery code "was used up" when the account never had one. | The sentence follows the proof that was used. | `forgot-password.component.spec.ts` |
| D5 | No test covered the fallback of D3, and the tests that a code is never logged searched only its dashed spelling. | Tests for both. | The tests of D3; `Application.Tests · LocalAccountRecoveryTests.WhatIsTypedIntoAReset_IsNeverLogged` and three assertions in `AccountAndHostHardeningApiTests` |
| E4 | The import page read the settings once. With a provider saved in another window afterwards, it still said that nothing is sent, and the request sent the resume. | The page asks again before it reads, and it asks for the built-in rules whenever it says that nothing is sent (11.5). The notice no longer repeats what it knew when the settings cannot be read. | `resume-import.component.spec.ts`, `llm-notice.component.spec.ts` |
| E5 | When a provider failed after it was asked, the audit trail said "read by built-in rules", the same words as when nothing was sent. | The preview and the audit event say that the text was sent (11.5). | `Application.Tests · ResumeAnalysisServiceTests.Preview_WhenTheModelFails_UsesTheBuiltInRules_AndSaysSo`, `Preview_WhenTheModelCannotBeAsked_UsesTheBuiltInRules_AndSaysThatNothingWasSent`; `Api.Tests · DataHandlingApiTests.AResumeSentToAModelThatGaveNoUsableAnswer_IsNotRecordedAsReadOnThisComputerOnly`; `Agents.Tests · LlmEndpointTests.TheProvider_SendsNothing_WithoutAnApiKey` |
| E6 | A provider address could carry a query, which would be stored and audited but never sent. | A query or a fragment is refused. | `Agents.Tests · LlmEndpointTests.AnythingElse_IsRefused_WithTheReason`, `TheProvider_SendsNothing_ToAnAddressThatIsNotAllowed` |
| E7 | The description of LIVE in Settings did not say that application forms are submitted. | It does, and so does the question before LIVE is switched on. | |
| E8 | In the backup test, the assertion that the browser applications come back could not fail. | A second one is prepared before the restore and must be gone after it. | `Api.Tests · DataHandlingApiTests.ABackup_HoldsEveryDataFileAndNoSecret_AndBringsBackTheSearchPreferencesAndTheBrowserApplications` |
| E9 | Restoring an older backup reset each site's daily count, because the count is taken from `submissions.json`, which an import now replaces. | The applications submitted today are kept through an import (11.5). | `IntegrationTests · DataPortabilityServiceTests.Import_KeepsTheApplicationsSubmittedToday_SoRestoringABackupDoesNotGiveTheDaysSubmissionsBack`, `Import_OfABackupWithoutBrowserApplications_LeavesThoseOnThisComputerAsTheyAre` |

**Found by the last run in the browser.** Two more, which no review and no test had reported:

| # | Finding | Fix | Tests |
|---|---|---|---|
| F1 | A refused request showed only "One or more validation errors occurred." `describeError` in `Web/src/app/core/auth.interceptor.ts` took the general title of a validation answer before its reasons, so the reasons this phase wrote for a provider address or a reworded fact never reached the page. | The reasons are shown, and the title only when there are none. | `auth.interceptor.spec.ts`, two new cases |
| F2 | Three fixed sentences said more than the app does once an AI provider is configured: "Your data stays on this machine" on the sign-in page, "Nothing leaves this machine without your approval" in the side navigation, and the same claim on the Approvals page. An analysis sends a posting, and a preparation the resume text, without an approval. | The sign-in page says that the data is stored on this machine and that job and resume text goes to an AI provider only if one is set up. The other two name what an approval covers: emails, applications and documents. | None, they are fixed sentences; read in the browser. |

**Results.** Every command was run on the final working tree, after the last change.

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **741 passed**, 0 failed, 0 skipped (562 after PR 1, 312 at the baseline). Domain 104, Application 317, Agents 81, Integration 63, Logging 49, Api 95, Worker 32. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **741 passed.** |
| `npm test -- --watch=false` | **86 passed** in 17 spec files (48 in 11 after PR 1, 28 in 7 at the baseline). |
| `npm run build` | Passed. Initial bundle unchanged at 789 kB raw. |
| `scripts/smoke-test.ps1` against an empty data directory | Passed. It ends with "smoke test passed", which it prints only when every check held. |
| Deliberate defects | 75 more, 99 with the 24 of PR 1, were put into the production code one at a time and removed again: 21 in group B, 1 in fact editing, 17 in group D, 23 in group E and 13 in the web app. Examples: keeping a change without evidence; applying an approved change whose evidence was withdrawn; holding back a rejection as well; accepting a wrong recovery code, or the same code twice; letting sessions survive a reset; answering every host; counting a request from another site; leaving the secret store in a backup; following a redirect; recording a failed request as one that stayed on the computer; giving the day's submissions back after a restore; saying that nothing is sent with a cloud provider; showing withdrawn evidence as verified. The tests failed for every one. One of them, an API key left in a backup, is caught by `IntegrationTests · DataPortabilityServiceTests` and not by the API test, because a key saved in Settings is kept in `secrets.json`, which no export contains. |
| Requests against a running API and Worker | A request with `Host: evil.example` is answered 400 by both, by the Worker also when it carries the right secret. The Worker answers 401 without its secret and with a wrong one. A post to `login` with `Origin: https://evil.example` or `Origin: null` is answered 403 "Request from another site"; with the web app's origin, or without an `Origin` header, it reaches the endpoint, which answers 401 for a wrong password. A second run of `load-sample-workspace.ps1` on the loaded workspace is refused and names what it found. Sign-up with an account present is refused, and so is a recovery code that was used. |
| Run in a browser against a throw-away API | With the offline provider. Sign-up showed the recovery code once and went on only after the confirmation. Uploading a resume added nothing to the profile. The preview listed three profile fields and five facts with their places in the resume, nothing ticked and nothing saved, and the five facts were stored unverified. C# was verified. A second skill was verified and then reworded, and was back at "needs review". A job that names both skills matched on C# only and listed the other as missing. "Prepare application" proposed one change with the evidence `CandidateFact:C#`. After the verification of C# was withdrawn, the job page marked the evidence "not verified now", and "Approve" answered with the message of 11.1 and left the request pending. After signing out, "Forgot password" with the recovery code set a new password and showed the next code; the old password no longer signed in. |
| The same run, with an OpenAI-compatible provider at an address where nothing listens | An address with a password in it was refused with its reason (after F1). The notice named the provider and what each action sends, and the import page said that the resume text is sent. The read fell back to the built-in rules and said that the text had been sent, or an attempt made. With "Read it on this computer instead" the request carried `builtInRulesOnly=true` and no warning appeared. Reading the same resume again listed nothing new, four facts as already on the profile and the reworded one as different. The audit trail held an entry for each step with the wording of 11.5, and neither the log nor a data file held a password, a recovery code or the API key in plain text. |

Not run in the browser: a provider that answers, executions in DRY_RUN and LIVE, the Worker's documents and browser, the download and restore of a backup, and the "Account recovery" card in Settings. These rest on the automated tests.

### 11.7 Compatibility, open risks and decisions

**What a client of the API notices.**

| Request | Before Phase 1 | Now |
|---|---|---|
| `POST /api/settings/master-resume` | Returned an analysis and changed the profile and the facts. | Stores the file only (PR 1). |
| `POST /api/candidate-profile/import/preview`, `…/confirm` | | New (PR 1). The preview takes `builtInRulesOnly` and reports `llmAskedWithoutResult`. |
| `PUT /api/candidate-profile/facts/{id}`, `POST /api/auth/recovery-code` | | New. |
| `POST /api/auth/setup`, `POST /api/auth/signup` | 204 | 200 with `{ recoveryCode }` |
| `POST /api/auth/reset-password` | 204; needs `currentPassword` | 200 with `{ recoveryCode }`, a code or null; takes `recoveryCode` in place of `currentPassword` |
| `GET /api/auth/status` | | Also `recoveryCodeSet`, for the signed-in owner. |
| `POST /api/jobs/{id}/prepare` | Always a resume version, an approval and a letter. | Also `notes`. `resume`, `resumeApproval` and `coverLetter` are null when nothing could be proposed. |
| `POST /api/jobs/{id}/recruiter-email` | | 409 "No verified facts" when nothing is verified. |
| `POST /api/approvals/{id}/approve`, `…/execute`, `POST /api/resumes/{id}/request-approval` | | 409 for resume changes whose evidence is not verified now. |
| `PUT /api/settings` | Any absolute URI as the provider's address. | 400 for an address that is not http or https, or that carries a user name, a password, a query or a fragment. `GET` and `PUT` also return `llmWarning`. |
| `POST /api/data/import` | Left `submissions.json` and `job-search-preferences.json` alone. | Restores both, and keeps the applications submitted today. |
| A request that is not a GET, HEAD or OPTIONS and names another site in `Origin` | Handled. | 403. |
| A request whose `Host` is not `localhost`, `127.0.0.1` or `[::1]` | Handled. | 400. |

The web app follows all of these. A script or another client that called `setup`, `signup` or `reset-password` and expected 204 has to accept 200.

**Stored data.** No data file is new and none changed its shape. `candidate-facts.json` gained the optional provenance and verifier (PR 1), and `account.json` three optional properties for the recovery code. Files written by earlier versions load unchanged. Two effects on earlier data are intended. Facts that an earlier version verified by itself are unverified until they are reviewed (section 10.4). And resume changes that an earlier version stored without evidence, or whose evidence is not a verified fact now, cannot be approved or applied until the application is prepared again (11.1); an approval that was open for them stays open and is refused with the reason.

**Existing tests that changed.** No test was removed in this part of the phase. The set-up or the assertions of these changed, each because the behaviour it relied on is the behaviour this phase removes:

| Test | Change | Reason |
|---|---|---|
| `Api.Tests · ApprovalFirstWorkflowTests.FullPipeline_RequiresApprovalBeforeExecution_AndIsIdempotent` | Uploads a master resume first. New assertions on the change, its evidence and the empty notes. | A change must quote a resume. |
| `Api.Tests · ApprovalFirstWorkflowTests.RecruiterEmail_RequiresARecordedContact_AndNeverGuessesOne` | Adds a verified fact. | An email is written only from verified facts. |
| `Api.Tests · ResumeImportApiTests.AJobMatchedOnAFactThatIsNoLongerVerified_IsMatchedAgain_BeforeItsSkillsAreUsed` | Two verified skills, one of them withdrawn. | With none left no letter is drafted, and the test inspects the letter. |
| `Agents.Tests · ToolRobustnessTests` | Passes a verified fact to the tool. | Without one the tool asks no model. |
| `Agents.Tests · DemoLlmProviderTests` | "Healthcare domain." became "Docker a plus." in a fixture. `WhatFollowsTheEndOfTheData_IsNotReadAsContent` has a section header after the end marker. | Neutral fixtures. The review found that the test passed without the code it names. |
| `Application.Tests · LocalAuthenticationServiceLoggingTests` | New method signatures; one assertion added. | A reset takes a recovery code. |
| `Application.Tests · ResumeAnalysisServiceTests.Preview_WithAModelThatAnswersNothing_SaysSo_AndFillsNothingIn`, `Preview_WhenTheModelFails_UsesTheBuiltInRules_AndSaysSo` | The first asserts the new advice; the second has two assertions more. | The switch to read on this computer; the record of whether the text was sent. |
| `Application.Tests · ExecuteApprovedActionCommandTests` (set-up shared by its resume tests) | The resume change names a verified fact as its evidence. It named none. | An approved change is applied only while its evidence is verified. |
| `auth.interceptor.spec.ts`, "prefers error, then detail, then title, then validation errors" | Renamed to "…then validation errors, then title". Its four assertions are unchanged; two cases were added beside it. | The reasons of a validation answer are shown before its general title (F1 in 11.6). |
| 19 test, spec, script and documentation files | A fictional "Jordan Avery" at "Contoso" in place of the author's data. | Neutral onboarding. |

**Open risks.**

| Risk | Detail |
|---|---|
| Evidence names a fact; it does not prove the text | A change that names "C#" can say more about C# than the fact does. The same holds for a letter and an email, whose text is not checked at all. Everything is shown in full before approval. Claim-by-claim checking is Phase 4. |
| Evidence is a name | A change is supported by any verified fact of that name, whatever its type, and by a fact that was reworded and verified again after the change was written. |
| The Demo provider | It writes the posting's title and company into a proposed sentence, finds skills by looking for their names in the text, and scores a job without required skills at 50 when anything is verified (R8). Its output passes the same checks as a model's. |
| A match is renewed more often | After any skill is verified, each job is analysed and matched again the next time an application is prepared or an email drafted for it. With a paid provider that is two more requests per job, once. |
| Contact details in the resume text | They are sent to a configured provider as written (R14). The notice says so; nothing masks them. |
| A restore trusts its archive (R27) | Unchanged. In addition, an application submitted today that the archive does not know is kept although its job may not be in the archive; it then counts against the cap and is shown nowhere. |
| A resume change after a template switch | A change is checked against the resume it was proposed for. When the user switches the template afterwards, a change whose text the other file does not contain is skipped at execution, and the receipt says how many were. This was so before Phase 1. |
| Response time and the user name (R28) | Unchanged. |
| `account.json.bak` | The store's one backup copy holds the account as it was before the last change, the previous password hash and recovery-code hash included. It is in the data directory, with the same protection as `account.json`, and never in an export. |
| Two facts of one type and name | Rewording a fact to the name of another creates a second one, as adding by hand does. Both are shown; evidence and matching use the name. |
| A verification and an edit at the same moment | Each request reads the fact and writes it back. Two that overlap in two windows can lose one of the changes; no interleaving leaves a reworded fact verified. |
| One web address | The API accepts posts from one web origin (`Web:BaseUrl`), as CORS already did. A second front end, or a browser extension, would need its own entry, which does not exist. |
| The Worker log in the history (R20) | Removed from the tree; still in commit `279673a`. |
| Sample data is a script | It checks the workspace before it writes, but nothing stops a user from switching a sample workspace to LIVE afterwards. The sample jobs carry the source `SAMPLE` and addresses that do not exist. |
| The web templates branch (D2) | Phase 1 changed seven components that `Arvind/external-templates` also changes (dashboard, forgot-password, job-detail, jobs, profile, settings, signup) and added four with inline templates (resume-import, account-recovery, llm-notice, recovery-code). Each further change to the web app makes the merge larger. |

**Decisions for you.**

1. **Commit and push.** Decided on 26 November 2026: Phase 1 is one commit per step (PR 1, group B, fact editing, group C, group D, group E, the review fixes, the documentation) on the branch `arvind-tatpudi-global-career-agent`, which is to be pushed as it is. No pull request is opened yet.
2. **D1, D3 and D8** were built as recommended (reset and review; sample data as a script; a recovery code). Confirm them, or say what should change.
3. **D2**, the web templates branch: merge it before Phase 2, or go on with inline templates. Phase 2 changes the Jobs and Settings pages heavily.
4. **D4, D5 and D7** are untouched: Gmail read access, the LinkedIn and Indeed adapters, and `nuget.config`. D5 has to be decided before step 2.5 of Phase 2.
5. **Group F** (npm audit, `nuget.config`, bundled fonts): do it before Phase 2, with it, or later.
6. **R27**: should an import check the file paths in its archive and refuse those outside the data directory? That would also refuse a restore on a computer where the master resume lies elsewhere.
7. **R20**: should the Worker log be taken out of the history? That rewrites the history of a public repository.
8. **Phase 2**: the questions P1 to P7 in section 12.7.

## 12. Phase 2: file-level plan

**Built: section 13 says what was built and where it differs from this plan.** This section is the proposal as it was reviewed before any of it was written. Phase 2 is the plan's "global discovery and explainable fit" (plan sections 4.2, 4.3 and 6). It extends `IJobDiscoverySource` and `JobDiscoveryService`; it adds no second discovery path, no new job site, no background refresh and nothing that reads a site behind a login.

### 12.1 What the code does today, and what has to change

Checked against the source on 25 November 2026. Line numbers are in the working tree.

| Finding | Where | Consequence |
|---|---|---|
| Sponsorship is always required | `JobDiscoveryService.BuildRequest` passes `RequireVisaSponsorship: true` (L224) | A user who needs no sponsorship gets the same narrow search. |
| The sponsorship classifier matches fixed phrases and reads a refusal as an offer | `EvaluateSponsorship` (L358), 16 positive and 5 negative phrases (L83–L92) | R6. "We do not provide visa sponsorship" is `MENTIONED`; relocation counts as sponsorship. |
| Three statuses, and the evidence is one matched phrase | `Domain/Entities/JobEvidence.cs` | No snippet, no source URL, no way for the user to correct it. |
| The Jobs list hides jobs | `JobEndpoints.cs` L17–L23 uses `IsEligible` (L354) | R5. A job added by hand without a sponsorship phrase is not listed. |
| The skill threshold is a constant, and a posting that names fewer than three known skills scores 0% | `MinimumSkillMatchPercent = 60`, `MinimumRequiredSkillsDetected = 3` (L17–L18), `SkillCoveragePercent` (L391) | Postings are dropped without the user seeing them; one note gives the count only. |
| Discovery works out a score and reasons and then drops them | `Rank` (L228) returns `RankedDiscoveredJob`; only the posting is stored (L151) | The user cannot see why a job was imported. |
| The match score comes from the model | `Agents/Tools/Tools.cs` `MatchJobTool` clamps `parsed.Score` | R8. The same job can score differently on each run. The offline provider answers 50 when the analysis lists no required skill. |
| Countries are a name list and a keyword list in code | `DefaultCountries` (L20), `CountryKeywords` (L33), `IsInTargetCountries` (L294) | A second, separate detection exists for resume conventions (`Domain/Entities/CountryProfile.cs`, `CountryProfiles.Detect`). "Remote" without a place falls back to the description. |
| Roles are matched by shared words; there are no aliases | `RoleScore` (L246), `LooksRelevant` in each adapter (substring) | ".NET Developer" does not find "C# Engineer". |
| Saving preferences twice merges the roles | `settings.component.ts` L448 shows them joined by commas; L477 splits on new lines when saving | R11. |
| A failing board is logged inside the adapter and skipped | `GreenhouseJobDiscoverySource.cs` L40, `LeverJobDiscoverySource.cs` L40, `ArbeitnowJobDiscoverySource.cs` L36 | R13. `DiscoverAsync` never learns of it, so the result looks complete. |
| Responses are read whole; boards are queried one after another; the board lists are in code | The three adapters, `SupportedCareerBoards.cs` (26 Greenhouse boards, 6 Lever accounts) | No size limit, no per-source switch, no test for any adapter. |
| External id and posted date are parsed and then dropped | `DiscoveredJobPosting.ExternalId`, `PostedAt`; `Job` has neither | De-duplication compares the raw URL, or title, company and location (`SamePosting`, L368). Nothing marks a posting that has gone. |
| A job's URL is stored as given | `JobService.CreateAsync`, `Job.Create` | Found in the Phase 1 review of outbound requests (section 11.5). No request is made with it unchecked, but the stored value is not canonical and need not be a web address. |
| Texts on the Jobs page state the fixed rules as facts | `jobs.component.ts` L32, L282 ("UK, Europe, Singapore and the UAE", "at least 60% skill match") | They become wrong as soon as the rules are editable. |

### 12.2 Design

**Sponsorship is evidence, not a yes or no.** The five statuses of the plan: `EXPLICITLY_AVAILABLE`, `POSSIBLE_OR_CONSIDERED`, `EXPLICITLY_NOT_AVAILABLE`, `NOT_MENTIONED`, `UNKNOWN`. A deterministic classifier reads the posting sentence by sentence; a sentence that negates wins over one that offers; relocation help alone is recorded as relocation, not as sponsorship. The evidence keeps the sentence (at most 300 characters), the posting's URL, the time it was read and the classifier's version. The user can correct the status; a correction is audited and is never overwritten by a later read. No status says anything about the user's eligibility, and the page says so.

Stored data: `jobs.json` holds the three old status names as text, so they must stay readable. A job whose evidence has no classifier version, or an older one, is classified again from its stored text when it is next read, unless the user corrected it. No file is rewritten at start-up.

**Three filter modes, chosen by the user:** `STRICT` (only explicit availability), `RELAXED` (everything except an explicit refusal; the status is shown), `OFF` (sponsorship is not considered). The mode filters discovery and the default view of the Jobs list; it never hides a job from the list for good.

**The Jobs list shows every job** that is not dismissed, each with a sponsorship badge, and offers filters for status, country, source and fit. `?all=true` stays accepted and changes nothing.

**Preferences replace the constants.** `JobSearchPreferences` gains role families with aliases, countries that can each be switched on or off and marked as a priority, city or region keywords, whether remote roles count, work modes (a set), the sponsorship mode, the minimum fit to mark a job qualified, the minimum skill coverage for discovery, a freshness window, and which sources are on. Every new property is optional with a default, so an existing `job-search-preferences.json` loads unchanged. The starting values the plan names (the role families and the five priority markets) ship as configuration (`Discovery:Defaults` in `appsettings.json`), are shown in Settings as defaults, and apply only until the user saves their own. The rules of the application contain none of them.

**One place decides where a job is.** A location normaliser returns the country, the city when one is named, and whether the role is remote and for which area ("Remote", "Remote - Europe", "Remote (UK)"), together with the words it decided on. It replaces both `CountryKeywords` and `CountryProfiles.Detect`. A remote role with no area stated is "remote, area not stated", not a match for every country.

**The fit score is worked out, not asked for.** A new `JobFitScoringService` computes it from the stored analysis, the verified facts and the preferences. The model still reads the posting (required and preferred skills, seniority); it no longer returns a score. Proposed components and weights, version 1:

| Component | Weight | Not evaluated when |
|---|---|---|
| Required skills covered by verified skills | 45 | The analysis lists no required skill |
| Preferred skills covered | 10 | The analysis lists none |
| Title against the role families and their aliases | 15 | No role family is set |
| Location and work mode against the preferences | 15 | The posting names no place and no mode |
| Sponsorship status against the chosen mode | 10 | The mode is `OFF` |
| Freshness of the posting | 5 | No posted date is known |

A component that cannot be evaluated is listed as such and left out of the total, so missing information neither raises nor lowers a score. The result stores each component's points, the matched and missing requirements, warnings, and the version of the rules. Two analyses of the same posting with the same facts give the same score. A match stored by an earlier version has no breakdown and says so until the job is analysed again.

**Sources report what happened.** `IJobDiscoverySource.SearchAsync` returns the postings together with a status (`OK`, `PARTIAL`, `FAILED`, `DISABLED`), the errors by board, counts and the time taken. Adapters run with bounded concurrency, read at most a fixed number of bytes per response, do not follow redirects away from the provider's host, and honour cancellation. A repeat within a few minutes answers from memory and says so. Discovery still runs only when the user asks.

**A job has an identity.** `Job` gains optional `SourceKey`, `ExternalId`, `CanonicalUrl`, `PostedAt`, `FirstSeenAt`, `LastSeenAt` and `LastCheckedAt`. A URL is accepted only as an absolute http or https address and is canonicalised (lower-case scheme and host, no fragment, no tracking parameters). Duplicates are found by source and external id, then canonical URL, then company, title and location compared conservatively. A posting that a source no longer lists after a successful run is marked stale and shown as such; it is not deleted, and a job with an application is never archived automatically.

### 12.3 Pull requests and files

Six pull-request-sized steps, in this order. Each one carries its tests and its documentation.

**2.1 Sponsorship evidence and the Jobs list** (R5, R6, decision D6)

| Layer | Files |
|---|---|
| Domain | `Entities/JobEvidence.cs`: the five statuses beside the three old names, the snippet, source URL, classifier version, and who corrected it. |
| Application | New `Features/SponsorshipClassifier.cs`. `Features/JobDiscoveryService.cs`: the phrase lists, `EvaluateSponsorship`, `HasVisaSponsorship` and `IsEligible` go; the classifier and the filter mode take their place. `Features/ApplicationPackageService.cs` L37–L41 and L110. `Features/JobService.cs`: `SetSponsorshipAsync` with the audit event `SPONSORSHIP_CORRECTED`. |
| Contracts, API | `Contracts/Api/Requests.cs`: `SetSponsorshipRequest`. `Api/Endpoints/JobEndpoints.cs`: `GET /api/jobs` returns every job; new `PUT /api/jobs/{id}/sponsorship`. |
| Web | `core/models.ts`, `core/api.service.ts`, `features/jobs/jobs.component.ts` (badge, filters, texts), `features/jobs/job-detail.component.ts` (the sentence, its source, the correction). |
| Tests | New `Application.Tests · SponsorshipClassifierTests` (offers, refusals, negations, relocation only, nothing said, both in one posting). `JobDiscoveryServiceTests`, `ApplicationPackageServiceTests`. `Domain.Tests`: an old `jobs.json` entry loads. `Api.Tests`: a job added by hand is listed; a correction is kept and audited. Vitest: the Jobs page. |

**2.2 Editable preferences** (R11)

| Layer | Files |
|---|---|
| Application | `Abstractions/IJobSearchPreferencesProvider.cs` (the model). New `Features/JobSearchPreferencesService.cs` for validation, defaults and the audit event, so that the endpoint only transports. `JobDiscoveryService.BuildRequest`. |
| Infrastructure | `Persistence/JsonJobSearchPreferencesProvider.cs`. `Api/appsettings.json`: `Discovery:Defaults`. |
| Contracts, API | `UpdateJobSearchPreferencesRequest` and its response gain the new optional fields. `Api/Endpoints/ReadModelEndpoints.cs`: the two preference endpoints call the service. |
| Web | The preferences form moves out of `features/settings/settings.component.ts` into its own component with a list editor for roles and aliases. `core/models.ts`, `core/api.service.ts`. |
| Tests | `IntegrationTests · JsonJobSearchPreferencesProviderTests`: a file from this version loads; a round trip. `Application.Tests`: validation and defaults. `Api.Tests`: the two endpoints. Vitest: saving twice keeps two roles as two roles. |

**2.3 Locations and role aliases**

| Layer | Files |
|---|---|
| Domain | New `Entities/LocationNormalizer.cs` with the country catalogue. `Entities/CountryProfile.cs`: `Detect` delegates to it. |
| Application | `JobDiscoveryService.cs`: `IsInTargetCountries` and the role scoring use the normaliser and the aliases. The three adapters' `LooksRelevant` use the same alias matcher. |
| Tests | `Domain.Tests`: cities, remote forms, a head office named in the description, names that are also words. `Application.Tests`: aliases (".NET" and "C#", "Full-Stack" and "Fullstack"), target countries, remote roles. |

**2.4 Fit score with its breakdown** (R8)

| Layer | Files |
|---|---|
| Domain | `Entities/Job.cs`: `JobMatch` gains an optional breakdown and the rules version. |
| Application | New `Features/JobFitScoringService.cs`. |
| Agents | `Tools/Tools.cs`: `MatchJobTool` no longer asks for a score. `AgentOrchestrator.cs`: the threshold comes from the preferences. `Llm/DemoLlmProvider.cs`: `MatchJob` goes. |
| Contracts, API, Web | The job response carries the breakdown. `job-detail.component.ts`: a "Why this score?" panel. `jobs.component.ts`: the main reasons in the list. |
| Tests | `Application.Tests · JobFitScoringServiceTests`: each component, a component that cannot be evaluated, the same input twice, the version. `Api.Tests`: a stand-in model that answers a different score each time does not change the stored score. Vitest: the panel. `Agents.Tests · ToolRobustnessTests.MatchJobTool_AcceptsDecimalAndStringScores` tests the behaviour that is removed; it is replaced, and the report will say so. |

**2.5 Source status, limits and adapter tests** (R13)

| Layer | Files |
|---|---|
| Application | `Abstractions/IJobDiscoverySource.cs`: the result type. `JobDiscoveryService.DiscoverAsync`: bounded concurrency, a status for each source, partial failure. |
| Infrastructure | The three adapters; `Jobs/SupportedCareerBoards.cs` becomes options read from `Discovery:Greenhouse:Boards` and `Discovery:Lever:Accounts`, with today's lists as the shipped values; a shared helper for the size limit and the redirect rule; `DependencyInjection.cs`. |
| Contracts, API, Web | `JobDiscoveryResult` becomes a contract with `sourceStatuses`; `sources` and `notes` stay. The Jobs page shows each source's status; Settings switches a source on or off. |
| Tests | New `IntegrationTests` for each adapter with a stub handler and fixtures built in the test: a good answer, a board that is gone, malformed JSON, an answer over the limit, a timeout. `Application.Tests` and `Api.Tests`: one source fails, the others' jobs arrive, and the failure is reported. Every stub of `IJobDiscoverySource` in the tests follows the new signature. |

**2.6 Job identity, duplicates and stale postings**

| Layer | Files |
|---|---|
| Domain | `Entities/Job.cs`: the optional identity fields. New `Entities/JobUrl.cs`: the canonical form. |
| Application | `JobDiscoveryService.cs`: `SamePosting` and `NeedsRefresh` use the identity; first and last seen; the stale mark, with `TimeProvider`. `JobService.CreateAsync`. |
| API, Web | `JobEndpoints.cs`: a URL that is not a web address is refused with 400. The Jobs page marks duplicates and stale postings. |
| Tests | `Domain.Tests`: the canonical form. `Application.Tests`: the same posting from two sources, a posting that disappears, a job with an application. `Api.Tests`: the URL rule. |

### 12.4 The plan's acceptance tests

| The plan asks for | Covered in |
|---|---|
| Postings with positive, negative and absent sponsorship statements | 2.1: `SponsorshipClassifierTests`, and through the API |
| Target countries and remote jobs | 2.3: the normaliser's tests and the discovery tests |
| Aliases | 2.3 |
| Duplicate providers | 2.6 |
| Partial source failure | 2.5 |
| Ranking reasons visible in the UI | 2.4: the Vitest spec, and a run in the browser |

### 12.5 Compatibility, and what Phase 2 leaves out

- Every new stored property is optional. `jobs.json`, `job-search-preferences.json` and `settings.json` from this version load unchanged, and no data file is added or renamed. `Api.Tests · DataHandlingApiTests.ABackup_HoldsEveryDataFileAndNoSecret…` fails if a new data file appears without being exported.
- `/api/jobs/discover` keeps its request and adds to its response. `GET /api/jobs` returns more jobs than before; that is the point of D6.
- Scores change: a job scored by the model keeps that score until it is analysed again, and says that it was scored by an earlier version.
- Left out: new job sites (candidates such as Ashby, Workable, SmartRecruiters, Recruitee and Personio would each need their public API and terms checked first), salary read from postings, the language of a role (plan 4.2 lists it; it can be a seventh step or wait for Phase 3), the ATS score (Phase 4), and any change to the LinkedIn and Indeed form adapters (decision D5).

### 12.6 Risks

| Risk | Detail |
|---|---|
| The Angular templates | Steps 2.1, 2.2 and 2.4 change the Jobs, job detail and Settings components heavily. Every one of those changes adds to the conflict with `Arvind/external-templates` (R25). Decide D2 before Phase 2 starts. |
| The source interface changes | `IJobDiscoverySource` is implemented by three adapters and stubbed in three test files. Step 2.5 changes all of them at once. |
| A classifier is still a reading of text | It will be wrong for some sentences. That is why the sentence is shown, the status can be corrected, and no status is called eligibility. |
| More jobs are listed | With `RELAXED` as the default, the list grows. The filters and the fit score order it; nothing is hidden for good. |
| Fixtures | Adapter fixtures are built in the tests from invented companies and texts. No real posting is copied into the repository. |

### 12.7 Decisions needed before Phase 2

| # | Question | Recommendation |
|---|---|---|
| P1 | The default sponsorship mode for a new install | `RELAXED`: nothing is hidden, a refusal is filtered out, the status is shown. |
| P2 | The plan's role families and markets: shipped as editable defaults in configuration, or an empty start? | Configuration defaults, labelled as defaults in Settings. |
| P3 | The weights in 12.2 | Start with them; they are constants in one file and versioned. |
| P4 | The language of a role: in Phase 2 or later? | Later, unless you want it as a seventh step. |
| P5 | D2, the branch order | Before Phase 2. |
| P6 | D5, the LinkedIn and Indeed adapters | Before step 2.5, which adds the per-source switches. |
| P7 | A stale posting: after how many days without being seen, and hidden by default or marked? | 14 days, marked and kept in the list. |

## 13. Phase 2: as built

Built as the six steps of section 12.3, each tested before the next began. Four independent reviews read the phase as it grew, and one more reviewer read the sponsorship classifier adversarially. Verified on 29 November 2026 (section 13.6). **Committed** on 29 November 2026 on the branch `arvind-tatpudi-global-career-agent`, on top of the Phase 1 commits, one commit per step. Each commit holds the working tree as it was tested when the step was finished; the last one is the tree verified in section 13.6. Not pushed: the computer's credential helper gives no GitHub login.

| Commit | Content |
|---|---|
| `7729c46` | Step 2.1, sponsorship evidence and every job in the list |
| `63eaac2` | Step 2.2, editable job search preferences |
| `7ff3b67` | The fixes of review 1 |
| `5ab98c8` | Step 2.3, locations and role aliases |
| `74f5630` | The fixes of review 2, with classifier version 3 |
| `8d7338e` | The false offers found by the first mutation run of the classifier |
| `8b255d2` | Step 2.4, the fit score and its breakdown |
| `b5d5de8` | Steps 2.5 and 2.6, with the fixes of review 3 |
| `6f0a8e3` | The fixes of review 4 |
| `0e4ef79` | The findings of the verification, and its record |

Each commit was then checked out on its own into an empty folder, restored, built and tested there (29 November 2026). Every one builds, and on every one all .NET tests, all Vitest tests and the Angular build pass: from 919 .NET and 115 Vitest tests at `7729c46` to 2,667 and 217 at the end. `0e4ef79` was checked as `f516467`, the commit after it, which changes only this document.

### 13.1 What each step does

| Step | What it does | Main files |
|---|---|---|
| 2.1 Sponsorship evidence and the Jobs list (R5, R6, D6) | Every job is listed. A classifier reads what a posting says about visa sponsorship as one of five statuses and keeps the sentence the status rests on, the address of the posting, when it was read and the version of the rules. The user can set a status of their own with a note; a later reading never replaces it, and both changes are audited (`SPONSORSHIP_CORRECTED`, `SPONSORSHIP_CORRECTION_REMOVED`). Three settings decide what discovery imports and what the list shows first: Relaxed (the default), Strict and Off; none hides a job for good. A job read by earlier rules is read again when it is listed; its file entry changes only when the job is next saved. | `Domain/Entities/JobEvidence.cs`, `Application/Features/SponsorshipClassifier*.cs` (six files), `JobService.SetSponsorshipAsync`, `ApplicationPackageService.cs`, `Api/Endpoints/JobEndpoints.cs`, `Infrastructure/Persistence/JsonStorage.cs`, `Web/src/app/features/jobs/sponsorship.ts`, `jobs.component.ts`, `job-detail.component.ts` |
| 2.2 Editable preferences (R11) | Roles with aliases, target and priority countries, other places to count, whether remote roles that name no place count, work modes, the minimum skill match, the minimum fit score, the sponsorship setting and the job sources to ask. Starting values come from configuration (`Discovery:Defaults`) and apply only while the user has saved nothing for a setting; nothing writes them into the user's data, and the pages say when they apply. Validation and the audit event `JOB_SEARCH_PREFERENCES_UPDATED` are in a service; a field that a request leaves out stays as saved. The form is a component of its own with one row per role, so saving twice keeps two roles as two. | `Application/Abstractions/IJobSearchPreferencesProvider.cs`, `Features/JobSearchPreferencesService.cs`, `Api/DiscoveryConfiguration.cs`, `Api/appsettings.json`, `Web/src/app/features/settings/job-search-preferences.component.ts` |
| 2.3 Locations and role aliases | One normaliser says where a job is: the country, the city, and whether it is remote and for which area, read from the location, or from a sentence of the description that says where the role is. A head office named elsewhere is not taken. Names are compared without their accents, by a fixed table that reads them the same on every computer. "Remote" without a place is "remote, area not stated", counted or left out as the user chose, and never taken for every country. A title matches a role by the words that tell roles apart, in their usual spellings; engineer, developer and programmer are one word, and nothing else is derived. | `Domain/Entities/LocationNormalizer.cs`, `CountryProfile.cs`, `Application/Features/RoleMatcher.cs` |
| 2.4 Fit score with its breakdown (R8) | The score is worked out by fixed rules (`JobFitScoring`, rules version 1) from the stored analysis, the verified skills and the preferences: required skills 45, preferred skills 10, role 15, location 10, work mode 5, visa sponsorship 10, freshness 5. A part that cannot be evaluated is left out of the total. The breakdown is stored with the match and shown on the job page, and the list shows the main reasons. No model gives a score. **Update score** (`POST /api/jobs/{id}/score`) works the score out again from the stored analysis without a model; a match that is out of date because a skill was verified or withdrawn is renewed the same way. A job is marked as qualified only when the score reaches the user's minimum and rests on required skills. The analysis no longer sends the names of the verified skills to the AI provider. | `Application/Features/JobFitScoring.cs`, `Agents/Tools/Tools.cs` (`MatchJobTool`), `Agents/AgentOrchestrator.cs`, `Agents/Llm/DemoLlmProvider.cs`, `Domain/Entities/Job.cs` |
| 2.5 Source status, limits and adapter tests (R13) | Each source says how it answered (`OK`, `PARTIAL`, `FAILED`, `DISABLED`), what went wrong where, and how many postings it listed and kept; the result says what is missing and why, and a run that could read no source says that, not that there are no jobs. A run that read a source in part says that none of what it read matched, not that there are no such jobs. Arbeitnow is read page by page, five pages unless configured otherwise, and counts as read in full only when a page without postings ends its board. Three sources are asked at a time and four boards of a source; an answer is read up to 32 MB and 30 seconds, and a redirect is followed only to the same host over https. The boards are configuration (`Discovery:Greenhouse:Boards`, `Discovery:Lever:Accounts`, shipped with the lists earlier versions had compiled in, without five boards that no longer exist), and a source can be switched off in Settings. The answer of a source is used again for the same search for 10 minutes; **Ask the sources again** asks anew. A posting keeps its lines (headings and lists), including one read from its address, and Lever's closing text is read. | `Application/Abstractions/IJobDiscoverySource.cs`, `Features/JobDiscoveryService.cs`, `JobSourceMemory.cs`, `PostingText.cs`, `Infrastructure/Jobs/*` (`SupportedCareerBoards.cs` removed), `Web/src/app/features/jobs/jobs.component.ts` |
| 2.6 Job identity, duplicates, postings no longer listed | A job that a search found keeps the name its posting has at its source, the date the source gives for it, when a search last found it listed and when a search last read its whole board. One posting is one job: it is found by that name, by its address in a canonical form (scheme, case of the host, default port, a slash at the end, the fragment and tracking parameters do not count), or, across sources, by the same title, employer and place. A job whose board was read in full and no longer lists its posting is marked **No longer listed**, not hidden or changed otherwise. An address that is not an http or https address is refused (400), and a posting that is a job already is refused (409) with the id of that job. The freshness part of the score uses the posting's date. | `Domain/Entities/JobUrl.cs`, `Job.cs`, `Application/Features/JobDiscoveryService.cs`, `JobService.cs`, `Infrastructure/Persistence/JsonListRepository.cs` (`UpdateAllAsync`), the three adapters, `Api/Endpoints/JobEndpoints.cs` |

### 13.2 The sponsorship classifier

It reads English text by fixed rules (`SponsorshipClassifier.Version` is 3). An offer is the hardest status to reach: it is read only from wordings on a list (a statement with its own subject and verb, a label with a value that says yes, an item under a heading that says what is offered, the words set apart in a title), and only where what stands around the statement is known to leave it as it is. A question, a condition, a restriction or words on no list make it possible or unclear. A refusal outweighs an offer elsewhere in the posting, and a refusal said of others (interns, contractors, "some roles") is unclear unless the title names that group. Help with relocation is recorded separately. A picture is read by its alternative text, and struck-out text counts as a mark that says neither yes nor no.

What is read has bounds: 200,000 characters of a description, and of those at most 300 sentences and 30,000 characters that speak of the matter. A run of words longer than 1,000 characters is read around each mention, and a statement in it is possible at most. Each rule has a time limit of two seconds; a rule that runs out keeps what was read before it, so a refusal stays a refusal and anything else becomes unclear. What was not read is never taken for silence.

How it was tested: ten corpora of invented sentences with the status each must get (1,087 lines) and fact tests, 1,155 tests in all (`Application.Tests · SponsorshipClassifierTests`, generated from the corpora). Mutation runs changed one rule at a time on a copy of the classifier and ran the tests: the first run (400 changes) found 99 that no test noticed, among them ten false offers, which were fixed; the second (395) found 6, closed with 27 corpus lines; the third (517, after the adversarial review) found 11, and one change did not build. Nine of the 11 were closed with 64 corpus lines. For one, a doubt after a label's yes ("Yes, if eligible"), the rule was changed: such a value is now read as possible, like other words after a yes, instead of unclear. One, "elsewhere" as a restriction, was a condition on which no reading rested, and was removed. The 22 changed or added entries, seven of them for the bound of 30,000 characters (added because a text that names the matter hundreds of times took seconds), were run again, and all were noticed.

Known limits, each shown with the sentence it rests on so that the user can set the status: there is no sentence end after "U.S."; about eighteen common wordings are read as unclear or not mentioned, among them "We are a visa sponsor.", "Sponsorship (H1B/TN/E3) is available." and "Please do not apply if you need a visa to work in the UK."; "…but we do for permanent roles like this one" is unclear; "Visa sponsorship is not a problem" is unclear. The slowest text found, a run of the words "visa sponsorship" 4,000 times, takes 0.1 to 0.2 seconds in a Release build.

### 13.3 API

| Endpoint | Change |
|---|---|
| `GET /api/jobs` | Returns every job (R5); `?all=true` is still accepted and changes nothing. A job carries `sponsorship` (`status`, `snippet`, `sourceUrl`, `checkedAt`, `classifierVersion`, `relocationSnippet`, `conflictingSnippet`, `correction`), `match.fit` (the breakdown), and `externalId`, `postedAt`, `lastSeenAt` and `lastCheckedAt`. |
| `POST /api/jobs` | 400 with the reason under `url` when the address is not an http or https address; 409 when a job has that posting's address already, with `existingJobId`. |
| `PUT /api/jobs/{id}/sponsorship` | New. The user's status and note; a `status` of null goes back to what the posting says. |
| `POST /api/jobs/{id}/score` | New. Works the score out again without a model: 200 with the job and the agent run, 404, or 409 when the job was never analysed. |
| `POST /api/jobs/discover` | The request takes `askAgain`. The response adds `sourceStatuses`, `sponsorshipMode`, `minimumSkillCoveragePercent`, `belowSkillThreshold` and `borderline`; `sources` names the sources that gave postings, and `notes` say what is missing and why. |
| `GET` and `PUT /api/settings/job-search-preferences` | The new settings, the starting values (`defaults`), what a search uses (`effective`), `knownCountries` and `knownSources`. A setting that a `PUT` leaves out stays as saved; errors come back as a validation problem by field. |
| `GET /api/jobs/skill-demand` | Counts the postings the sponsorship setting lets through, by the user's minimum skill match. |

### 13.4 Stored data and compatibility

No data file is added or renamed, and an export holds the same files as before.

| File | This version reading an earlier file | An earlier build reading this version's file |
|---|---|---|
| `jobs.json` | Loads unchanged. The three old status names are read; a job is read again by the current rules when it is listed. The breakdown and the identity fields are absent, which means: no breakdown (the score says it is from an earlier version) and nothing known of the source. | The status is still written under one of the three old names, with the new reading beside it, so an earlier build reads it; it passes over the breakdown and the identity fields. An earlier build that saves the file drops what it does not know: this version then reads the status again from the posting's text, a job has no breakdown until its score is updated, and a user's own status is lost. `Infrastructure/Persistence/JsonStorage.cs` writes the old name; without it, an earlier build would set the whole file aside. `IntegrationTests · JobStoreCompatibilityTests` reads the files with the record types of an earlier build. |
| `job-search-preferences.json` | Loads unchanged. Roles become role families without aliases and the one work mode a set of one; nothing is decided for the user (no minimum, no decision about remote roles, no source switched off). | Reads what it knows: `preferredRoles` is still written with the role names, and `workMode` while exactly one mode is chosen. |

### 13.5 Behaviour a user will notice

- Every job is listed with a sponsorship badge. The sponsorship setting decides what discovery imports and what the list shows first, a line counts what it keeps out of view, and **Show all** shows it.
- Discovery imports by the user's countries, sponsorship setting and minimum skill match (60% until changed). The closest postings below the minimum are listed with the result and not stored. Starting roles and countries come from configuration and are named as such.
- The description of a posting is no longer searched for any country name: only a sentence that says where the role is counts. "Other European Countries" means any European country the app knows, and postings that name Europe, the EU, the EEA or EMEA.
- The fit score is worked out by rules and shown part by part. A score of an earlier version says so and can be replaced with **Update score**. The current role of the profile counts for the role part only while the user has saved no role.
- The classifier reads fewer offers than before and says when it cannot tell: a statement in a very long run is read as possible at most, and a refusal for another group of people is unclear.
- The Demo analysis reads skills as whole words and calls a skill nice to have only where the posting does.
- The two minimum fields are text fields with their own check, so a typing mistake no longer clears a saved minimum.
- Each discovery says how each source answered, and the summary says when postings may be missing; answers are reused for 10 minutes; sources can be switched off; postings keep their lines. Arbeitnow is usually shown as read in part: a search reads its first five pages, and the board has more.
- One posting is one job, and a job whose posting has gone from its board is marked **No longer listed**.

### 13.6 Verification

**Reviews.** Four independent code reviews read the phase as it grew. Each finding was fixed with a test, or is recorded in section 13.9.

| Review | What it read | Findings | What changed |
|---|---|---|---|
| 1 | Step 2.1 | 15: five high, two medium, eight low. | The first classifier read refusals and other uses of "sponsor" as offers; it was rewritten. Two requests could change one job at once and one change was lost: every change of a job now goes through one atomic update (`IRepository.UpdateAsync`, `JsonListRepository`). `PUT …/sponsorship` refuses a blank status and a note without a status. Icons are hidden from screen readers, and an offer no longer shows the "verified" icon. |
| 2 | Step 2.2 and the fixes of review 1. The reviewer built and ran the code. | 11. The second classifier still read ordinary refusals as offers in five ways. Also: a gap between the parts of a long text that were read, the run limit counted postings already stored, the form wrote the starting minimum into the user's data, a job deleted during a preparation got records written after it, a file with a repeated key or a status number could not be read, and texts that said more than the code did. | Classifier version 3 (section 13.2). The run limit counts only new or changed postings. A setting stays unsaved until the user sets it. A run checks before each write that its job still exists. The storage converter takes the last of repeated keys and reads a number that is no status as unclear. README and user guide corrected; focus and row identity in the preferences form. |
| 3 | Steps 2.3 and 2.4 and the fixes of review 2; a second reviewer read the classifier adversarially, with 30 classes of wording and about 100 sentences. | Code: 11, three medium and eight low. Classifier: misreadings in most of the 30 classes, ten of them false offers. | The Demo analysis finds skills as whole words and calls a skill nice to have only where the posting does. **Update score** works the score out again without a model, and texts no longer promise the same score on every analysis. Skills of one or two letters match in their own case only. The current role of the profile counts only while the user has saved no role. The minimum fields became text fields with their own check, and a missing score shows as a dash. The classifier changes are in section 13.2. |
| 4 | Steps 2.5 and 2.6 | Three: two medium, one low. A run that could read no source, or read one only in part, still said that no jobs were found "with the current filters", and the page showed "Found 0 posting(s)" with a message of success. Arbeitnow was shown as read in full, although a search reads only its first five pages and the board has more. A page of Arbeitnow that was not found was taken for the end of the board, which could have marked every job of the later pages as no longer listed. The reviewer found no problem in the identity rules, the times of a sighting, the boards a listing covers, the batch update, the limits of the HTTP reads, the memory of answers or the compatibility of the data files. | Only a run that read in full every source it asked says that no job was found. A run that read a source in part says that none of the postings it read matched, and one that asked no source says that. The page shows no count when nothing was read, and says when postings may be missing. Arbeitnow is read in part when the pages a search may read end before its board does, and says why. A page that is not found is a problem; only a page without postings ends the board. |

**Found by the verification.** Four more, which no review had reported:

| # | Finding | Fix | Tests |
|---|---|---|---|
| V1 | Where .NET runs without the language support of the system (globalization-invariant mode, `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, common in containers), "Espana" was not Spain, and no place that the catalogue has with accents was found when a posting wrote it without them. `LocationText.Fold` took accents away with `string.Normalize`, which changes nothing in that mode. | A fixed table of the Latin letters with accents (U+00C0 to U+024F), made from the Unicode decompositions, takes the place of the call. Letters with a stroke or a bar (ø, ł, đ, ħ, ŧ, ð) and the dotless i are read as the plain letter, as before for some of them. | `Domain.Tests · LocationNormalizerTests.APlace_IsFoundWithOrWithoutItsAccents` (12 rows), `TheLettersReadWithoutTheirAccents_AreTheOnesUnicodeDecomposes_AndEachKeepsItsPlace`, in both modes |
| V2 | In the browser, a job marked "No longer listed" had its title cut to "B…" in the Jobs list: the third chip took the title's room. | The chips of a job wrap below its title. | The browser run below, at 1280 and 390 pixels |
| V3 | `jobs.json` held `saysNotAvailable` beside each sponsorship reading, a value that follows from the status. No released version wrote it. | It is a method and is not written. | `IntegrationTests · JobStoreCompatibilityTests.WhatThisVersionWrites_ItReadsBackAsItWas_WithTheStatusBesideTheNameEarlierBuildsKnow` |
| V4 | Five of the shipped boards no longer exist and answered 404 to every search: Greenhouse `mollie` and `doctolib`, Lever `wise`, `form3` and `remotecom`. Earlier versions had them compiled in, asked them too and wrote only a log warning. | Taken out of `appsettings.json`; a board that is not found is named in the result of each search (step 2.5). | `Api.Tests · JobSourceApiTests.TheBoardsThatShipWithTheApp_AreInItsConfiguration_AndEachIsABoardName` |

**Results.** The build, the tests and the design detector ran on the final working tree, after the last change. The smoke test, the discoveries against the real sources and the browser run ran on 27 November, before the fix of V1 and, for the smoke test, of V3 and V4; the tests cover those changes.

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **2,667 passed**, 0 failed, 0 skipped (741 after Phase 1). Domain 338, Application 1,839, Agents 98, Integration 159, Logging 49, Api 152, Worker 32. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **2,667 passed.** An earlier run in this mode found V1. In the same run one API test failed with 401 because the computer slept through it for a day, longer than a session lasts (8 hours); it passed when run again. |
| `npm test -- --watch=false` | **217 passed** in 20 spec files (86 in 17 after Phase 1). |
| `npm run build` | Passed. Initial bundle 789.64 kB, 182.22 kB transferred, as after Phase 1. |
| `scripts/smoke-test.ps1` against an empty data directory | Passed. It ends with "smoke test passed", which it prints only when every check held. |
| A discovery against the real sources, from a throw-away API | Two Greenhouse boards, one Lever account and one page of Arbeitnow, in about 2 seconds. Each source said how it answered: a board that no longer exists made Greenhouse "read in part" and Lever "not read" (V4), and Arbeitnow was "read in part" with "Pages after page 1 were not read". A job seeded as listed on a board that was then read in full without it was marked **No longer listed** and named in the note. Asking the sources again imported the postings the first run had left over its limit and stored none of the others a second time (imported 19, updated 0, skipped 32). |
| Deliberate defects | The Phase 2 list holds 529 changes to the production code, each put into a copy of the code on its own, with the tests run after it. Each of the 529 made a test fail at its last run, and entries whose code or tests changed after their run were run again. On their first run in this verification 42 entries had not made a test fail: 33 were closed with new or sharper tests, 6 entries were corrected (5 no longer compiled, 1 ran the wrong test project), 1 was overtaken by the change of review 4, and 2 were taken out with their reason: a cancelled run reported as a source that failed changes only a line of the log, because the run ends with the cancellation either way, and the number of answers the memory keeps is a bound, not a promise. The classifier has its own list (section 13.2). |
| Run in a browser against that API | The built-in browser of the app, at 1280 pixels and in a frame of 390 pixels: the source switches in Settings; the summary, the notes and **Sources of this search** after a discovery; the job marked **No longer listed** in the list (V2) and on its page, with the dates of its posting. Nothing ran over the width of the page. |
| Design detector (`impeccable`) | No findings in the five changed components. |

Not run against a live service: a configured AI provider, a Lever account that lists postings (the one that answered listed none), Arbeitnow read to its end, the Worker, and the LinkedIn and Indeed adapters (D5). These rest on the automated tests.

### 13.7 Tests changed or removed, with the reason

Every removed test has a replacement that tests what the new behaviour promises.

| Test | Change | Reason |
|---|---|---|
| `Web · settings.component.spec` "does not put the LinkedIn URL from a resume into the field…" | Moved to `job-search-preferences.component.spec.ts` | The form moved into a component of its own (2.2). |
| `Agents.Tests · DemoLlmProviderTests.JobMatch_ReturnsScoreBetween0And100` | Replaced by `AFitScore_IsNotGivenByTheOfflineProvider_BecauseNoneIsAskedOfAModel` | No model is asked for a score (2.4). |
| `Agents.Tests · ToolRobustnessTests.MatchJobTool_AcceptsDecimalAndStringScores` (3 rows) | Replaced by `MatchJobTool_AsksNoModel…` and two facts | The same three model answers are fed and none is read (2.4). |
| `Application.Tests · ApplicationPackageServiceTests.Sponsorship_IsUnknown_WhenPostingIsSilent…` | Renamed `…IsNotMentioned…` | Silence has a status of its own (2.1). |
| `Application.Tests · JobDiscoveryServiceTests.IsEligible_…` and `SkillDemand_CountsSkillsFromEligibleSponsoredPostings…` | Replaced by tests for the three settings | `IsEligible` is gone: every job is listed (D6). |
| `Domain.Tests · PreferredCountryBoostTests` (5 cases) | Deleted with `CountryProfiles.BoostForPreferredCountry`; covered by `JobFitScoringTests` | A model's score is no longer raised by 5 points; the place is a part of the score (2.4). |
| `Agents.Tests · EvidenceGuardTests.TheOfflineProvider_ReadsThePosting_NotThePromptAroundIt` | Both skills of "You will work with C# and Docker." are required | The old split came from the order of the Demo provider's own list (review 3). |
| `JobSearchPreferencesServiceTests` and `JobSearchPreferencesApiTests`, the audit text | Gained `MinimumFit=…` and `SourcesOff=…` | New settings are audited (2.4, 2.5). |
| `JobFitScoringTests` | Location rows check the exact sentence; the posting's date comes from the job | Review 3; 2.6 stores the date with the job. |
| `IntegrationTests · JobSourceTests` (Greenhouse, Lever) | A posting's name includes its board (`contoso/4001`) | 2.6: a job knows which board it stands on. |
| `IntegrationTests · JobSourceTests.Arbeitnow_ReadsNoMorePagesThanItIsToldTo` | Renamed `…_AndSaysThatThePagesAfterThemWereNotRead`; expects read in part, with the reason | Review 4: a board read up to the page limit was called complete. |
| `IntegrationTests · JobSourceTests.Arbeitnow_APageThatDoesNotExist_IsTheEndOfTheBoard_AndNotAProblem` | Replaced by `Arbeitnow_APageThatIsNotFound_IsAProblem_AndNotTheEndOfTheBoard` | Review 4: the board answers a page after its end with an empty list. A page that is not found is a fault, and taking it for the end would mark the jobs of the later pages as no longer listed. |
| `Web · jobs.component.spec` "are not shown before a discovery, and none is named in the summary when none gave postings" | Expects no count of postings and an error message | Review 4: a run that read no source said "Found 0 posting(s)" and "Discovery finished." |
| `Api.Tests · JobSourceApiTests.TheBoardsThatShipWithTheApp_AreInItsConfiguration_AndEachIsABoardName` | 24 boards at Greenhouse and 3 at Lever, not 26 and 6 | Five shipped boards no longer exist and were taken out of `appsettings.json` (section 13.6, V4). |
| `SponsorshipClassifierTests`, four corpus lines of earlier corpora | v2 "We hold a sponsor licence, although it does not cover this role." unclear → refusal; v2 "Sponsorship is available for nationals of countries that do not need an ATAS certificate." offer → possible; v3c "…we sponsor Skilled Worker visas for all engineering roles." offer → possible; v3d "Whether or not visa sponsorship is available depends on the role." unclear → possible | Review 3: the first says the licence does not cover this role; the second and third name some people or roles; "whether or not" is no negation. |
| `SponsorshipClassifierTests`, fact tests | A refusal "for interns" became "for this role" in two tests; long-run tests expect possible instead of offer (five tests); two fillers reshaped | A refusal for interns is no refusal for another job; a statement in a run longer than a sentence is possible at most. |

### 13.8 Decisions, and where the build differs from section 12

| Item | As built |
|---|---|
| P1 default sponsorship setting | Relaxed. |
| P2 starting roles and countries | Configuration (`Discovery:Defaults`), labelled as starting values. |
| P3 weights | As proposed, with location and work mode as two parts (10 and 5), so that each can be unknown without the other. |
| P4 language of a role | Not in Phase 2. |
| P5 / D2 branch order | Not decided. `Arvind/external-templates` is not merged, and Phase 2 changed the Jobs, job and Settings pages further (R25). |
| P6 / D5 LinkedIn and Indeed adapters | Unchanged and off by default. |
| P7 stale postings | Changed: no 14-day rule. A job is marked when a search reads its board in full and the posting is not listed; a time rule would mark jobs only because no search ran. Nothing is hidden. |
| Identity fields | `SourceKey` is the existing `Source`; the canonical address is worked out when addresses are compared, not stored, so a better rule applies to every job at once; first seen is `CreatedAt`. |
| Fit service | `JobFitScoring` is a static class, not a service: it has no state and no dependency. |
| The Jobs list | Filters by status and sponsorship, sorts by score; no filter by country or source yet. |
| New sources | None. Each candidate (Ashby, Workable, SmartRecruiters, Recruitee, Personio) needs its public API and terms checked first. |

### 13.9 Open risks

| Risk | Detail |
|---|---|
| The classifier reads text | Section 13.2 lists the known limits. The sentence is always shown and the status can be set by the user. |
| Time limits in tests | A few classifier tests allow two to five seconds for a reading. On a heavily loaded machine they can fail; alone they take about a second at most. |
| The same role at two sources | Two openings with the same title, employer and place at two different sources become one job. Within one source they stay two. |
| Postings no longer listed | Only a board that was read to its end can tell. Arbeitnow is read for five pages and seldom to its end, so its jobs are seldom marked. |
| The shipped boards | `appsettings.json` names 27 real employers' public boards (24 at Greenhouse, 3 at Lever): the lists earlier versions had in code, without five that answered 404 when they were checked on 27 November 2026 (Greenhouse `mollie` and `doctolib`, Lever `wise`, `form3` and `remotecom`). Earlier versions asked those five too, and said nothing. Boards move, so a list of real employers goes out of date; each search names a board that is not found. Whether to ship such a list or an empty one is a decision. |
| Language support of the computer | The tests pass with and without .NET's globalization-invariant mode (section 13.6), but CI runs them only in the normal mode. A change that depends on the language data of the system would be noticed only by a run like the one in section 13.6. |
| Small follow-ups | The score card of the job page uses a fixed 60 for its "low" look, not the user's minimum. |

## 14. Phase 3: file-level plan

**Built** (section 15). This was the proposal reviewed before any of it was written. Phase 3 is the plan's "candidate profile, LinkedIn and portfolio intelligence" (plan sections 4.1, 4.4, 4.5 and 6). Its acceptance rule: every suggestion traces to content the user supplied or to public source evidence, and no achievement that is not supported is stated as a fact. It builds on what Phase 1 made trustworthy: facts are verified only by the user (`CandidateFactService`), each fact keeps its provenance (`FactProvenance`), and generated text must rest on verified facts (`ResumeEvidenceCheck`, section 11.1).

### 14.1 What exists, and what is missing

| Plan item | Today | Missing |
|---|---|---|
| CV import preview and fact verification inbox | Built in Phase 1 (sections 10 and 11.2): preview, confirm, review filter, edit, verify, revoke | A proposed item cannot be edited before it is accepted; facts cannot be merged or rejected; near-duplicates ("ASP.NET", "ASP.NET Core") are not pointed out |
| LinkedIn text or export review | Only the profile URL is stored | Everything |
| Public GitHub and portfolio review | Nothing | Everything |
| Profile versioning and audit of accepted changes | Accepted changes of facts are audited; `CandidateProfile` has no version and no timestamps (`Infrastructure/Persistence/CandidateProfileDocument.cs`) | A history of what the user accepted |

### 14.2 Steps and files

Four steps, each with its tests and documentation, in this order.

**3.1 The fact inbox**

| Layer | Files |
|---|---|
| Domain | `Entities/CandidateFact.cs`: merging two facts keeps both provenance lists and the verification of neither, unless both were verified by the user. |
| Application | `Features/CandidateFactService.cs`: `MergeAsync`, audited (`FACT_MERGED`); a fact the user rejects is deleted with an audit event that keeps its provenance. `Features/ResumeAnalysisService.cs`: `ConfirmAsync` accepts an edited name or value for a proposed item, stored unverified with the edit recorded. A hint for near-duplicates by the whole-word matcher of Phase 2 (`RoleMatcher.ContainsPhrase`). |
| API, Web | `Api/Endpoints/CandidateFactEndpoints.cs`: `POST facts/{id}/merge`. `Web/src/app/features/profile/profile.component.ts`, `resume-import.component.ts`. |
| Tests | Merging never makes a fact verified; an edited proposal is stored unverified with its source; Vitest for both pages. |

**3.2 LinkedIn profile review** (plan 4.4)

| Layer | Files |
|---|---|
| Domain | New `Entities/ProfileReview.cs`: the sections the user supplied (headline, about, experience, skills, featured), the target roles, each suggestion with the verified facts it rests on, and what the user accepted and when. |
| Application | New `Features/LinkedInProfileReviewService.cs`. Scores of each section by fixed rules (length, the target roles' words, the skills the user verified and the postings ask for: Phase 2's skill demand); rewrite suggestions from the AI provider, checked by the evidence rule of Phase 1: a statement without a verified fact is turned into a question to the user, never shown as a claim. New `Features/LinkedInExportReader.cs` for the archive LinkedIn gives its members ("Get a copy of your data"), read from an upload, with size and entry limits. |
| Infrastructure | `profile-reviews.json` through `JsonListRepository`; added to the export. |
| API, Web | New `Api/Endpoints/ProfileReviewEndpoints.cs` and contracts. New page `features/linkedin-review/` with copy buttons and, for each suggestion, the facts it rests on. |
| Tests | No request is ever made to linkedin.com (an architecture test like `FactVerificationGuardTests`); every suggestion names verified facts or is a question; the archive reader refuses archives over the limits. |

**3.3 Public GitHub and portfolio review** (plan 4.5)

| Layer | Files |
|---|---|
| Application | New `Abstractions/IPortfolioSource.cs`. New `Features/PortfolioReviewService.cs`: a scorecard by fixed rules (a README and its sections, tests, CI workflows, licence, releases, a demo or setup instructions, recent activity with the plan's caveat). Skills the repositories evidence are proposed as **unverified** facts with provenance (the repository, the path, a short excerpt), and become verified only through the existing review. |
| Infrastructure | New `Portfolio/GitHubPublicSource.cs`: the public REST API of `api.github.com` only, with the limits of Phase 2's sources (size, time, https to the same host, cancellation) and the rate limit the API reports. README text is untrusted data: it is passed to a model only inside the delimiters the resume pipeline uses, and is never shown as markup. |
| API, Web | New `Api/Endpoints/PortfolioEndpoints.cs`; new page `features/portfolio-review/`. |
| Tests | Fixtures built in the tests from invented repositories; an instruction inside a README is not followed; no fact is verified by the review. |

**3.4 Profile history**

| Layer | Files |
|---|---|
| Domain, Infrastructure | `CandidateProfile` gains a version and the time of each change (`CandidateProfileDocument.cs`); an accepted suggestion is kept with its review. |
| Tests | An earlier `candidate.json` loads unchanged; every accepted change is audited. |

### 14.3 Decisions needed before Phase 3

| # | Question | Recommendation |
|---|---|---|
| Q1 | LinkedIn input: pasted text only, or also the data archive LinkedIn gives its members? | Both: pasting first, the archive in the same step. Neither touches LinkedIn. |
| Q2 | GitHub: the public API without a token (60 requests an hour), or an optional token in the secret store? | Without a token first. A token only for private repositories, if ever, with the smallest scope and the user's consent. |
| Q3 | Keep reviews in new data files, or only in memory? | Keep them (the plan asks for versioning), and export them like the other files. |
| Q4 | Scores of sections and repositories: rules or a model? | Rules, as for the fit score. The model only writes suggestions, under the evidence rule. |
| Q5 | D2, the branch `Arvind/external-templates` | Decide before Phase 3: it adds two pages and changes the profile pages. |

## 15. Phase 3: as built

Built as the four steps of section 14.2, each with its tests and documentation before the next began, in the order 3.1, 3.4, 3.2, 3.3: the profile history came second because the import of step 3.1 is one of the two ways the profile changes. An independent code review read the whole phase, the app ran in a browser against GitHub's real API, and a list of deliberate defects was run (section 15.7). **Committed** on 30 November 2026 on the branch `arvind-tatpudi-global-career-agent`, on top of the Phase 2 commits, one commit per step. Each step commit holds the working tree as it was tested when the step was finished. Not pushed: the computer's credential helper gives no GitHub login.

| Commit | Content |
|---|---|
| `2058ffb` | The note on the per-commit check of Phase 2 (section 13) |
| `5d9cb9e` | Step 3.1, the fact inbox |
| `0a0ded3` | Step 3.4, profile history |
| `f1a0586` | Step 3.2, the LinkedIn review |
| `93a1d0c` | Step 3.3, the GitHub review |
| `c5d480b` | The fixes of the review and the browser run, with the user documentation they change |
| `d9143a6` | This record (section 15), the plan for Phase 4 (section 16), README and roadmap |

Each commit was then checked out on its own into an empty folder, restored, built and tested there (30 November 2026). Every one builds, and on every one all .NET tests, all Vitest tests and the Angular build pass: from 2,705 .NET and 223 Vitest tests at `5d9cb9e` to 2,784 and 232 at `c5d480b`. `2058ffb`, `d9143a6` and the commit after them, `f087abb`, change only documentation.

The acceptance rule of the phase holds as follows. A suggestion of the LinkedIn review is a statement only when verified facts support it, and otherwise a question; a skill of the GitHub review rests on a file or a language count that GitHub reports, and is a proposal until the user adds it, unverified. Nothing in the phase verifies a fact, and nothing in it signs in to LinkedIn or GitHub or changes anything there.

### 15.1 What each step does

| Step | What it does | Main files |
|---|---|---|
| 3.1 The fact inbox | Two facts of the same type can be merged. The fact kept keeps its words and its own verification and gains the sources of the other (none twice, at most ten, the oldest dropped first); the other is deleted. The merge is audited (`FACT_MERGED`) with what both facts said. The Profile page points out facts that may say the same thing: the same words once case, spacing, a plural, a full stop at the end, a version number ("C# 12") or a note in brackets are set aside. When a fact is deleted, its audit event (`FACT_DELETED`) keeps what it said and where it came from. A new item of a resume preview can be put in the user's own words before it is accepted (**Reword**); it is stored unverified with the resume's line as its evidence, and the audit says that it is in the user's words. | `Domain/Entities/CandidateFact.cs` (`MergeFrom`), `Application/Features/CandidateFactService.cs` (`MergeAsync`, `ListSimilarAsync`, `SimilarFacts`, `DeleteAsync`), `ResumeAnalysisService.cs` (`EditedItems`), `Api/Endpoints/CandidateFactEndpoints.cs`, `Web/src/app/features/profile/profile.component.ts`, `resume-import.component.ts` |
| 3.4 Profile history | The profile (name, current role, current company) has the time it was created and last changed, a revision, and the history of each field change: from what, to what, when, and whether the user typed it or accepted it from a resume, with the resume's name. Saving the same values records nothing. Every change is audited (`PROFILE_UPDATED`, or `PROFILE_UPDATED_FROM_IMPORT`) with each field's value before and after. The Profile page lists the changes. | `Domain/Entities/CandidateProfile.cs`, `Application/Features/CandidateProfileService.cs`, `Infrastructure/Persistence/CandidateProfileDocument.cs`, `Api/Endpoints/CandidateProfileEndpoints.cs`, `profile.component.ts` |
| 3.2 LinkedIn review (plan 4.4) | The user pastes the sections of their LinkedIn profile, or uploads the archive LinkedIn sends its members; the archive is read in memory and its sections are shown in the form to be checked before anything is reviewed. Each section gets a score by fixed rules, with a reason for each rule it does not meet, and the review suggests text. With the user's consent the AI provider drafts more. A suggestion is a statement only when verified facts support it, and otherwise a question to the user. The user marks a suggestion as used or dismisses it; a question cannot be marked as used. Section 15.2 has the rules. | `Domain/Entities/ProfileReview.cs`, `Application/Features/LinkedInProfileReviewService.cs`, `LinkedInExportReader.cs`, `ProfileReviewMapper.cs`, `Api/Endpoints/ProfileReviewEndpoints.cs`, `Web/src/app/features/linkedin-review/linkedin-review.component.ts` |
| 3.3 GitHub review (plan 4.5) | The user names a GitHub account, or up to ten repositories. The app reads their public data from GitHub's REST API without a token. Each repository gets a scorecard by fixed rules, each check with the path or text that shows it, and a list of what is missing; the review suggests an order to pin them in. Skills are proposed only from the languages GitHub counts and from file names, never from what a README says. A proposed skill becomes a fact only when the user adds it, and then it is unverified, with the repository and the file as its evidence. Section 15.3 has the rules. | `Domain/Entities/PortfolioReview.cs`, `Application/Abstractions/IPortfolioSource.cs`, `Application/Features/PortfolioReviewService.cs`, `PortfolioReviewMapper.cs`, `Infrastructure/Portfolio/GitHubPublicSource.cs`, `Api/Endpoints/PortfolioReviewEndpoints.cs`, `Web/src/app/features/portfolio-review/portfolio-review.component.ts` |

### 15.2 The LinkedIn review

**What it reads.** Pasted sections, or LinkedIn's export ("Get a copy of your data"). Of the export only `Profile.csv` (headline, summary, websites), `Positions.csv` (at most 50 positions) and `Skills.csv` are read. An archive over 20 MB or with more than 5,000 entries is refused, and so is a file in it over 2 MB, by its declared and by its actual size. The archive is not stored. The sections may hold at most: headline 220 characters and About 2,600 (LinkedIn's own limits), experience 20,000, featured 4,000, and 100 skills of up to 80 characters each.

**Scores.** Rules version 1. Headline 20 points, About 20, experience 20, skills 15, featured 10. The rules look at length, the words of the target roles, the verified facts and the skills that the postings in the app ask for (the skill demand of Phase 2). A rule that cannot apply, for example because no target role was given, is left out of the section's maximum. Each section lists what it lacks.

**Suggestions from the rules.** A headline from the profile's current role and the verified skills that postings ask for; "Open to … roles" for target roles that the current role does not already name; an About text and experience lines made of verified facts; the verified skills missing from the skills list. Questions, not statements: a skill that postings ask for and that the user has not verified, and an empty Featured section.

**Drafts from the AI provider.** Only when the user ticks **Draft with AI**, never with the offline provider, and never while no fact is verified. The provider receives the sections, the profile's current role, the target roles and at most 60 verified facts (`docs/llm-provider.md` lists what is sent). The LinkedIn text is put between markers. Every kind of line break in what is sent becomes a plain one, and a run of three or more `#` anywhere becomes two, so the text cannot write the marker that ends it. At most eight drafts are kept.

**The evidence check** (`LinkedInProfileReviewService.CheckDraft`, `ClaimEvidence`). A draft is a statement only when it cites at least one of the facts that were sent, and everything it claims stands in those facts or in the profile's current role. A claim is a number, in digits or in words ("twelve", "a dozen"), compared by its value; a capitalised name that is not one of a fixed list of ordinary words ("Google", "Jenkins"); a word shaped like a technology (with a digit, `#`, `+`, `/` or `.`, or a capital after its first letter: "k8s", "TensorFlow"); a term of the technology vocabulary; and, in any case, a word of a job title, a seniority, a qualification or an award, or a vague quantity ("senior", "certified", "hundreds"). A target role counts only where the draft says that the user looks for it ("Open to … roles"); the other names of a role in the job search never count. Any other draft is shown as a question to the user, with what it claims that its facts do not state. When the user marks a statement as used, the check of its facts runs again: if one of them has been withdrawn since, the decision is refused (409). The check reads words, not meaning: a claim in ordinary words ("led the team") passes when the draft cites a fact, which is why the facts a draft cites are shown beside it.

### 15.3 The GitHub review

**What it reads.** Only `api.github.com`, without a token: the account's own public repositories, most recently changed first, the ones the user named before them, six in all unless more are named. For each repository: its languages, its file tree (at most 5,000 paths), its README (at most 20,000 characters) and whether it has a release. Three repositories are read at a time, each answer up to 8 MB and 20 seconds. Once GitHub refuses a request (403 or 429: without signing in it allows 60 requests an hour), nothing more is asked, and the review says so once. The notes also name a repository that is not found or has moved, a part that could not be read, and the repositories left out because they are empty. README text is shown as text, never as markup, and no AI provider is asked anything in this review.

**The scorecard.** Rules version 1. Up to twelve checks, each with the path or text that shows it: a README, a README that says what the project is for (300 characters of prose), setup or usage instructions (a heading that says how to install or start it), tests, an automated build, a licence, documentation beyond the README, container or deployment files, a demo or homepage address, a description, topics, and published releases when GitHub says. A check whose part of the repository GitHub did not answer for (the file list or the README) is marked as not checked, not as missing. The score is the share of the checks made that pass. A repository not changed for a year, a fork and an archived repository are noted, with the plan's caveat that little recent activity says nothing about skill. The pinning order lists own, active repositories whose every check was made, best scorecard first.

**Proposed skills.** From a language that makes up at least 10% of a repository's code by GitHub's count (not `Dockerfile`, `Makefile` and other file types that are counted by name instead), and from 15 file-name rules: a .NET project file, `angular.json`, a Dockerfile or compose file, a GitHub Actions workflow, Terraform, Kubernetes, Bicep, Azure Pipelines, GitLab CI, Maven, Gradle, Next.js, Playwright, Jest and Flutter. A skill already among the facts is shown as such. **Add to profile** stores an unverified fact of source type `GITHUB`; each repository that shows the skill is a source with `github.com/owner/name` as the document, the file as the section and what shows the skill as the excerpt. The audit records the review (`PORTFOLIO_REVIEW_CREATED`, "no fact was added") and the fact (`FACT_CREATED`, `FACT_SOURCE_ADDED`).

### 15.4 API

| Endpoint | Change |
|---|---|
| `GET /api/candidate-profile/facts/similar` | New. Groups of facts that may say the same thing. |
| `POST /api/candidate-profile/facts/{id}/merge` | New. Merges the fact named in the request into `{id}`: 200 with the fact kept, 400 when the two are one fact or of different types, 404. |
| `DELETE /api/candidate-profile/facts/{id}` | Unchanged; the audit event now says what the fact said and where it came from. |
| `POST /api/candidate-profile/import/confirm` | Takes `editedItems`: the user's own name and value for new items. A reworded item must also be accepted; an unknown item, an item reworded twice or wording over 1,000 characters is a validation problem, and nothing is written. |
| `GET` and `PUT /api/candidate-profile` | The response adds `createdAt`, `updatedAt` (null for a profile an earlier version wrote), `revision` and `history`. |
| `/api/profile-reviews` | New. `GET` (list), `GET /{id}`, `POST` (review pasted text), `POST /linkedin-export` (reads the archive, stores nothing), `POST /{id}/suggestions/{suggestionId}/decision` (404, 400, or 409 when its facts are no longer verified or it is a question), `DELETE /{id}`. |
| `/api/portfolio-reviews` | New. `GET` (list), `GET /{id}`, `POST` (account or repositories; 400 for a name that is not a GitHub name), `POST /{id}/skills/{proposalId}/add` (returns the review and the unverified fact; 409 when it is a fact already), `DELETE /{id}`. |

### 15.5 Stored data and compatibility

| File | This version reading an earlier file | An earlier build reading this version's file |
|---|---|---|
| `candidate.json` | Loads unchanged: no times, revision 0 and no history until the profile next changes. `IntegrationTests · CandidateProfileStoreCompatibilityTests`. | Reads the name, role and company and passes over the four new properties. If it saves the profile, it drops them, and the history starts again with the next change. |
| `candidate-facts.json` | No change of format. A merged fact is a fact with more sources; a fact added from GitHub has the source type `GITHUB` and its provenance in the existing fields. | Reads both as it reads any unverified fact. |
| `profile-reviews.json`, `portfolio-reviews.json` | New, and part of a backup. | Not read. An earlier build that imports a backup holding them skips them and names them as skipped. |
| `audit.json` | New event names: `FACT_MERGED`, `PROFILE_REVIEW_CREATED`, `PROFILE_REVIEW_DELETED`, `PROFILE_SUGGESTION_ACCEPTED`, `PROFILE_SUGGESTION_DISMISSED`, `PROFILE_SUGGESTION_REOPENED`, `PORTFOLIO_REVIEW_CREATED`, `PORTFOLIO_REVIEW_DELETED`. `PROFILE_UPDATED` and `PROFILE_UPDATED_FROM_IMPORT` are now written by the profile service, with each field's value before and after. | Events are text; an earlier build lists them. |

### 15.6 Behaviour a user will notice

- The Profile page points out facts that may say the same thing and offers to merge them; any two facts of one type can be merged with **Merge with another fact**. The page warns before an unverified fact absorbs a verified one, because the fact kept keeps its own status.
- Deleting a fact asks for confirmation and names what is lost; the audit trail keeps what the fact said.
- A new item of a resume import can be reworded before it is accepted, and is marked "your wording".
- The Profile page lists the changes of the name, role and company, with where each came from.
- Two new pages: **LinkedIn review** and **GitHub review**. Copying a suggestion and marking it as used are separate: nothing is sent to LinkedIn. A skill from GitHub appears on the Profile page as unverified, with GitHub as its evidence, until the user verifies it.
- When GitHub refuses requests because its hourly limit is used up, the GitHub review stops asking, says so once, and marks the checks it could not make as **not checked**.

### 15.7 Verification

An independent code review read the whole phase, the app ran in a browser against GitHub's real API, and a list of deliberate defects was run before and after the review. Verified on 30 November 2026.

**The review.** The reviewer read every change and ran parts of the code against the built assemblies with fakes. It found no path that makes a fact verified without the user: a merge keeps the verification of the fact kept, a reworded import item and a skill added from GitHub are stored unverified, and a LinkedIn decision changes no fact and checks again that the facts it rests on are verified. It reported five findings. Each was fixed with tests.

| # | Severity | Finding | Fix | Tests |
|---|---|---|---|---|
| R1 | High | The other names of a role family counted as evidence for an AI draft. A role family ".NET Developer" with the other names "ASP.NET Core" and "Blazor Developer" let the draft ".NET Developer \| C#, ASP.NET Core, Azure, Blazor", citing only the verified fact "C#", be shown as a statement resting on verified facts. These are roles the user wants, not skills they have. | Only the facts a draft cites and the profile's current role are evidence. A target role counts only where the draft says that the user looks for it ("Open to … roles"), and the other names of a role never. | `Application.Tests · LinkedInProfileReviewTests.ATargetRole_SupportsADraftOnlyAsARoleTheUserLooksFor_AndItsOtherNamesNever` |
| R2 | Medium | Numbers in words, technologies the vocabulary does not know, employers and titles were not checked. "Led a team of twelve engineers for five years…", "Built Go services with Jenkins pipelines and TensorFlow models in C#" and "Staff Engineer at Google \| C#", each citing only "C#", were statements. | `ClaimEvidence` (section 15.2). | `LinkedInProfileReviewTests.ADraftThatSaysMoreThanItsFacts_InWordsOrInNames_IsAQuestion` |
| R3 | Medium | A part of a repository that GitHub did not answer for (its limit, a time-out) was scored as missing: "No README", "No tests" and a low score, which also decided the order to pin. Every later request was still sent, and failed the same way. | The source says whether it read the file list and the README. A check that needs what was not read is marked as not checked, the score counts the checks made, and such a repository is left out of the order to pin. After a 403 or a 429 nothing more is asked, and one note says why. | `PortfolioReviewTests.WhatGitHubDidNotAnswerFor_IsNotChecked_IsNotCountedAsMissing_AndKeepsTheRepositoryOutOfTheOrderToPin`, `IntegrationTests · GitHubPublicSourceTests.AfterGitHubRefusesARequest_NothingMoreIsAsked_AndWhatWasNotReadIsMarkedAsNotRead`, `AListOfFilesInAnotherForm_IsNotTakenForAnEmptyRepository`, Vitest `portfolio-review.component.spec.ts` |
| R4 | Low | Without a saved role, the About text of the rules called the user an "Engineer". | Without a role it names no title ("Verified experience in …"). | `LinkedInProfileReviewTests.WithoutASavedRole_NoSuggestionGivesTheUserATitle` |
| R5 | Low | The marker that ends the LinkedIn text could still be written in it: after a lone carriage return, U+2028 or U+0085, or inside a line. | Every line break becomes a plain one, and three or more `#` anywhere become two. | `LinkedInProfileReviewTests.TheEndMarker_CannotBeWrittenInTheText_AfterAnyLineBreakOrInsideALine` (four cases) |

The reviewer also noted that a repository name with a line break before its slash ("owner\n/name") passed the check of GitHub names, because `$` matches before a final line break; GitHub's host could not change. The patterns now end with `\z` (`PortfolioReviewTests.OnlyGitHubNames_AreAskedFor`). Two texts of the pages were corrected with the fixes: the notice of the LinkedIn page promised that a draft stating "anything" unsupported becomes a question, and did not say that the current role is sent.

**Found in the browser run.** Against GitHub's real API with the account `tatpudiarvind`, before the review:

| # | Finding | Fix |
|---|---|---|
| B1 | A repository without a commit made GitHub answer 409 for its files, and got a note and a scorecard of nothing. | It is left out with one note, by the size GitHub reports (`GitHubPublicSourceTests`). |
| B2 | A README written on Windows starts with a byte-order mark, which kept "# " in the text shown as the project's purpose. | The mark is removed when the README is read (`GitHubPublicSourceTests`, `PortfolioReviewTests.SetupInstructions_…`). |
| B3 | Setup instructions were found in any heading with "running" or "build" ("Build status", "Optional: scripted end-to-end check against a running API"). | A heading must say how to install, start or use the project (`PortfolioReviewTests.SetupInstructions_AreAHeadingThatSaysHowToInstallOrStartTheProject`, eight cases). |
| B4 | The headline finding "It is short" spoke of the skills postings ask for when no posting was stored. | The wording follows whether postings are stored (`LinkedInProfileReviewTests.WithoutStoredPostings_NoFindingSpeaksOfWhatPostingsAskFor`). |
| B5 | On a narrow screen the text box of a long headline suggestion cut its text. | Its height follows its text. Checked in the browser. |
| B6 | On a narrow screen the lines of a fact on the Profile page were spread apart, by an earlier rule of the page (`flex: 1 1 16rem` in a column). | Corrected in the rule for narrow screens that the new hints use. Checked in the browser. |

**Deliberate defects.** A list of changes to the production code, each put into a copy of the code on its own, with the tests that should notice run after it. On the first run the list held 48 changes, and 45 made a test fail. Of the other three, two were closed with sharper tests: the tests of the reviews kept counted with the limit itself, so a changed limit changed what they expected, and no test of the order to pin had a fork in it. One was taken out with its reason: the bound of three characters in the plural rule of the similar-facts hint narrows only a hint that the user decides on, and no name of one or two letters was found for which either reading misleads. After the review the list held 62 entries: the entries of changed code were rewritten, and 15 were added for the claim check, the markers, the invented title and the GitHub fixes. The 38 entries of the LinkedIn and GitHub groups, which hold every changed and new entry, were run again, and each made a test fail. The other 24 had each made a test fail on the first run, and neither their code nor their tests changed afterwards.

**Results.** The build, the tests, the smoke test and the design detector ran on the final working tree.

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **2,784 passed**, 0 failed, 0 skipped (2,667 after Phase 2). Domain 349, Application 1,928, Agents 98, Integration 167, Logging 49, Api 161, Worker 32. The whole suite ran on the final production code; the last test (B4), added after it, ran with the whole Application suite. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **2,784 passed**, in the same way. |
| `npm test -- --watch=false` | **232 passed** in 22 spec files (217 in 20 after Phase 2). |
| `npm run build` | Passed. Initial bundle 789.86 kB, 182.34 kB transferred (789.64 kB after Phase 2). |
| `scripts/smoke-test.ps1` against an empty data directory | Passed: it ends with "smoke test passed", which it prints only when every check held. Its audit list shows `PROFILE_UPDATED_FROM_IMPORT`, now written by the profile service. |
| A review against GitHub's real API | The account `tatpudiarvind`: six repositories read and scored; an empty one left out with a note (B1); **Add to profile** on the proposed skill Docker made an unverified fact with the repository as its source, shown so on the Profile page. |
| Run in a browser | The app's built-in browser, at 1280 pixels and in a frame of 390 pixels: merging facts from the hint, the profile history, the LinkedIn review with **I used this**, the GitHub review, and after the review fixes a check that was not made with the note under the score. Nothing ran over the width of the page. Deleting a fact and rewording an import item rest on the automated tests. |
| Design detector (`impeccable`) | No findings in the changed components. |

Not run against a live service: an AI provider drafting LinkedIn suggestions, LinkedIn's export of a real member, and GitHub's hourly limit running out. These rest on the automated tests.

### 15.8 Tests changed or removed, with the reason

No test was removed or renamed, and no assertion was weakened. Phase 3 adds 117 .NET tests and 15 Vitest tests.

| Test | Change | Reason |
|---|---|---|
| `Application.Tests · CandidateProfileServiceTests`, `ResumeAnalysisServiceTests`, `JobDiscoveryServiceTests`, `ResumeImportTestKit` | The profile service is built with the audit service, and `UpdateAsync` names the user. | The profile service audits every change of the profile (3.4). |
| `Api.Tests · DataHandlingApiTests`, the backup flow | It also makes a LinkedIn review, and expects `profile-reviews.json` in the backup. | The test fails for a data file that is written but neither exported nor secret; the new file must be in a backup. |
| Vitest `profile.component.spec.ts`, `resume-import.component.spec.ts` | Mocks for the hint, the merge, the history and the rewording. | 3.1 and 3.4 call new API methods from these pages. |

### 15.9 Decisions, and where the build differs from section 14

| Item | As built |
|---|---|
| Q1 LinkedIn input | Both pasting and LinkedIn's export, as recommended. |
| Q2 GitHub | The public API without a token, as recommended. No token can be configured. |
| Q3 Reviews | Stored (`profile-reviews.json`, the latest 20; `portfolio-reviews.json`, the latest 10) and exported, as recommended. |
| Q4 Scores | Fixed rules with a version; the model only drafts LinkedIn suggestions, under the evidence check. |
| Q5 / D2 branch order | Not decided. `Arvind/external-templates` is not merged. |
| Merging | Section 14.2 proposed that a merged fact be verified only when both were. As built, the fact kept keeps its own status: what the user verified is the claim in its words, and a merge adds sources, as adding a source to a fact did before. The page warns when an unverified fact would absorb a verified one. |
| Near-duplicates | Section 14.2 proposed the whole-word matcher of Phase 2. It would pair "Azure" with "Azure DevOps", "SQL" with "SQL Server" and "ASP.NET" with "ASP.NET Core", which name different things; the hint uses the stricter rule of section 15.1. |
| Rejecting a fact | Deleting it, with the audit event that keeps what it said (no separate "rejected" state). |
| Portfolio | GitHub only. A portfolio website is not read: fetching any address the user gives needs the network safety of plan section 7 (resolved addresses, private ranges) first. No case study or README draft is written. |
| Provenance of a GitHub fact | The existing fields (document `github.com/owner/name`, section the file); no address field was added. |
| The profile's audit | Moved from the import into the profile service, so that a typed change and an accepted change are audited by one rule. |

### 15.10 Open risks

| Risk | Detail |
|---|---|
| Scores are rules | They measure what can be counted (length, words of the target roles, files present), not quality. Each finding says what it rests on. |
| GitHub's limit | Without a token GitHub allows 60 requests an hour from one address, and one review of six repositories takes about 25. A second review within the hour can run out; the notes say so. |
| The LinkedIn export | Its format is not documented by LinkedIn. The reader finds a file's header within its first five rows and names what it could not find, but a changed format can leave sections empty, for the user to paste instead. |
| Skills from file names | A Dockerfile shows that a repository has one, not that the user wrote it; the review says so, and every proposal stays a proposal until the user adds and verifies it. |
| Wording of the AI drafts | The evidence check reads words, not meaning (section 15.2). A claim made only of ordinary words ("led the team") passes when it cites a fact, so the facts it cites are shown beside it and the user decides. The check is strict the other way: a draft that names a word the app takes for a name, such as a capitalised word it does not know, becomes a question even when it is harmless. |
| Markers in the prompts of Phase 1 | The job posting (`Agents/Tools/Tools.cs`, `Data`) and the resume text of an import (`ResumeAnalysisService`) are put between markers that a line break other than a plain one (a lone carriage return, U+2028) or a marker inside a line can still write. The LinkedIn review no longer has this weakness (section 15.7). The same fix belongs to Phase 4, which changes those prompts (section 16). **Corrected in Phase 4 (section 17.11):** only the import was open to it. `Tools.Data` already turned every run of three or more `#` into one, inside a line too, so no marker could be written there; the import now uses the rule of the LinkedIn review (`PromptText`). |

## 16. Phase 4: file-level plan

**Built (section 17).** The proposal as it was reviewed before any of it was written. Phase 4 is the plan's "resume studio and ATS estimate" (plan sections 4.6 and 6). Its acceptance rule: the master resume is never changed, every generated claim maps to verified evidence, and the user can accept or reject edits one by one. It builds on the approval kernel (an approval is bound to the hash of its payload, its action, its mode and an expiry, is used once, and every execution goes through `ExecuteApprovedActionCommand` and `ExternalActionGuard`), on the evidence rule of Phase 1 (`ResumeEvidenceCheck`) and on the claim check of Phase 3 (`ClaimEvidence`).

### 16.1 What exists, and what is missing

| Plan item | Today | Missing |
|---|---|---|
| Keyword map of a posting | `JobAnalysis` (`Domain/Entities/Job.cs`) holds required skills, nice-to-have skills, responsibilities and seniority, read by the AI provider (`AnalyzeJobTool`) or the offline provider. `JobFitScoring` lists matched and missing skills by whole words (`RoleMatcher.ContainsPhraseOrItsPlural`). | A map of the terms with their variants ("CI/CD" and "CI CD"), and where each stands in a resume. |
| ATS estimate | Nothing. `OpenXmlTemplateFidelityChecker` compares the copy with the master (styles, fonts, headings, order, page estimate), not with a posting. | Coverage of required and preferred terms, before and after tailoring; structure checks (headings, dates, contact details, tables and columns, file type); the label "estimate"; "do not add unless true" for a missing term that no verified fact supports. |
| Evidence for each edit | `CustomizeResumeTool` (`Agents/Tools/Tools.cs`) keeps a change only when it quotes a paragraph of the resume and names a verified fact; `ResumeEvidenceCheck` checks the names again when approval is requested, given and used (section 11.1). | The new text is not checked claim by claim: a change that names a verified fact can still add a number or a technology that the fact does not state. |
| Accept or reject each edit | `ResumeChange(Section, OldText, NewText, Evidence)` in `Domain/Entities/ResumeVersion.cs` has no id. The payload of the approval (`ResumeVersion.PayloadForApproval()`) is every change as `Section|OldText|NewText`, so one approval covers the whole version. | A stable id and a decision for each change; an approval of the accepted changes only; the document written from them only. |
| Before and after | The job page shows each change's old and new text; `ResumeService.PreviewAsync` returns the paragraphs of a temporary tailored copy with the fidelity report. | The master and the copy side by side, with the estimate before and after. |
| Cover letter and e-mail | `GenerateCoverLetterTool` writes nothing without a verified fact (section 11.1). Its output is checked only for a subject and a body. | The claim check of the letter and the recruiter e-mail. |
| Country guidance | `CountryProfile` (11 countries) has `PhotoExpected`, `IncludeDateOfBirth` and `IncludeNationality`, and notes such as Germany "Include date of birth, nationality…" and the UAE "Photo, nationality and visa status are commonly included"; `CountryResumeAdvisor` checks headings, length, a date of birth and spelling. | Guidance that is configurable and not prescriptive: optional fields shown with a warning and left out unless the user chooses them; work authorisation stated only from a verified fact. |
| PDF | `OfficeDocumentExporter` (`ResumeAutomation/Word`) converts with Word on Windows or LibreOffice (`soffice --headless`), opens the source read-only and records the SHA-256 of the result; without either, the export says so and the DOCX stays. | Nothing new is needed for safety; the preview of a PDF is what is missing. |
| Golden-file tests | The document tests build their fixtures in code; no document is stored under `tests/`. | Stored documents with the expected result of each change. |
| Prompt markers | Section 15.10: `Tools.Data` and `ResumeAnalysisService` escape a marker only at the start of a line. | The fix of the LinkedIn review. |

### 16.2 Steps and files

Six steps, each with its tests and documentation, in this order.

**4.1 Keyword map and ATS estimate**

| Layer | Files |
|---|---|
| Domain | New `Entities/AtsEstimate.cs`: each term (required or preferred, the variants found, where in the resume, the verified facts that support it or none), the coverage of required and of preferred terms, the structure checks with what each rests on, the version of the rules and the label "estimate". |
| Application | New `Features/AtsKeywordMap.cs`: the terms of a posting from its `JobAnalysis` and the technology vocabulary, with variants by fixed rules (case, plural, punctuation, and a small table of known pairs such as "JS" and "JavaScript"). New `Features/AtsEstimator.cs`: the coverage of a resume's text by whole words; a term counted once, so that repeating it does not raise the estimate and a copy that repeats one is flagged; structure checks (the headings the country expects, dates in one format, an e-mail address and a telephone number, tables, text boxes and columns, the file type), each with what it rests on and without any claim about a particular employer's system. A missing term that no verified fact supports is labelled "do not add unless true". |
| API, Web | `GET /api/jobs/{id}/ats-estimate` for the master and for a tailored version. A panel on the job page, titled as an estimate. |
| Tests | Postings and resume texts made in the tests, with the terms each must find and miss; variants; a term found only as a variant; "do not add unless true"; each structure check; repeated terms counted once. |

**4.2 Claim check for generated text**

| Layer | Files |
|---|---|
| Application | `ClaimEvidence` (section 15.2) checks the new text of each resume change against the facts it cites and the old text it replaces, in `ResumeEvidenceCheck` and so at each of its three points; the same for cover letters and recruiter e-mails against the facts they were written from. A change that states more is not proposed: it is shown as a question, as in the LinkedIn review. |
| Agents | `Tools/Tools.cs`: `CustomizeResumeTool` and `GenerateCoverLetterTool` use the check; `Data` gets the marker fix of section 15.7, and `ResumeAnalysisService` too. |
| Tests | Each kind of claim (number, name, technology, title) in a change, a letter and an e-mail; what the old text already said may stay; markers after any line break and inside a line. |

**4.3 Accept or reject each change**

| Layer | Files |
|---|---|
| Domain | `ResumeChange` gains an id and a decision (proposed, accepted, rejected, with its time). `ResumeVersion.PayloadForApproval()` holds the accepted changes only, with their ids; a version without an accepted change cannot be sent for approval. A version stored by an earlier build has no decisions: its changes count as accepted, as its approval covered them all, and ids are given when it is read. |
| Application | `ResumeService`: a decision on a change, audited. A decision after approval was requested changes the payload, so `ExternalActionGuard` refuses the old approval, and the page says that approval must be requested again. `ExecuteApprovedActionCommand.ApplyResumeAsync` writes only the accepted changes. |
| API, Web | `POST /api/resumes/{id}/changes/{changeId}/decision`. `Web/src/app/features/jobs/job-detail.component.ts`: accept or reject each change; the approval asks for the accepted ones and says how many. `features/approvals/approvals.component.ts` shows the changes an approval covers. |
| Tests | The hash covers exactly the accepted changes; a decision after approval makes the approval unusable; a rejected change never reaches the document; a `resumes.json` of an earlier build loads, and its approvals stay valid. |

**4.4 Side by side, with the estimate before and after**

| Layer | Files |
|---|---|
| Application | `ResumeService.PreviewAsync` returns the master's paragraphs and the copy's, aligned, each changed paragraph with its change and evidence, and a change that found no paragraph named as such; the estimate of both. |
| Web | `job-detail.component.ts`: the two columns (one on a narrow screen), changed paragraphs marked, the estimate before and after. |
| Tests | Alignment for a changed, an unchanged and a skipped paragraph; Vitest for the view. |

**4.5 Country guidance**

| Layer | Files |
|---|---|
| Domain | `CountryProfile`: a photo, a date of birth, nationality and marital status become optional fields, each with a neutral note of the custom, left out unless the user chooses them. Wording about the right to work or sponsorship only from a verified fact. |
| Application, API | Guidance from configuration (`CountryGuidance`), with today's table as the starting values, as for `Discovery:Defaults`; the user's choice for each optional field in the settings. `CountryResumeAdvisor` reports, and adds nothing. |
| Tests | No default advice to add a photo, a date of birth or nationality; the user's choice is kept; no work authorisation wording without a verified fact. |

**4.6 Documents**

| Layer | Files |
|---|---|
| Infrastructure | PDF as today, through `OfficeDocumentExporter` where Word or LibreOffice is installed; otherwise the DOCX, and the page says why. |
| Tests | Golden documents under `tests/ArvindJobHunter.IntegrationTests/Golden/`, made once from code and kept: each change of the fixtures applied and compared with the expected document part by part (styles, runs, numbering, sections), ids and times set aside; the master's SHA-256 unchanged after every output; a check that an unsupported keyword is never written. |

### 16.3 Decisions needed before Phase 4

| # | Question | Recommendation |
|---|---|---|
| Q1 | The estimate: one number, or the coverage of required and preferred terms apart? | Both coverages shown apart, and one estimate of 75% required and 25% preferred, labelled as an estimate, as the plan asks for a score before and after. |
| Q2 | May a change keep what the text it replaces already says, though no verified fact states it? | Yes: the master is the user's own text. A change may keep a claim of the old text, never add one. |
| Q3 | One approval for the accepted changes, or one for each change? | One for the accepted set: the document is written once. A decision changed afterwards voids the approval. |
| Q4 | Country guidance in configuration, in the user's settings, or both? | The customs in configuration, as starting values; the user's choice of optional fields in the settings. |
| Q5 | PDF where no office suite is installed? | No new library: DOCX first, PDF where Word or LibreOffice exists, as today. |
| Q6 | D2, the branch `Arvind/external-templates` | Decide before Phase 4: it changes the resume template pages that Phase 4 changes too. |

## 17. Phase 4: as built

Built as the six steps of section 16.2, each with its tests. An independent code review read the whole phase, the app ran in a browser, and a list of deliberate defects was run (section 17.9). **Committed** on 30 November 2026 on the branch `arvind-tatpudi-global-career-agent`, on top of the Phase 3 commits, as two commits: `ee848fe`, the code with its tests and the user documentation, then `52bd041`, this record. Unlike the earlier phases it is not one commit per step: the steps share files (`ResumeService`, `ClaimEvidence`, the job page), and the working tree was not kept as it stood at the end of each step, so a commit for a step would be a state that was never tested. `ee848fe` was then checked out on its own into an empty folder, restored, built and tested there: it builds, and all 2,930 .NET tests, all 254 Vitest tests and the Angular build pass. `52bd041` and the commit after it change only documentation. Not pushed: the computer's credential helper gives no GitHub login. The decisions of section 16.3 were not answered before the build; it follows the recommendation of each, and section 17.11 says where.

The acceptance rule of the phase holds as follows. The master resume is only read: the writer makes a copy, the estimate and the side-by-side view apply the accepted changes in memory, the layout of a Word file is read with the file opened read-only, and the golden tests compare the master's SHA-256 before and after every output. Every claim in the new text of a resume change must stand in the verified facts it cites or in the text it replaces; that is checked when the model proposes the change, when the user accepts it, when approval is asked for, when the user approves and when the copy is written. A sentence of a cover letter or a recruiter e-mail that its facts do not support is left out and named. The user accepts or rejects each change on its own, and only accepted changes are approved and written.

### 17.1 What each step does

| Step | What it does | Main files |
|---|---|---|
| 4.1 Keyword map and estimate | The terms of a posting are the skills its analysis read, each with the other ways it is written. The estimate counts the terms a resume has, each once however often it stands, and checks the resume's structure; each check says what it reads. It is labelled as an estimate wherever it is shown. Section 17.4 has the rules. The job page shows the estimate of the master on the analysis tab. | `Domain/Entities/AtsEstimate.cs`, `Application/Features/AtsKeywordMap.cs`, `AtsEstimator.cs`, `AtsService.cs`, `Application/Abstractions/IResumeLayoutInspector.cs`, `ResumeAutomation/Word/OpenXmlResumeLayoutInspector.cs`, `Api/Endpoints/JobEndpoints.cs`, `Web/src/app/features/jobs/ats-estimate.component.ts` |
| 4.2 Claim check of generated text | The new text of a resume change may state only what the facts it cites and the text it replaces state. A cover letter or a recruiter e-mail may state only what the facts sent to the model, the candidate's name and the profile's current role state; the employer may be named beside the role applied for or as the one to join. A change that states more is not proposed, and the run's note names what it stated; a sentence of a letter that states more is left out and named. Section 17.3 has the rules. The resume text of an import is put between markers that it cannot write (`PromptText`). | `Application/Features/ClaimEvidence.cs`, `LetterEvidence.cs`, `ResumeEvidenceCheck.cs`, `PromptText.cs`, `ResumeAnalysisService.cs`, `Agents/Tools/Tools.cs`, `Agents/AgentOrchestrator.cs` |
| 4.3 Accept or reject each change | Each change has an id (`c1`, `c2`…) and the user's decision. Only accepted changes are put up for approval, are in the hash of the approval, and are written. "Prepare application" no longer asks for approval: the user decides on each change first, then asks for approval of the accepted ones. Section 17.2 has the rules. | `Domain/Entities/ResumeVersion.cs`, `Application/Features/ResumeService.cs` (`DecideAsync`, `RequestApprovalAsync`), `ExecuteApprovedActionCommand.cs`, `Api/Endpoints/ResumeAndEmailEndpoints.cs`, `Web/src/app/features/jobs/job-detail.component.ts`, `resume-decisions.ts`, `prepared-result.ts` |
| 4.4 Side by side | **Compare with master** shows each paragraph of the master beside the same paragraph of the copy, marks the changed ones, says what became of each change (in the copy; accepted, but its original text not found; not accepted), and shows the estimate before and after. It is worked out in memory, as the writer would apply the accepted changes: each replaces the first place its original text stands (`TailoredText`). No copy is written. | `Application/Features/TailoredText.cs`, `ResumeReviewService.cs`, `Api/Endpoints/ResumeAndEmailEndpoints.cs`, `Web/src/app/features/jobs/resume-review.component.ts` |
| 4.5 Country guidance | The conventions of the 11 countries describe what is usual and prescribe nothing. A photo, a date of birth, nationality and marital status are optional details, each with a neutral note of the custom. The app never adds one; the user chooses in Settings which ones their resume carries. Configuration can change each country's conventions. Section 17.5 has the rules. | `Domain/Entities/CountryProfile.cs`, `CountryResumeAdvisor.cs`, `Application/Features/CountryGuidance.cs`, `JobSearchPreferencesService.cs`, `Api/CountryGuidanceConfiguration.cs`, `Web/src/app/features/settings/job-search-preferences.component.ts` |
| 4.6 Documents | Golden documents: a stored master and the expected main part of six cases, each compared part by part with what the writer makes, the master's SHA-256 compared before and after. PDF as before (Q5). | `tests/ArvindJobHunter.IntegrationTests/Golden/`, `GoldenDocumentTests.cs` |

### 17.2 Accepting and rejecting changes

**The rule.** A change that "Prepare application" proposes is `PROPOSED` until the user decides: `ACCEPTED`, `REJECTED`, or `PROPOSED` again (**Undo**). Only accepted changes are in the payload of the approval (`ResumeVersion.PayloadForApproval`), and so in its hash, and only they are written (`ExecuteApprovedActionCommand.ApplyResumeAsync`). Approval is refused while no change is accepted. One approval covers the accepted set (Q3). Its summary, which the Approvals page shows, lists each accepted change with its id, its section and its old and new text (each shortened to 120 characters), and says how many were rejected or left undecided.

**Accepting checks the evidence again.** A change is accepted only while every fact it names is verified and it states nothing that those facts or the text it replaces do not (`ResumeEvidenceCheck`); otherwise the decision is refused with the reason. Rejecting and undoing are never refused. Repeating the decision a change already has changes nothing.

**A decision after approval was asked for.** When a decision changes which changes are accepted, the payload is no longer the one approval was asked for: the pending approval is withdrawn (`ApprovalService.InvalidateForTargetAsync`, as when the template changes), the version goes back to `PROPOSED`, an application awaiting approval goes back to `RESUME_PREPARED`, and the page says that approval must be asked for again. An approval already given is refused at execution for the same reason: its hash no longer matches. A decision that leaves the accepted set as it was, such as undoing a rejection, withdraws nothing. Once the tailored resume is written (`GENERATED`) decisions are refused. Each decision is audited: `RESUME_CHANGE_ACCEPTED`, `RESUME_CHANGE_REJECTED` or `RESUME_CHANGE_REOPENED`, with the change's id and section.

**A version stored by an earlier build** has no ids and no decisions. Its changes get ids when it is read, worked out the same way each time, and a change without a decision counts as accepted, since the approval of its time covered every change. Its payload is what it was, so an approval it holds keeps its hash.

### 17.3 The claim check

**Resume changes.** The check of Phase 3 (`ClaimEvidence`, section 15.2) compares the new text of each change with the name and value of each fact it cites and with the text it replaces. A change may keep what the replaced text says, but adds nothing (Q2). A claim is a number, in digits or in words; a capitalised name that is not an ordinary word; a word shaped like a technology; a term of the technology vocabulary (the app's own, the verified skills and the skills of the posting); and a word of a job title, a seniority, a qualification, an award, a vague quantity or, new in Phase 4, the right to work ("visa", "sponsorship", "citizen", "permit", "clearance"). `CustomizeResumeTool` leaves out a change that states more, and the run's note names what it stated; `ResumeEvidenceCheck` applies the same check when a change is accepted, when approval is asked for, when the user approves and when the copy is written.

**Naming the job.** The job a text is written for may be named as that job, never as one the user held. Its title is set aside after words of looking or applying ("targeting", "applying for", "open to"), as the employer's posting ("your Backend Engineer opening", "this … role"), or after words about the job ("excited about", "regarding", "noticed", "a strong fit for", "bring C# to the … role"), each with "at" and the employer after it. After any other word, among them the words of holding a job ("held the … position", "worked in a … role", "promoted to the … role"), it is a claim. The employer is set aside only there and after "join", "applying to" or "interview with" ("join Contoso"); "I joined Contoso" and "I worked at Contoso" are claims.

**Where a change stands.** A capitalised word at the start of a sentence, a line or a bullet is not a claim by that alone. The new text of a change stands where the text it replaces stands, so its first word starts a sentence only when the replaced text does: `CustomizeResumeTool` records this from the resume's paragraph (`ResumeChange.StartsSentence`), and a change stored without it is read as standing inside a sentence. A change of "Fabrikam" to "Microsoft" in the middle of a line names an employer.

**Cover letters and recruiter e-mails** (`LetterEvidence`). Sentence by sentence, against the facts sent to the model (at most as many as the prompt holds), the candidate's name and the profile's current role, with the job and its employer named as above. A sentence that states more is left out, and a note names it, with the advice to add and verify the fact and draft again. The greeting and the line of the sign-off ("Kind regards,") are not checked; a greeting is the greeting word with at most a title and five words without a digit after it ("Dear Ms. Smith,", "Dear Hiring Manager at Contoso,"), so "Hi Jane, senior engineer here with 12 years at Google!" is checked like any other line. The lines under the sign-off are checked, each as a whole, as a title there would be a claim. A subject may name the job and its employer; one that states more is replaced by a plain one ("Application: Backend Engineer"). When no sentence is left, there is no letter, and the reason quotes the draft.

**Markers.** The resume text of an import is put between its markers with the rule of the LinkedIn review: every line break becomes a plain one, and three or more `#` anywhere become two (`PromptText`).

### 17.4 The estimate

**Terms** (`AtsKeywordMap`). The required skills that the job's analysis read in the posting, then the nice-to-have ones that are not also required. A term's variants follow fixed rules: any case and a plural "s" (`RoleMatcher`); its inner punctuation as a space or left out ("CI/CD": "CI CD", "CICD"; a leading mark stays, so ".NET" is not "NET"); and a table of 26 groups of names that mean the same ("JS" and "JavaScript", "K8s" and "Kubernetes"). A posting that writes two names of one group has one term. A related technology is never a variant: "ASP.NET" does not stand for "ASP.NET Core". Names that are also words of the language ("REST", "Go", "Spark", "Swift", "Rust", "ML" and 12 more) count only as written, so "the rest of the team" is not "REST". The longest form is looked for first and what it covers is set aside, so "REST" inside "REST API" is not counted twice.

**Coverage and the estimate** (`AtsEstimator`, rules version `ats-estimate-1`). The coverage of required and of preferred terms is shown apart, with one estimate of 75% required and 25% preferred (Q1): the one share alone when the posting names one kind, and none when it names neither. A term counts once however often it stands; one that stands six times or more is flagged, with the note that repeating a term raises nothing. Each term shows the forms the resume writes it in, the headings it stands under and the verified facts that state it. A missing term that no verified fact states is marked **Do not add unless true**; a missing term that a verified fact states says so, and that the user may say it in their own words.

**Structure checks.** Each says what it reads, and none claims to know how an employer's system works.

| Check | Reads | Outcome |
|---|---|---|
| Section headings | The sections a resume usually has in the job's country | Warning naming the sections without a heading |
| Dates | Dates of a month and a year: "March 2021", "03/2021", "03.2021", "2021-03" | Warning when they are written more than one way; the country's usual way is mentioned, not required |
| E-mail address, telephone number | The text, and the page headers and footers; a number has 9 to 15 digits, so "2019 - 2021" is not one | Warning when missing, or only in a header or footer |
| Tables, text boxes, columns | The structure of a Word document, read with the file opened read-only; a text box Word stores twice (a drawing and its fallback) counts once | Warning for each; for a PDF a single note that the layout was not checked |
| File type | The extension | Word: fine; PDF: a note that it should have selectable text; anything else: a warning |
| Repeated terms | How often each term stands | A note from six times |

**What it reads and writes.** It reads the master on this computer, or the master with a version's accepted changes applied in memory; a tailored copy is always a Word document, so its file type is checked as one. Nothing is written and nothing is sent anywhere. It needs an analyzed job and a readable master; otherwise it says which is missing.

### 17.5 Country guidance

**The table** (`CountryProfiles`). The notes describe and do not prescribe. Germany: "A photo, date of birth and nationality are common on a German CV; each is your choice." India no longer expects a "Personal Details" section. Where employers often ask about the right to work (Canada, the United Kingdom, Ireland, the Netherlands, Australia, New Zealand, the United Arab Emirates, Singapore): "Nothing about it is added to your resume; say it in your own words if you choose to." The four optional details each say whether they are usual in the country: "Common in Germany, and still your choice", or "Usually left out in the United States".

**The user's choice.** Settings, under the job search preferences, has a box for each detail; none is chosen until the user chooses (`resumePersonalDetails`). The country check of a resume (`CountryResumeAdvisor`) reports a date of birth, a nationality or citizenship, or a marital status that the resume states, only when the user has not chosen that detail, and it adds nothing. Wording about the right to work comes only from the user's verified facts: the claim check treats it as a claim (section 17.3).

**Configuration** (`CountryGuidance:Countries:{country}`, Q4). A country is named by its code or its name, as elsewhere in the app ("UK" is the United Kingdom). For each: the document's name, the most pages (1 to 10), the spelling (US or UK), the date format (`MM/yyyy` or `MMM yyyy`), the sections, the notes, and whether each optional detail is common. A value left out or not valid keeps the built-in one. The start-up log names the countries changed, and warns about a name that is not a country with conventions here, which changes nothing. The country card of the job page, the estimate, the country check, the spelling of proposed changes and the conventions a letter is drafted in all read the configured conventions.

### 17.6 API

| Endpoint | Change |
|---|---|
| `POST /api/resumes/{id}/changes/{changeId}/decision` | New. `status` is `ACCEPTED`, `REJECTED` or `PROPOSED`; 200 with the version. 404 for no such version or change; 400 for another status; 409 "Change not accepted" when its evidence is not verified now or it states more; 409 once the resume is written. |
| `GET /api/resumes/{id}/review` | New. The paragraphs of the master and of the copy, the outcome of each change, the estimate before and after, or why there is none. 404; 409 "No review" when the master cannot be read. |
| `GET /api/jobs/{id}/ats-estimate?resumeVersionId=` | New. The estimate of the master, or of a version of this job. 404 for no such job, or a version of another job; 409 "No estimate" when the job is not analyzed or the master cannot be read. |
| `POST /api/resumes/{id}/request-approval` | 409 "Approval not requested" while no change is accepted, when an accepted change states more than its facts, or when a decision changed the accepted changes while approval was being asked for (the approval just made is withdrawn). The approval covers the accepted changes only. |
| `GET /api/resumes`, `GET /api/resumes/{id}` | Each change adds `id`, `decision`, `decidedAt` and `startsSentence`. |
| `POST /api/jobs/{id}/prepare` | No longer asks for approval: `resumeApproval` is null, and the changes are `PROPOSED`. A client that read the approval from here finds it on the version once the user asks for it. |
| `POST /api/jobs/{id}/recruiter-email` | The response adds `notes`: what was left out of the draft, and why. |
| `GET /api/jobs/{id}/country-profile` | Reads the configured conventions, and adds `optionalDetails`. |
| `GET` and `PUT /api/settings/job-search-preferences` | `resumePersonalDetails`. Left out of a `PUT`, the saved choice stays; an unknown detail is a validation problem. |

The API has 116 endpoints (113 before).

### 17.7 Stored data and compatibility

| File | This version reading an earlier file | An earlier build reading this version's file |
|---|---|---|
| `resumes.json` | Loads unchanged: ids are worked out when it is read and changes without a decision count as accepted, so payloads and the hashes of approvals are unchanged (`Domain.Tests · ResumeChangeDecisionTests`). A change without `startsSentence` is checked as text inside a sentence. | Passes over `id`, `decision`, `decidedAt` and `startsSentence`, and so counts a rejected or undecided change as part of the version: an approval it asks for would cover it, and the copy would have it. An approval this version asked for while a change was not accepted does not match there and is refused. `docs/json-storage.md` warns before going back. |
| `job-search-preferences.json` | Without `resumePersonalDetails`, no detail is chosen. | Passes over it; if it saves the preferences, it drops it. |
| `approvals.json` | No change of format. | — |
| `audit.json` | New event names: `RESUME_CHANGE_ACCEPTED`, `RESUME_CHANGE_REJECTED`, `RESUME_CHANGE_REOPENED`. | Events are text; an earlier build lists them. |
| `appsettings.json` | `CountryGuidance:Countries` is new and optional. | Not read. |

No new data file: the estimate and the side-by-side view are worked out each time they are asked for.

### 17.8 Behaviour a user will notice

- "Prepare application" proposes resume changes and stops there. On the job page, under **Resume & emails**, each change is accepted or rejected (**Accept**, **Reject**, **Undo**, and **Accept the N undecided** for the rest), and **Ask for approval** asks for the accepted ones. Before, it asked for approval of every change at once. A change stored before decisions existed says that it counts as accepted.
- A change whose fact is no longer verified, or that states more than its facts, cannot be accepted; the page says why.
- Changing a decision after asking for approval withdraws that approval, and the page says so.
- The Approvals page lists the changes an approval covers.
- **Compare with master** shows the master and the copy side by side, with the estimate before and after.
- The analysis tab of a job shows the keyword estimate of the master, labelled as an estimate, with **Do not add unless true** beside the missing terms that no verified fact states.
- Fewer resume changes may be proposed: one that states what its facts do not is left out, and the note says what it stated.
- A cover letter or recruiter e-mail may be shorter than the model wrote it, with a note naming the sentences left out.
- The country card lists the optional personal details and what is usual; Settings has a box for each. No advice to add a photo, a date of birth or nationality remains.

### 17.9 Verification

An independent code review read the whole phase, the smoke test and a browser run used the built app, and a list of deliberate defects was run before and after the review. Verified on 30 November 2026.

**The review.** The reviewer read every change and ran the claim checks against the built assemblies. It found no way around the approval: the payload, the preview, the template check and the country check all use the accepted changes, execution works the hash out again, and a version stored before decisions keeps its payload, so its approvals stay valid. It reported four findings. Each was fixed with tests.

| # | Severity | Finding | Fix | Tests |
|---|---|---|---|---|
| R1 | High | The rule that sets aside a mention of the job applied for ("the … role at …") matched anywhere, so a text that said the user held that job passed. "Held the Backend Engineer position at Contoso, building payment services in C#", citing only C#, could be accepted, approved and written; a letter kept "I have worked in a Backend Engineer role at Fabrikam…". Letters also counted the employer as evidence everywhere ("I previously worked at Contoso GmbH…" was kept). In the LinkedIn review, which uses the same check, "I currently work in a Solutions Architect role" became a statement again. | The job is set aside only after words of looking or applying, as the employer's posting, or after words about the job; never after other words, among them the words of holding a job. The employer is no longer evidence for a letter: it may be named beside the role or as the one to join (section 17.3). | `Application.Tests · ClaimEvidenceTests.TheJobAText_IsWrittenFor_IsAClaim_WhereTheTextSaysTheUserHeldIt` (3 cases), `TheEmployerOfTheJob_IsAClaim_WhereTheTextSaysTheUserWorkedThere` (3), `ARoleTheUserLooksFor_IsAClaim_WhereTheDraftSaysTheyHoldIt`, five new cases of `TheJobAText_IsWrittenFor_MayBeNamedAsThatJob_WithItsEmployer`, `LetterEvidenceTests.TheEmployer_MayBeNamedAsTheOneToJoin_NotAsOneTheCandidateWorkedFor`, `ResumeEvidenceCheckTests.AChange_ThatSaysTheUserHeldTheJob_IsRefused_HoweverItNamesIt`, `Agents.Tests · EvidenceGuardTests.ALetter_NamesTheEmployerAsTheOneToJoin_NotAsOneTheCandidateWorkedFor` |
| R2 | Medium | The first word of a change's new text counted as the start of a sentence, so a name there was never a claim: "Fabrikam" changed to "Microsoft" in the middle of a line, citing only C#, passed every check. | The tool records whether the replaced text begins a sentence (`ResumeChange.StartsSentence`), the later checks read it, and a change stored without it is read as standing inside a sentence. | `ResumeEvidenceCheckTests.ACapitalAtTheStartOfAChange_SaysNothingByItself_OnlyWhereTheTextItReplacesBeginsASentence`, `EvidenceGuardTests.ANameAtTheStartOfAChange_IsAClaim_UnlessTheTextItReplacesBeginsASentence` |
| R3 | Medium | The greeting took the whole first line, up to 80 characters without a full stop, so "Hi Jane, Senior Backend Engineer here with 12 years at Google!" was kept without a check. | A greeting is the greeting word, at most a title and five words without a digit, and its closing mark. | `LetterEvidenceTests.AFirstLineThatGreetsAndGoesOn_IsCheckedLikeAnyOther_WithOrWithoutAFullStop` (3), `AGreeting_IsKeptAsWritten` (5) |
| R4 | Low | Asking for approval read the version, did slow work and saved what it had read. A decision made meanwhile in another window was undone, so an approval could cover a change the user had just rejected; two decisions at once could also undo each other. | Both save onto the version as it is stored now (`IRepository.UpdateAsync`). When the accepted changes changed while approval was being asked for, the new approval is withdrawn and the request answers 409. | `Application.Tests · ResumeServiceTests` (4) |

**Found while writing this record.**

| # | Finding | Fix |
|---|---|---|
| W1 | The cover letter tool read the built-in country table, not the configured one, so a configured spelling did not reach letters. | It reads the configured conventions (`EvidenceGuardTests.ALetter_FollowsTheCountryConventionsInUse_WithWhatConfigurationChanges`). |
| W2 | Configuration named a country by its exact code only: `UK` or `Germany` changed nothing, without a word. The start-up log that the code was written for was never written. | A country is named as anywhere else in the app ("UK" is the United Kingdom), and the start-up log names the countries changed and warns about a name that is none of them (`CountryGuidanceTests.ACountry_IsNamedAsAnywhereElseInTheApp_AndWhatIsNoCountryWithConventionsChangesNothing`). |

**Found in the smoke test and the browser run.**

| # | Finding | Fix |
|---|---|---|
| B1 | After the fix of R1 the offline provider's letter lost its greeting, "Dear Hiring Team at Demo Software GmbH,": with the employer no longer evidence, a greeting of six words was checked as a sentence. | In a greeting the job and its employer count as one word each (`AGreeting_IsKeptAsWritten`). |
| B2 | At 390 pixels the job page was wider than the screen, so the side-by-side view and the estimate were cut at the right. The row of tabs, 486 pixels of labels, set the width of the page's one column, which predates Phase 4; the new **Compare with master** button made the title of the resume card 463 pixels wide too. | On the job page the column is never wider than the screen (the tabs scroll by themselves), and the title of the resume card wraps. Checked in the browser. |

Seen, and left as they are because they predate the phase: PrimeNG 22 shows an "Invalid PrimeUI License" banner on every page, from a closed shadow root, because no PrimeUI licence key is configured (`providePrimeNG({ license })`, since the PrimeNG migration `1af0f93`); and nothing moves an application to `APPROVED` when its approval is given, which section 18 takes up (Q1).

**Deliberate defects.** A list of changes to the production code, each put into a copy of the code on its own, with the tests that should notice run after it. On the first run the list held 62 changes, and 60 made a test fail. One did not compile and was corrected (S4: an empty statement after an `if` without braces). One was not noticed: `RoleMatcher.Occurrences` without its rule against overlaps (A14), because no case had a phrase that overlaps itself; the case "peer to peer" in "peer to peer to peer" was added. After the review the list held 79 entries: 17 were added for the fixes, and five were rewritten for code that moved. The 59 entries of the changed code were run again. 57 made a test fail at once, and one (T11) did after its replacement was corrected to compile. The one that was not noticed, the early refusal of a decision on a written resume (S5), had become a second line of defence behind the check added for R4; a test now shows that it gives the right reason when the evidence is withdrawn as well, and the entry makes that test fail. The other 20 entries made a test fail on the first run, and their code did not change afterwards.

**Results.** The build, the tests, the smoke test and the design detector ran on the final working tree.

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **2,930 passed**, 0 failed, 0 skipped (2,784 after Phase 3). Domain 367, Application 2,023, Agents 110, Integration 178, Logging 49, Api 171, Worker 32. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **2,930 passed**. |
| `npm test -- --watch=false` | **254 passed** in 25 spec files (232 in 22 after Phase 3). |
| `npm run build` | Passed. Initial bundle 789.86 kB, 182.38 kB transferred (789.86 kB after Phase 3): the new views are in the job page's chunk, which is loaded with the page. |
| `scripts/smoke-test.ps1` against an empty data directory, `DEMO` mode, offline provider | Passed: it ends with "smoke test passed", which it prints only when every check held. "Prepare application" asks for no approval; asking before a change is accepted is refused (409); after the change is accepted, approval is asked for, given and executed once. |
| Run in a browser | The app's built-in browser, 818 pixels wide, and a frame of 390 pixels: the country card with the personal details; the estimate, with **Do not add unless true** beside the missing term; accepting a change, asking for approval, and **Undo**, which withdrew the approval; **Compare with master** before and after accepting; the personal details in Settings. After B2 nothing ran over the width of the page. |
| Design detector (`impeccable`) | No findings in the changed components. |

Not run against a live service: an AI provider proposing changes or drafting letters, Word or LibreOffice converting a tailored copy to PDF, and a resume written in `LIVE` mode. These rest on the automated tests and the golden documents.

### 17.10 Tests changed or removed, with the reason

No test was removed, and no assertion was weakened. One Vitest test was renamed (below). Phase 4 adds 146 .NET tests and 22 Vitest tests.

| Test | Change | Reason |
|---|---|---|
| `Agents.Tests · EvidenceGuardTests`, one case | The new text of a change that cites only "Azure" is "C#, Azure (in production)" instead of "C#, Azure (in production since 2019)". | The case checks that a change citing a verified fact is kept. "2019" is a number that the fact does not state, so the claim check now leaves the change out; the case keeps its purpose with a text that states only what its fact states. |
| `Domain.Tests · ResumeTemplateChoiceTests`, `Application.Tests · ExecuteApprovedActionCommandTests` (the helper `ProposedResumeAsync`) | The version accepts its change (`WithDecision("c1", ACCEPTED)`). | Only accepted changes are in the payload and written (4.3); a proposed change is undecided. |
| `Application.Tests · ResumeAnalysisServiceTests`, the marker case | Expects "## END_RESUME_TEXT" where it expected "# END_RESUME_TEXT". | The import uses `PromptText`, which turns three or more `#` into two, as the LinkedIn review does (4.2). The marker is still not written. |
| `Application.Tests · LetterEvidenceTests`, its evidence | The employer's name is no longer among the evidence the cases pass. | It mirrors what the cover letter tool sends, and since the review the employer is not evidence (section 17.9, R1). Every case keeps its assertion. |
| `Api.Tests · ApprovalFirstWorkflowTests`, `GeneratedContentEvidenceApiTests` (the flows through "Prepare application") | They accept the changes and ask for approval themselves, where they read the approval from the result of "Prepare application". One flow no longer takes the application back from awaiting approval by hand. | "Prepare application" no longer asks for approval (4.3). |
| Vitest `prepared-result.spec.ts` | "names what was prepared and points to the approval" is renamed "…, as an earlier API asked for one at once"; its assertion is unchanged. | It now describes the answer of an earlier API; a new case covers the answer without an approval. |
| Vitest `job-search-preferences.component.spec.ts` | The list of fields the form sends adds `resumePersonalDetails`. | The form sends the user's choice of details (4.5). |
| `scripts/smoke-test.ps1` | Accepts each proposed change, then asks for approval, and expects `AWAITING_APPROVAL`. | As above. |

### 17.11 Decisions, and where the build differs from section 16

| Item | As built |
|---|---|
| Q1 The estimate | Both coverages apart, and one estimate of 75% and 25%, labelled as an estimate, as recommended. |
| Q2 Text of the replaced paragraph | May stay; nothing may be added, as recommended. |
| Q3 Approval | One for the accepted set; a decision that changes the set withdraws it, as recommended. |
| Q4 Country guidance | Customs in configuration, the user's choice in the settings, as recommended. |
| Q5 PDF | No new library, as recommended. Nothing new was built for PDF; the estimate does not check the layout of a PDF and says so. |
| Q6 / D2 branch | Not decided. `Arvind/external-templates` is not merged. |
| A change that states more | Section 16.2 proposed to show it as a question, as the LinkedIn review does. A resume change is text to be written into the copy, not a suggestion to copy by hand, so it is left out, and the run's note names what it stated, as for a change without evidence. |
| Asking for approval | Section 16.2 kept "Prepare application" asking for approval. With a decision on each change, an approval asked for before the user decides would cover changes the user had not seen, so the user asks for it. |
| Before and after | Section 16.2 proposed to extend `ResumeService.PreviewAsync`. The side-by-side view is a new endpoint that works in memory (`TailoredText`), so it writes no temporary copy; the preview is as it was. |
| Approvals page | Section 16.2 proposed a list of the changes on the Approvals page. The approval's summary lists them, and the page shows the summary, so the page did not change. |
| Markers | Section 15.10 named the job posting (`Tools.Data`) as open too. It was not: `Data` already turned every run of three or more `#` into one, inside a line as well. Only the import changed. |

### 17.12 Open risks

| Risk | Detail |
|---|---|
| The claim check reads words | It cannot tell what a sentence means. A claim made of ordinary words ("led the migration") passes when the change cites a fact, so the facts a change cites are shown beside it and the user decides. A name as the first word of a sentence is not a claim by its capital alone ("Stripe was a client."); in a resume change this holds only where the replaced text begins a sentence. It is strict the other way: a harmless capitalised word it does not know makes a change a claim, and a sentence that names the employer in another way than the ones it knows ("I admire Contoso's work") is left out of a letter. |
| The estimate is not an applicant tracking system | It counts the posting's skills as the analysis read them, by fixed rules, and says nothing about how any employer's system reads or ranks a resume. A term the analysis missed is not counted, and a synonym outside the table is not found. Headings are recognised by style or by short lines that name a section. |
| Formatting across runs | When a change replaces text that spans runs of different formatting, the new text takes the formatting of the first run (the golden case "summary across runs" pins this). A word in italics in the middle of a replaced text loses its italics. |
| Going back to an earlier build | It counts rejected changes as part of a version (section 17.7). |
| Letters | A greeting of at most five words after the greeting word is not checked ("Hello Jane I led engineers" would pass as one), and a letter's claims are checked against the facts sent, not against everything verified. |
| Contrast of the status chips | The shared chip colours for success and warning are about 3.8:1 and 3.3:1 for small text, under the 4.5:1 of WCAG AA. They predate Phase 4 and were not changed. |

## 18. Phase 5: file-level plan

The proposal, for review before any of it is written. Phase 5 is the plan's "pipeline, communication and interview readiness" (plan sections 4.7 and 6). Its acceptance rule: all state transitions are valid and audited, and no e-mail or other external action bypasses approval. It builds on the state machine of applications (`JobApplication`), the e-mail drafts and their approvals (`EmailDraftService`, `ExecuteApprovedActionCommand`), the follow-up reminders (`JobApplication.ScheduleFollowUp`, `FollowUpDraftService`) and the claim check (`ClaimEvidence`, section 17.3).

### 18.1 What exists, and what is missing

| Plan item | Today | Missing |
|---|---|---|
| Board over the state machine | `JobApplication` has 16 statuses and a table of allowed moves (`Allowed`); `TransitionTo` refuses any other move, and `ApplicationService.TransitionAsync` audits each move (`APPLICATION_TRANSITION`). `POST /api/applications/{id}/transition` answers 409 for a move the table does not allow. The Applications page is a list of panels whose status selector offers every status but the current one, so most choices end in a 409. `@angular/cdk` is already a dependency. | A board with a column for each stage, where a card can be moved only as the table allows; the table served by the API, so that the page keeps no copy of it. |
| Follow-up proposals | A reminder is a due time and a note on the application (`FollowUpDueAt`, `FollowUpNote`, seven days by default); `GET /api/applications/follow-ups/due` lists those that are due. `FollowUpDraftService` writes a `FOLLOW_UP` draft from a fixed template (the role, the employer, the date applied and the name) when the user asks (`POST /api/applications/{id}/follow-up-email`). A draft can be edited (`PUT /api/emails/{id}`; an edit withdraws a pending approval) and is sent only through an approval (`SEND_EMAIL`, `CREATE_EMAIL_DRAFT`). Nothing notices that a reminder has fallen due; the API host runs no background task. | A draft proposed once for each reminder that falls due, never sent and never put up for approval by the app; shown where the user works. |
| Interview preparation | `InterviewPrepService` builds links to outside resources for the job's skills (`GET /api/jobs/{id}/interview-prep`). The statuses `INTERVIEW`, `TECHNICAL_INTERVIEW` and `HR_INTERVIEW` exist; no interview date is stored. | Questions for the job, from its analysis, each with an outline of an answer made only of the user's verified facts, or marked as a gap; the user's notes; the dates of the interviews. |
| Offer notes | The status `OFFER`. No pay, currency or benefit is stored anywhere. | Notes of an offer as the user enters them, without any comparison with a market. |
| Timeline | The moves of an application (`ApplicationTransition`: from, to, time, reason). Times on the job (`CreatedAt`, `PostedAt`, `LastSeenAt`), its analysis (`AnalyzedAt`) and match (`MatchedAt`), resume versions and their decisions (`DecidedAt`), approvals (`RequestedAt`, `DecidedAt`, `ConsumedAt`), e-mail drafts and receipts (`ExecutedAt`). Audit events are listed for the whole app only (`GET /api/audit-logs`). | One timeline for an application, put together from these records. |
| Recruiter replies | The status `RECRUITER_REPLIED`; Gmail can be read (`/api/gmail/messages`) but nothing links a message to an application. | See Q6. |

### 18.2 Design

**The state machine stays the only rule.** The board shows every application in the column of its stage; a card can be dropped only on a status that `JobApplication.Allowed` allows from its own, and every move goes through `ApplicationService.TransitionAsync`, so it is checked and audited as today. Asking for approval moves an application to `AWAITING_APPROVAL` already, but nothing moves it to `APPROVED` when the approval is given: today the user does that by hand. Phase 5 moves it there when the user approves its resume changes, as one more audited move, and the board then offers neither status by hand (Q1). A keyboard user moves a card with a menu that lists the same allowed moves. A refused move (409) puts the card back and says why.

| Stage | Statuses |
|---|---|
| Found | `DISCOVERED`, `MATCHED`, `SHORTLISTED` |
| Preparing | `RESUME_PREPARED`, `AWAITING_APPROVAL`, `APPROVED` |
| Applied | `APPLIED`, `RECRUITER_CONTACTED`, `RECRUITER_REPLIED` |
| Interviewing | `INTERVIEW`, `TECHNICAL_INTERVIEW`, `HR_INTERVIEW` |
| Offer | `OFFER` |
| Closed | `REJECTED`, `WITHDRAWN`, `CLOSED` |

**A due reminder proposes a draft, and does nothing else.** A background task of the API host (Q2) looks for reminders that are due, hourly and at start-up, by the app's clock (`TimeProvider`). For each it writes one `FOLLOW_UP` draft with today's template, unless a draft was already proposed for that due time, and audits `FOLLOW_UP_PROPOSED`. It never asks for approval and never sends; the user edits the draft and asks for approval as today. Moving the reminder to a new time allows one new proposal.

**Interview questions rest on the posting, answers on verified facts.** The questions come from the job's analysis by fixed rules: a technical question for each required skill, a question about experience for each responsibility, and one about the seniority asked for, at most twelve. The outline of an answer lists the verified facts that name the skill or the words of the responsibility, each cited by name; a question that no verified fact supports is marked as a gap, with nothing suggested. With the user's consent the AI provider may word an outline, under the claim check of Phase 3 and 4: an outline that states more than the facts it cites is dropped (Q4). The user's notes on each question and the dates of the interviews are kept.

**Offer notes are what the user enters.** Base pay, currency (an ISO 4217 code), pay period, bonus and equity as text, location, work mode, start date, deadline to answer, benefits and notes. Nothing is converted, estimated or compared with a market; two offers in different currencies are shown side by side in their own currencies (Q5). Audit events say that an offer note was saved or deleted, without amounts.

**The timeline is derived.** It is put together on request from the records that exist, each entry naming the record it comes from, in time order: found, analyzed, matched, resume proposed, changes decided, approval asked for, given and used, documents written, e-mails drafted and sent, moves of the application, reminders, interviews and the offer note. Nothing is stored for it, and nothing is shown that no record holds.

### 18.3 Steps and files

Five steps, each with its tests and documentation, in this order.

**5.1 The board**

| Layer | Files |
|---|---|
| Domain | `Entities/JobApplication.cs`: `NextStatuses(status)`, from the existing table; a new `Entities/ApplicationStage.cs` with the stages above. |
| Application | `Features/ApprovalService.cs`: approving the resume changes of a job moves its application to `APPROVED` through `ApplicationService.TryAdvanceAsync`, audited (Q1). |
| API | `Endpoints/ApplicationEndpoints.cs`: `GET /api/applications/transitions`, the table of allowed moves and the stages (a separate endpoint, because the application record is also the stored record, and a computed property on it would be written into `applications.json`). |
| Web | New `features/applications/application-board.component.ts`: columns, cards (role, employer, status, follow-up due, offer noted), drag and drop with `@angular/cdk/drag-drop`, a menu of allowed moves for the keyboard, a narrow-screen layout of one column at a time. `applications.component.ts`: a switch between the list and the board; its status selector offers only the allowed moves. |
| Tests | Domain: `NextStatuses` is the table, and each status is in exactly one stage. Application: approving resume changes moves the application to `APPROVED`, and rejecting the approval does not. Api: the endpoint; a move the table refuses is 409 and writes no audit event; an allowed move is audited. Vitest: only allowed columns accept a card; the keyboard menu; a 409 puts the card back. |

**5.2 Follow-up proposals**

| Layer | Files |
|---|---|
| Domain | `JobApplication`: `FollowUpProposedFor`, the due time a draft was proposed for (optional, so an earlier `applications.json` loads). |
| Application | New `Features/FollowUpProposalService.cs`: the due reminders, one draft each through `FollowUpDraftService`, audited; no approval, no sending. |
| API | New `FollowUpProposalHostedService.cs` in the API host: hourly and at start-up, by `TimeProvider`; it logs and carries on when a run fails. |
| Web | The board card and the dashboard show a proposed draft, with a link to edit it and ask for approval. |
| Tests | One draft for a due reminder; none a second time for the same due time; one again for a new due time; none for a closed, rejected or withdrawn application; no approval is requested and no e-mail client is called; the hosted service with a fake clock. Api: editing a proposed draft after approval was asked for withdraws the approval, and the old approval cannot be executed. |

**5.3 Offer notes**

| Layer | Files |
|---|---|
| Domain | New `Entities/OfferNote.cs`: the fields above, with limits (amount not negative, currency a known code, texts at most 1,000 characters). |
| Application | New `Features/OfferNoteService.cs`: save and delete, audited without amounts (`OFFER_NOTE_SAVED`, `OFFER_NOTE_DELETED`). Saving does not move the application; the user moves it to `OFFER` on the board. |
| Infrastructure | `offers.json`, a JSON store like the others, in the export list (`DataPortabilityService`). |
| API | `GET`, `PUT` and `DELETE /api/applications/{id}/offer`; validation problems as 400. |
| Web | A form on the application and the board card; offers side by side in their own currencies. |
| Tests | Validation; audit without amounts; export and import; Vitest for the form. |

**5.4 Interview preparation**

| Layer | Files |
|---|---|
| Domain | New `Entities/InterviewPlan.cs`: questions (kind, text, what in the posting it rests on, outline points each with the facts it cites, gap, the user's notes) and interviews (kind, date and time, notes). |
| Application | New `Features/InterviewPlanService.cs`: questions by fixed rules (rules version), outlines from verified facts, a gap where none supports a question; AI wording only with consent and under `ClaimEvidence`. Building again keeps the user's notes and drops the points of a fact that is no longer verified. `InterviewPrepService` stays, and its links are shown beside the plan. |
| Infrastructure | `interview-plans.json`, in the export list. |
| API | `GET` and `POST /api/jobs/{id}/interview-plan` (`POST` builds it, or builds it again); `PUT .../questions/{questionId}/notes`; `POST`, `PUT` and `DELETE .../interviews`. |
| Web | An **Interview** tab on the job page: questions, outlines with their facts, gaps, notes, the dates of the interviews. |
| Tests | Questions from an analysis; every outline point cites a verified fact and states nothing more; gaps; a withdrawn fact leaves the outline when it is built again; an AI outline that states more is dropped; notes kept; export. |

**5.5 Timeline**

| Layer | Files |
|---|---|
| Application | New `Features/ApplicationTimelineService.cs`: the entries of section 18.2 from the job, its resume versions, approvals, drafts, receipts, the application's moves and reminders, interviews and the offer note. |
| API | `GET /api/applications/{id}/timeline`. |
| Web | The **History** tab of the job page and the application panel show the timeline instead of the moves alone. |
| Tests | Time order; each entry names its record; an application of an earlier build, with moves only, shows them; nothing of another job appears. |

### 18.4 Decisions needed before Phase 5

| # | Question | Recommendation |
|---|---|---|
| Q1 | Who moves an application to `AWAITING_APPROVAL` and `APPROVED`? Asking for approval sets the first; nothing sets the second, and the API lets the user set both by hand, although no approval need stand behind them. | The app sets both: `APPROVED` when the user approves the resume changes, audited as any move. The board offers neither by hand; the API keeps accepting what its table allows, so nothing that works today breaks. The other choice, refusing those moves in the API, is safer and breaks scripts that make them. |
| Q2 | How is a due reminder noticed? | A background task in the API host, which only writes drafts. It would be the host's first background task. The other choice is a button "Draft the due follow-ups" on the board. |
| Q3 | The text of a follow-up | Today's fixed template, which states only the role, the employer, the date applied and the name. An AI draft can come later, under the check of letters (section 17.3). |
| Q4 | Interview outlines: fixed rules only, or AI wording too? | Rules first; AI wording only when the user asks for it, never with the offline provider, and under the claim check, as the LinkedIn review does. |
| Q5 | Offer notes: the fields, and conversion between currencies | The fields of section 18.2. No conversion and no market figures, as the plan forbids unverified salary claims. |
| Q6 | Recruiter replies in the timeline | The app does not read the inbox for them. The timeline shows the move to `RECRUITER_REPLIED` and the e-mails sent through the app; linking a Gmail message by hand can come later. |
| Q7 | New data files, or new properties on `applications.json`? | New files for offers and interview plans (part of a backup, and kept when an earlier build saves an application); `applications.json` gains only `FollowUpProposedFor`. |
| Q8 / D2 | The branch `Arvind/external-templates` | Still not merged. Phase 5 does not change the resume template pages. |

The phase adds endpoints and two data files, and changes no existing response.

## 19. Phase 5: as built

Built as the five steps of section 18.3, each with its tests. An independent code review read the whole phase, the app ran in a browser, and a list of deliberate defects was run (section 19.7). **Committed** on 1 December 2026 on the branch `arvind-tatpudi-global-career-agent`, on top of the Phase 4 commits, as two commits: `c47d285`, the code with its tests and the user documentation, then the commit that holds this record. As in Phase 4, the steps share files (`JobApplication`, the Applications page, `JobService`), so the phase is not one commit per step. `c47d285` was checked out on its own into an empty folder, restored, built and tested there: it builds with the two warnings of the baseline only, and all 3,000 .NET tests, all 284 Vitest tests and the Angular build pass. The record commit changes only documentation. Not pushed: the computer's credential helper gives no GitHub login. The decisions of section 18.4 were not answered before the build; it follows the recommendation of each, and section 19.9 says where it differs.

The acceptance rule of the phase holds as follows. Every move of an application, by the user or by the app, goes through the table of allowed moves (`JobApplication.Allowed`) and is audited (`APPLICATION_TRANSITION`); the board and the list offer only the moves the table allows, and the API refuses any other with 409 and writes no audit event. No e-mail leaves without an approval: a reminder that falls due only writes a local draft. It asks for no approval and calls no e-mail client, and the draft is sent only through the approval and execution of any draft. Nothing new calls an outside service except the optional AI wording of interview outlines, which the user asks for at each build, which is never sent to the offline provider, and whose every point passes the claim check.

### 19.1 What each step does

| Step | What it does | Main files |
|---|---|---|
| 5.1 The board | The Applications page has three views, remembered in the browser: **Board** (the default once there are applications), **List** and **Offers**. The board has a column for each stage of section 18.2; a card moves by drag and drop or with its **Move** button, and only as the table allows, which the API serves. The list's status selector offers the same moves. The app moves the application with the approval of its resume changes (section 19.2). | `Domain/Entities/JobApplication.cs` (`NextStatuses`, `UsesResume`), `ApplicationStage.cs`, `Application/Features/ApprovalService.cs`, `ResumeService.cs`, `ExecuteApprovedActionCommand.cs`, `Api/Endpoints/ApplicationEndpoints.cs`, `Web/.../applications/application-board.component.ts`, `applications.component.ts`, `status-label.ts` |
| 5.2 Follow-up proposals | A task of the API host, at start-up and then every hour, writes one `FOLLOW_UP` draft from the fixed template for each reminder that has fallen due, once for each due time, and audits `FOLLOW_UP_PROPOSED`. The Dashboard, the board card and the application's details say that a draft is ready and link to it. | `Domain/Entities/JobApplication.cs` (`FollowUpProposedFor`), `Application/Features/FollowUpProposalService.cs`, `FollowUpDraftService.cs`, `Api/FollowUpProposalHostedService.cs`, `Api/appsettings.json` (`FollowUps`), `Web/.../applications/follow-up.ts`, `dashboard/dashboard.component.ts` |
| 5.3 Offer notes | The terms of an offer as the user enters them, checked against a few rules and audited without amounts; the **Offers** view shows them side by side, each in its own currency and period. Deleting the job deletes its offer notes. | `Domain/Entities/OfferNote.cs`, `Application/Features/OfferNoteService.cs`, `JobService.cs`, `Infrastructure/DependencyInjection.cs`, `DataPortabilityService.cs`, `Web/.../applications/offer-notes.component.ts`, `offer-comparison.component.ts`, `offer-format.ts` |
| 5.4 Interview preparation | Questions from the job's analysis by fixed rules, each with an outline made only of verified facts or marked as a gap, the user's notes and the interviews, on the **Interview prep** page above the outside resources. | `Domain/Entities/InterviewPlan.cs`, `Application/Features/InterviewPlanService.cs`, `Api/Endpoints/JobEndpoints.cs`, `Web/.../interview-prep/interview-plan.component.ts`, `interview-prep.component.ts` |
| 5.5 Timeline | The history of an application put together on request from the records that exist; shown in the application's details and on the job page's **History** tab. | `Application/Features/ApplicationTimelineService.cs`, `Api/Endpoints/ApplicationEndpoints.cs`, `Web/.../applications/application-timeline.component.ts`, `jobs/job-detail.component.ts` |

### 19.2 The board and the moves the app makes

**The table is the rule.** `GET /api/applications/transitions` serves the moves allowed from each status, the six stages and the statuses the app also sets by itself, each with a sentence that says when; the board keeps no copy of the table. A column takes a card only when the card's status may move to one of the column's statuses; while a card is dragged, the columns that cannot take it fade. When several statuses of a column are allowed (Rejected and Withdrawn under Closed), the card asks which one. The **Move** button lists the same moves for the keyboard; **Escape** closes the list, and the keyboard goes back to the card once the move is saved. The move is shown at once and taken back, with the reason, when the API refuses it. On a narrow screen the columns stand one under the other.

**The app moves the application with the approval of its resume changes (Q1).** Asking for approval moves it to `AWAITING_APPROVAL`, as before. Approving the changes moves it on to `APPROVED`, and rejecting them back to `RESUME_PREPARED` (`ApprovalService.MoveApplicationAsync`); an approval decided after it expired moves nothing. Carrying the changes out leaves the application at `APPROVED`, and moves on one still awaiting an approval given before this phase; before this phase it went back to `RESUME_PREPARED` in `LIVE`, from where it could not be marked applied. Changing a decision or the template, or preparing the job again, takes an approved application back to `RESUME_PREPARED`, since the approval no longer covers what would be written; for this the table gained one move, `APPROVED` → `RESUME_PREPARED`. Each of these moves happens only to the application that goes ahead with that resume version (`JobApplication.UsesResume`: it has no version yet, or this one), and each is checked and audited as a move by hand is. The user may still set `AWAITING_APPROVAL` and `APPROVED` by hand, for an application made outside the app; the board and the list say that this records no approval, and no action is enabled by it, since every action checks its own approval.

### 19.3 Follow-ups, offer notes, interview plans and the timeline

**A due reminder proposes one draft.** `FollowUpProposalService` lists the applications whose reminder is due and has no draft for its due time (`NeedsFollowUpProposal`: not for a closed, rejected or withdrawn application). For each it first claims the reminder on the application as it is stored now (`IRepository.UpdateAsync`), so that two checks at once, or a reminder moved or cleared meanwhile, never give a second draft or a draft for a reminder no longer due. It then composes the draft from the fixed template, which writes nothing; when that fails, the claim is given back and the next check tries again. Once the draft is being written, the claim is kept whatever fails afterwards and the writes are not cancelled halfway, so that a failure never leads to two drafts for one due time; the log says to write it by hand if it is missing. The task runs at start-up and then every `FollowUps:CheckEveryMinutes` (60; a value outside 5 to 1,440 is brought within it, with a warning), and not at all when `FollowUps:ProposeDrafts` is `false`; a value it cannot read counts as off, with a warning. A check that fails is logged, and the next one tries again.

**Offer notes are what the user enters.** Base pay, currency, pay period (`YEAR`, `MONTH`, `DAY` or `HOUR`), bonus, equity, location, work mode (`REMOTE`, `HYBRID` or `ONSITE`), start date, the date to answer by, benefits and notes, tidied (spaces, capitals of codes) and checked: the base pay is not negative, the currency is three capital letters, a base pay has a currency and a period, each text is at most 1,000 characters, and a note says something. Problems come back as 400, field by field. Nothing is converted, estimated or compared. `OFFER_NOTE_SAVED` (`CREATED` or `UPDATED`) names the fields noted and `OFFER_NOTE_DELETED` names nothing; no amount is written into the audit log or the timeline. Saving keeps the time of the first note. Saving moves no application.

**Interview questions rest on the posting, outlines on verified facts (rules version 1).** A question for each required skill (at most six), each responsibility (at most five) and the level the posting asks for, unless the analysis states none. A question's id comes from its kind and what it rests on, so it stays the same from one build to the next. An outline is at most three points, each a verified fact in its own words (a preference supports nothing): for a skill, the facts that name it; for a responsibility, the facts that share a term of the skills vocabulary or two words of substance with it; for the level, the experience facts. A question no fact supports is a gap, and nothing is suggested for it. With the user's consent, and never with the offline provider, the AI provider is sent the questions and at most 60 of the verified facts, between markers that the text cannot write (`PromptText`), and may word the outlines; each point it words must cite facts of its own question and state nothing they do not (`ClaimEvidence`), or it is left out and counted in the plan's note. Each point records what its facts said when it was made (`OutlinePoint.VersionOf`); a point is shown only while each of its facts is verified and still says that, so a fact withdrawn, or reworded and verified again, supports nothing until the next build. Building again keeps the notes (at most 2,000 characters a question) and the interviews (kind, date and time, notes of at most 1,000 characters), and keeps a question the posting no longer leads to while it has notes, marked as no longer in the posting. Each build and each change of notes or interviews is audited (`INTERVIEW_PLAN_BUILT`, `INTERVIEW_NOTES_SAVED`, `INTERVIEW_ADDED`, `INTERVIEW_UPDATED`, `INTERVIEW_DELETED`). Deleting the job deletes its plan.

**The timeline is derived.** `ApplicationTimelineService` reads the job (posted, found, analysed, matched), the job's resume versions and the decisions on their changes, the approvals of the job's versions, e-mails and forms (asked for; given or rejected; expired unanswered at the time it ran out; invalidated, with the reason, at the time of the `APPROVAL_INVALIDATED` audit event, or for one superseded by a new request at the time of that request, and not shown when no record holds the time; carried out, from the receipts), the e-mails drafted, the packages frozen, the forms filled, the moves of the application, its reminder, the questions built, the interviews and the offer note, and sorts them by time. Each entry names the record it comes from. A reminder or interview still to come is marked as upcoming. Nothing is stored for it.

### 19.4 API

| Endpoint | Change |
|---|---|
| `GET /api/applications/transitions` | New. `moves` (each status with the statuses it may move to), `stages` (`key`, `label`, `statuses`) and `setByTheApp` (status and the sentence that says when the app sets it). |
| `GET /api/applications/offers` | New. The offer notes of the applications on file. |
| `GET`, `PUT` and `DELETE /api/applications/{id}/offer` | New. `PUT` takes the fields of section 19.3 and answers 200 with the note, 400 with the problems field by field, 404 for no such application; `DELETE` answers 204 or 404. |
| `GET /api/applications/{id}/timeline` | New. `applicationId`, `jobId` and `entries` (`at`, `kind`, `title`, `detail`, `source`, `sourceId`, `upcoming`) in time order; 404. |
| `GET` and `POST /api/jobs/{id}/interview-plan` | New. `GET` answers 404 while no plan is built; `POST` builds it, or builds it again, with `wordWithAi` (false when left out); 409 "The job was not analysed"; 404. |
| `PUT /api/jobs/{id}/interview-plan/questions/{questionId}/notes` | New. 200 with the plan; 404 for no such plan or question; 400 for notes over 2,000 characters. |
| `POST /api/jobs/{id}/interview-plan/interviews`, `PUT` and `DELETE .../interviews/{interviewId}` | New. 200 with the plan; 400 for an unknown kind or notes over 1,000 characters; 404. |
| `POST /api/approvals/{id}/approve` and `/reject` | For resume changes, the application of the job moves to `APPROVED` or back to `RESUME_PREPARED` (section 19.2). |
| `POST /api/approvals/{id}/execute` | For resume changes, the application stands at `APPROVED` afterwards; it no longer goes back to `RESUME_PREPARED`. |
| `POST /api/resumes/{id}/changes/{changeId}/decision`, `PUT /api/resumes/{id}/template`, `POST /api/jobs/{id}/prepare` | Take an approved application back to `RESUME_PREPARED`, as they did one awaiting approval. |
| `GET /api/applications` and `GET /api/applications/{id}` | Each application adds `followUpProposedFor`. |
| `DELETE /api/jobs/{id}` | Deletes the job's offer notes and interview plan too. |

`GET /api/applications/statuses` stays as it was, although the web app no longer reads it. The API has 128 endpoints (116 before).

### 19.5 Stored data and compatibility

| File | This version reading an earlier file | An earlier build reading this version's file |
|---|---|---|
| `applications.json` | Without `followUpProposedFor`, no draft was proposed: a reminder already due gets one at the first check. | Passes over it; if it saves an application, it drops it, and this version proposes a draft once more for a reminder that is due. |
| `offers.json`, `interview-plans.json` | New, and part of a backup. A plan point written without `factVersions` is not shown until the next build. | Not read. An earlier build that imports a backup holding them skips them and names them as skipped. |
| `audit.json` | New event names: `FOLLOW_UP_PROPOSED`, `OFFER_NOTE_SAVED`, `OFFER_NOTE_DELETED`, `INTERVIEW_PLAN_BUILT`, `INTERVIEW_NOTES_SAVED`, `INTERVIEW_ADDED`, `INTERVIEW_UPDATED`, `INTERVIEW_DELETED`. | Events are text; an earlier build lists them. |
| `approvals.json`, `resumes.json`, `emails.json` | No change of format. | — |
| `appsettings.json` | `FollowUps:ProposeDrafts` (`true`) and `FollowUps:CheckEveryMinutes` (60) are new and optional. | Not read. |

`IntegrationTests · PipelineStoreCompatibilityTests` loads an application without the new property and shows that the earlier shape reads what this version writes, and writes and reads both new files through the stores the API uses.

### 19.6 Behaviour a user will notice

- The Applications page opens on the **Board**. **List** has the details as before, and its status selector offers only the moves that are allowed. **Offers** compares the offers noted.
- Approving resume changes moves the application to **Approved**, and rejecting them back to **Resume prepared**; carrying them out leaves it at **Approved**, from where it can be marked applied. Before, the user moved it to **Approved** by hand, and in `LIVE` carrying the changes out took it back to **Resume prepared**.
- A reminder that falls due gets a follow-up draft on the **Emails** page, once. The Dashboard shows **Review draft** instead of **Draft email** for it, and the board card **Follow-up draft ready**. Nothing is sent until the user approves and executes the draft.
- **Interview prep** shows the questions of the chosen job with their outlines and gaps, notes and interviews, above the outside resources.
- The **History** of an application, in its details and on the job page, lists everything the records hold, in time order.

### 19.7 Verification

An independent code review read the whole phase, the smoke test and a browser run used the built app, and a list of deliberate defects was run after the review. Verified on 30 November 2026.

**The review.** The reviewer read every change and found no way around the approval or the state machine: every move goes through the table and is audited, no new path sends anything, and the follow-up task writes drafts only. It reported six findings. Each was fixed with tests that fail without the fix.

| # | Severity | Finding | Fix | Tests |
|---|---|---|---|---|
| R1 | Medium | An outline point was checked only for whether its facts were verified. Rewording a fact withdraws its verification, but once the user verified the new wording, the point came back in the old words, which no verified fact said any more. | Each point records what each of its facts said when it was made (`factVersions`: a fingerprint of the type, name and value), and is shown only while they still say it. A build drops such points from the questions kept for their notes. | `Application.Tests · InterviewPlanServiceTests.AFactRewordedAndVerifiedAgain_NoLongerSupportsWhatItUsedToSay_AndBuildingAgainUsesItsNewWords`, `Domain.Tests · OutlinePointTests` (3), `IntegrationTests · PipelineStoreCompatibilityTests` |
| R2 | Medium | A failure while writing a proposed draft gave the claim back, also when the draft was already written and only its audit event failed, so the next check wrote a second draft for the same reminder. The proposal's audit event used the request's cancellation, so stopping the app could leave a draft without it. | The draft is composed first, without writing; only a failure there gives the claim back. From the write on, the claim is kept, the writes are not cancelled halfway, and a proposal the audit log cannot record is logged without stopping the others. | `Application.Tests · FollowUpProposalServiceTests.ADraftWrittenWhoseAuditFails_KeepsTheClaim_SoTheNextCheckWritesNoSecondDraft`, `AProposalTheAuditLogCannotRecord_IsStillReturned_AndDoesNotStopTheOthers`, `AStopRequestedWhileTheDraftIsWritten_DoesNotCutTheDraftFromItsAuditRecord` |
| R3 | Medium | In `LIVE`, carrying out the approval of an earlier resume version put that version back on the application and moved the application to `APPROVED`, though the version it went ahead with had no approval. | An application that goes ahead with another version is left as it is; the approved version's document is still written. | `Application.Tests · ExecuteApprovedActionCommandTests.AnApplicationGoingAheadWithANewerResume_StaysWhereItIs_AndKeepsThatResume` (`DEMO` and `LIVE`) |
| R4 | Medium | After a choice in the **Move** list, the keyboard was sent to the card's **Move** button while the move was being saved, when the button cannot take it, so it was lost. | The board gives the keyboard back once it can be used again: to the **Move** button, or to the card's title when the card can move no further. | Vitest `application-board.component.spec.ts` (3) |
| R5 | Low | On **Interview prep**, an action that ended after another job was chosen showed its result, the plan of the first job, under the second, and could clear an unsaved note of a question with the same id. | The result and the error of an action are dropped once another job is shown. | Vitest `interview-plan.component.spec.ts`, "shows nothing of a build that ends once another job is shown" |
| R6 | Low | The timeline showed an approval that was given and then invalidated as given, with the reason of the invalidation as the user's note, and never said that it was invalidated. | It shows the approval as given without that note, and the invalidation with its reason at the time a record holds (section 19.3). | `Application.Tests · ApplicationTimelineServiceTests.AnInvalidatedApproval_IsNotShownAsStillGiven_AndItsInvalidationIsShownWhenTheRecordsSayWhen` |

**Found while building.**

| # | Finding | Fix |
|---|---|---|
| B1 | The first version of the app's moves moved the application on any approval or decision about the job's resume, also of a version the application no longer went ahead with. | The moves apply only to the application that goes ahead with that version (`UsesResume`), in `ApprovalService`, `ResumeService` and `ExecuteApprovedActionCommand`. |
| B2 | Preparing a job again left an approved application at `APPROVED`, although the new version had no approval. | The table gained `APPROVED` → `RESUME_PREPARED`, and preparing again, a decision or a template change takes the application back (section 19.2). |
| B3 | The sentences of the statuses the app sets said the app set **Matched**, **Applied** and **Recruiter contacted** in cases it does not. | They say when it does: on a match, on a browser submission in `LIVE` mode, and when an approved recruiter e-mail is sent, or recorded outside `LIVE` mode. |
| B4 | An approval that ran out unanswered had no entry in the timeline, because it was never decided. | It is shown at the time it ran out. |
| B5 | The analyser warned about one assertion of the new tests (`xUnit2029`). | The assertion checks the same with `Assert.DoesNotContain`. |

**Found in the browser run.**

| # | Finding | Fix |
|---|---|---|
| B6 | At 1280 pixels the Applications page was 1,766 pixels wide. The words "application(s)" that a screen reader hears after each column's count are placed outside the layout (`position: absolute`), and nothing inside the board's scrolling frame was their reference, so the last columns' words lay outside the frame and widened the whole page. | The count is their reference (`position: relative`), so they stay inside the frame. Checked in the browser: the page is as wide as the window, and the board scrolls inside its frame. |

Seen, and left as they are because they predate the phase: the PrimeNG "Invalid PrimeUI License" banner (section 17.9); the contrast of the status chips (section 17.12); and the Dashboard's **Add a job** button, whose label is the same blue as the button, because the app's style for links (`a { color: … }` in `styles.scss`) takes precedence over PrimeNG's styles, which have been in a CSS layer since the PrimeNG migration (`1af0f93`). Every button that is a link and filled has this; the links Phase 5 adds are text buttons, which it does not hide.

**Deliberate defects.** The list was written with the code, and before it was run each entry was read against the tests, and tests were added where one looked likely to go unnoticed. After the review it held 83 entries: 70 for the steps, three of them rewritten for code the fixes changed (B7, I1, I6), and 13 for the fixes (R1 to R13). Each was put into the code on its own and the tests that should notice it were run; all 83 made a test fail on the first run, and the working tree was the same afterwards.

**Results.** The build, the tests, the smoke test and the design detector ran on the final working tree.

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **3,000 passed**, 0 failed, 0 skipped (2,930 after Phase 4). Domain 378, Application 2,065, Agents 110, Integration 181, Logging 49, Api 185, Worker 32. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **3,000 passed**. |
| `npm test -- --watch=false` | **284 passed** in 31 spec files (254 in 25 after Phase 4). |
| `npm run build` | Passed. Initial bundle 792.16 kB, 182.96 kB transferred (789.86 kB after Phase 4): the new views are in the chunks of their pages, which are loaded with the page. |
| `scripts/smoke-test.ps1` against an empty data directory, `DEMO` mode, offline provider | Passed: it ends with "smoke test passed", which it prints only when every check held. The application stands at `APPROVED` after the approval and after the execution, and `GET /api/applications/transitions` lists the moves from `APPROVED`. |
| Run in a browser | Chromium through Playwright, 1280 and 390 pixels wide, on the smoke test's data with four applications moved along the board: the Dashboard's **Review draft** for the draft the start-up check proposed; the board, with a drag from Applied to Interviewing (the columns that cannot take the card faded, and the move was made at once) and a move with the keyboard (the **Move** list, **Tab**, **Enter**, and the keyboard back on the card's **Move** button once the move was saved); the **Offers** view in two currencies; the history in the list and on the job page; the interview questions with their gaps and an interview. After B6 nothing ran over the width of the page at either width; at 390 pixels the columns stand one under the other and the offers scroll sideways inside their card. |
| Design detector (`impeccable`) | No findings in the nine changed components. |

Not run against a live service: an AI provider wording interview outlines, and resume changes carried out in `LIVE` mode with Word. These rest on the automated tests.

### 19.8 Tests changed or removed, with the reason

No test was removed, and no assertion was weakened. Phase 5 adds 70 .NET tests and 30 Vitest tests.

| Test | Change | Reason |
|---|---|---|
| `Application.Tests · ResumeServiceTests` | The approval service of the tests is built by a helper that also gives it the application service and the resume store; the summary of the class names the moves of the application. | Approving and rejecting resume changes now moves the application (Q1), which the new cases test. No case changed. |
| `Api.Tests · ApprovalFirstWorkflowTests`, `DataHandlingApiTests` | Each adds assertions: the application stands at `APPROVED` after approval and after execution; the backup holds `offers.json` and `interview-plans.json`, and a restore brings an offer note back. | Section 19.2 and 19.5. |
| `Domain.Tests · JobApplicationStateMachineTests` | Adds a case: every status is in exactly one stage of the board. | Section 18.3, step 5.1. |
| Vitest `dashboard.component.spec.ts` | Imports `JobApplication` and adds cases for a proposed draft. | Step 5.2. No case changed. |
| `scripts/smoke-test.ps1` | Expects the application at `APPROVED` after approving and after execution, and reads the moves allowed from `APPROVED`. | Q1. |

### 19.9 Decisions, and where the build differs from section 18

| Item | As built |
|---|---|
| Q1 Who moves to `AWAITING_APPROVAL` and `APPROVED` | The app sets both, as recommended, and only for the application that goes ahead with that version. **Differs:** the board and the list still offer both by hand, each with the sentence that says the app sets it and that setting it by hand records no approval. Without them, an application made outside the app could not reach `APPLIED`, which the table allows only from `APPROVED`. The table gained `APPROVED` → `RESUME_PREPARED` (section 19.2). |
| Q2 Noticing a due reminder | A task of the API host, at start-up and then hourly, as recommended; it can be switched off and its interval set (section 19.3). |
| Q3 Text of a follow-up | The fixed template, as recommended. |
| Q4 Interview outlines | Rules, and AI wording only when asked for, never with the offline provider and under the claim check, as recommended. **Differs:** section 18.3 proposed an **Interview** tab on the job page. The **Interview prep** page, which the job page and the menu already open, holds the plan beside the outside resources, so preparation is in one place. |
| Q5 Offer notes | The fields of section 18.2, no conversion and no market figures, as recommended. **Differs:** section 18.3 said a currency is a known code; it is checked as three capital letters, not against the ISO 4217 list, which the app does not hold. |
| Q6 Recruiter replies | The inbox is not read, as recommended. The timeline shows the move to `RECRUITER_REPLIED` and the e-mails of the job. |
| Q7 New files | `offers.json` and `interview-plans.json`; `applications.json` gains only `followUpProposedFor`, as recommended. |
| Q8 / D2 branch | Not decided. `Arvind/external-templates` is not merged. |
| Offers | Section 18.3 put the offers side by side on the board card and the application. They are a third view of the Applications page; the card says that an offer is noted, with its base pay. |
| History | The application's details and the job page read the timeline only while the history is open, so a page with many applications does not read every timeline. |
| Narrow screens | Section 18.3 proposed one column at a time; the columns stand one under the other. |
| Responses | Section 18.4 said no existing response changes. Applications add `followUpProposedFor`, and the moves of section 19.2 change what some requests do to an application (section 19.4). |

### 19.10 Open risks

| Risk | Detail |
|---|---|
| `AWAITING_APPROVAL` and `APPROVED` by hand | They remain possible (Q1). They record no approval and enable no action, but the board can show an application as approved that no approval stands behind. |
| Follow-ups while the app is closed | The task runs only while the API runs: a reminder that fell due meanwhile gets its draft at the next start. After a failure partway through a write, the reminder is not proposed again, and a missing draft has to be written by hand. |
| Outlines read words | A responsibility is matched to facts by shared words, so a fact can stand under a question it fits loosely; the facts are named beside each point, and the user decides what to say. The questions are only as good as the job's analysis. |
| Offer amounts in the data | Amounts are kept as entered, unencrypted like the rest of the data directory, and are part of an export. They are kept out of the audit log, the timeline and the log. |
| Going back to an earlier build | It drops `followUpProposedFor` when it saves an application (section 19.5), so a due reminder can get a second draft after coming back. |
| Drag and drop on touch screens | The board was checked with a mouse and the keyboard; on a touch screen the **Move** button does the same. |

## 20. Phase 6: file-level plan

The proposal, for review before any of it is written. Phase 6 is the plan's "analytics, resilience and distribution" (plan sections 4.8 and 6). Its acceptance rule: all CI checks pass, analytics reconcile with the events they come from, telemetry is opt-in, and setup and backup and restore are documented. It builds on the records the app already keeps: the jobs with their source and country, the applications with every move (`JobApplication.History`), the audit log, the agent runs and the LLM providers (`ILlmProvider`).

### 20.1 What exists, and what is missing

| Plan item | Today | Missing |
|---|---|---|
| Funnel and rates | Every move of an application is in its history (`ApplicationTransition`: from, to, time, reason) and in the audit log (`APPLICATION_TRANSITION`, `ApplicationService`). A job keeps its source (`Job.Source`) and its country (`Job.ResolveCountryCode()`); an application keeps the resume version it goes ahead with (`ResumeVersionId`). `GET /api/dashboard` counts jobs, qualified jobs, applications, pending approvals, agent runs, live actions and facts (`Api/Endpoints/ReadModelEndpoints.cs`). | A funnel from found to offer and rates by source, role family, country and resume, over a date range, each with the number it rests on and a label when that number is small; a check that the counts agree with the audit log. |
| Reasons | `POST /api/jobs/{id}/dismiss` takes no reason (`JobService.DismissAsync`, audit `JOB_DISMISSED`). A move to `REJECTED`, `WITHDRAWN` or `CLOSED` has a free-text reason. | A reason, from a short list, when a job is dismissed or an application closed. |
| Role family of a job | Role families are preferences (`JobSearchPreferences`); discovery matches postings against them (Phase 2), but a job does not keep the family it matched. | The family, kept on the job. |
| Skill demand | `JobDiscoveryService.SkillDemandAsync` counts the skills of stored jobs in the target countries that the sponsorship setting accepts, against the verified skills; the Jobs page shows it (`GET /api/jobs/skill-demand`). | A date range, and the same sample-size labels as the rest. |
| LLM resilience | `OpenAiLlmProvider` (`Agents/Llm/`) calls an OpenAI-compatible endpoint through `HttpClient` with the default timeout of 100 seconds, no retry, and redirects refused. It asks for a JSON object (`response_format: json_object`) where a caller names a schema, and each caller parses the answer itself (`ToolFramework`, `ResumeAnalysisService`, `LinkedInProfileReviewService`, `InterviewPlanService`). It reads the token counts and logs them; they are not stored. No prompt has a version. The provider, base URL and model are settings, with presets in the settings page. | Bounded retries and a timeout per provider; answers checked against the shape each caller expects, failing plainly when they do not match; a version for each prompt, recorded with what it produced; tokens counted per feature, and a cost only from prices the user enters. |
| Health and diagnostics | `GET /health` answers `ok` with a phase name left from an earlier version (`Api/Program.cs`), and checks nothing. Errors are ProblemDetails; each request has a correlation id (`X-Correlation-Id`) that the audit events carry; the web app has a global error handler and sends its errors to `POST /api/client-logs`. The log is a Markdown file per day. | A check, for the signed-in user, of the data directory, the data files, the Worker, the AI provider settings and the follow-up task; the correlation id shown with an error; a bundle of diagnostics the user can save and attach to a report. |
| Distribution | Three processes started by `jobhunter.ps1` (Worker, API and the Angular development server), as `README-STARTUP.md` describes. The API does not serve the built web app. No installer, no container file, no publish profile. | An assessment of one process and of an installer, and a decision recorded before any change (plan: "only after feature workflows stabilise"). |
| Decision records | One: `docs/adr/ADR-002-json-persistence.md`. | Records for the decisions of this phase. |
| Telemetry | None leaves the machine. The Angular CLI's usage analytics are on for developers (`angular.json`, R24); CI turns them off (`NG_CLI_ANALYTICS=false`). | A rule that any telemetry is opt-in and anonymised, and R24 closed. |
| Setup, backup and restore | `docs/local-development.md`, `README-STARTUP.md`; export and import in `docs/json-storage.md` and the Settings page; `Api.Tests · DataHandlingApiTests` restores a backup. | A user-facing section on backing up and restoring, and a checked setup list. |
| CI | `.github/workflows/ci.yml`: Vitest, the Angular build, the .NET build and tests, the NuGet audit and npm audits. | Nothing required; the smoke test could run there too (Q8). |

### 20.2 Design

**Analytics are counted from the records, on request, and nothing is stored for them,** like the timeline. A funnel counts each application once at the furthest stage its history reached, not its current status, since an application rejected after an interview had an interview (Q1). The stages: found, shortlisted, prepared, approved, applied, response, interview, offer. A rate is shown with the number it rests on ("3 of 12"); below a minimum number it is shown as counts only, labelled "too few to compare" (Q3). Every figure can be opened to the records it counts, and a reconciliation lists the moves of the histories that the audit log does not hold, and the other way round, so that the figures can be checked rather than trusted. The date range is by the time a job was found, the last 90 days unless the user chooses another.

**Reasons and the role family are recorded where they happen.** Dismissing a job and closing an application may take a reason from a short list, with a note; no reason is ever required (Q5). The job keeps the role family it matched when it is found or analysed; a job from an earlier build has none and is counted under "not recorded".

**Calls to the AI provider fail plainly and are counted.** Transient failures (429, 5xx, a timeout) are retried at most twice, honouring `Retry-After`, within a timeout per provider (Q6). Each caller states the shape of the answer it expects; an answer that does not match is a failure with that reason, never a guess filled in by rules (the rule of Phase 1). Each prompt has a name and a version, recorded with what the answer produced (the agent run, the import preview, the review, the interview plan). The token counts are kept per feature and per month in a new `llm-usage.json`; a cost is shown only from a price per million tokens that the user enters for a model (Q7).

**Diagnostics stay on the machine.** `GET /health` stays anonymous and says only that the API answers. A new `GET /api/diagnostics`, for the signed-in user, checks the data directory (writable, free space), each data file (readable), the Worker (configured, answering), the AI provider settings (no call is made) and the follow-up task (last run). The web app shows the correlation id with each error, and a **Diagnostics** section in Settings saves a bundle: versions, settings without secrets, the checks, and the last log lines with secrets taken out. Nothing is sent anywhere.

**Distribution is assessed, not built (Q9).** A decision record compares serving the built web app from the API, a self-contained publish of the API and the Worker, and installers, against the Worker's need for Playwright's browsers and the data directory's place.

### 20.3 Steps and files

Five steps, each with its tests and documentation, in this order.

**6.1 Reasons and role family**

| Layer | Files |
|---|---|
| Domain | `Entities/Job.cs`: optional `DismissalReason` (code and note) and `RoleFamily`; `Entities/JobApplication.cs`: an optional reason code on a closing move. A short list of reason codes. |
| Application | `Features/JobService.cs` (`DismissAsync` with a reason, audited with it); `JobDiscoveryService.cs` and the analysis record the role family a posting matched; `ApplicationService.TransitionAsync` takes the reason code. |
| API | `POST /api/jobs/{id}/dismiss` takes an optional body; `POST /api/applications/{id}/transition` an optional `reasonCode`. |
| Web | A reason menu when dismissing a job and when moving an application to a closed status. |
| Tests | Optional everywhere; an earlier `jobs.json` and `applications.json` load (`IntegrationTests`); the reason is audited. |

**6.2 Analytics**

| Layer | Files |
|---|---|
| Application | New `Features/AnalyticsService.cs`: the funnel, the rates by source, role family, country and resume, the reasons, and the skill demand over a date range, each with its counts and the ids of the records; the reconciliation with the audit log. |
| API | `GET /api/analytics?from=&to=`. |
| Web | A new **Insights** page: the funnel, the rates with their counts and labels, the reasons, the skill demand; each figure opens the records it counts. |
| Tests | Counts from known records; the furthest stage counts, not the current status; small numbers are labelled, not shown as rates; the reconciliation finds a move without its audit event and one the other way; dates at the edges of the range; Vitest for the page's labels and empty state. |

**6.3 Resilience of the AI provider**

| Layer | Files |
|---|---|
| Application | `Abstractions/ILlmProvider.cs`: the request names its prompt and version; a new `Features/LlmAnswer.cs` checks an answer against the shape a caller expects. The callers (`ResumeAnalysisService`, `LinkedInProfileReviewService`, `InterviewPlanService`, `Agents/Tools`) state their shapes and record the prompt version. New `Features/LlmUsageService.cs`. |
| Agents | `Llm/OpenAiLlmProvider.cs`: retries and timeout (Q6), the token counts returned to the caller. |
| Infrastructure | `llm-usage.json`, in the export list. |
| API and Web | `GET /api/llm-usage`; the usage and the optional prices in Settings. |
| Tests | A stub handler: 429 then 200, `Retry-After`, a timeout, no retry of a 400, a redirect still refused; an answer of the wrong shape fails with its reason and nothing is filled in; the usage adds up; the prompt version is recorded. |

**6.4 Health and diagnostics**

| Layer | Files |
|---|---|
| Application | New `Features/DiagnosticsService.cs`: the checks of section 20.2, with secrets taken out of everything it returns. |
| API | `GET /api/diagnostics`, `GET /api/diagnostics/bundle`; `/health` without the phase name left from an earlier version. |
| Web | The correlation id with each error message (`describeError`); a **Diagnostics** section in Settings. |
| Tests | Each check passes and fails on its own (a read-only directory, a broken file, no Worker); the bundle holds no secret (keys, tokens, passwords, the recovery code), checked against the secrets the test planted. |

**6.5 Distribution, decisions and documentation**

| Layer | Files |
|---|---|
| Docs | `docs/adr/`: decision records for analytics without stored figures, for the AI provider's resilience, for telemetry (none; any future telemetry opt-in and anonymised), and for distribution (the assessment of Q9). `USER_GUIDE.md`: back up and restore, a setup check, the Insights page. `README.md`, `docs/roadmap.md`. |
| Config | `angular.json`: CLI analytics off (closes R24). |
| CI | The smoke test, if Q8 says so. |

### 20.4 Decisions needed before Phase 6

| # | Question | Recommendation |
|---|---|---|
| Q1 | Which stage does an application count in? | The furthest stage its history reached, so that an application rejected after an interview counts as interviewed. The current status is shown beside it. |
| Q2 | What is a response? | A move to `RECRUITER_REPLIED`, an interview, an offer, or a rejection after applying; rejections are shown apart from the others. |
| Q3 | The minimum number for a rate, and the date range | A rate only from 20 applications up, otherwise counts labelled "too few to compare"; the last 90 days by the time a job was found, which the user can change. |
| Q4 | Rates "by resume version" | A resume version belongs to one job, so rates by version would be groups of one. Group by the master or country resume a version was made from. |
| Q5 | Reasons and role family | Optional reason codes, never required; the role family kept on the job from now on, and "not recorded" for earlier jobs rather than worked out from today's preferences. |
| Q6 | Retries | `Microsoft.Extensions.Http.Resilience`, Microsoft's handler for `HttpClient`: at most two retries on 429, 5xx and timeouts, honouring `Retry-After`, within 120 seconds a call. It would be a new package; the other choice is a small handler of our own. |
| Q7 | Cost | Tokens counted always; a cost only from prices the user enters, since a built-in price list would go out of date. |
| Q8 | Telemetry and CI | No telemetry in this phase, and a decision record saying that any future telemetry must be opt-in and anonymised; R24 closed. The smoke test added to CI. |
| Q9 | Distribution | A decision record only. The plan asks for an assessment once the workflows are stable; the small step of the API serving the built web app can follow it if the record recommends it. |
| Q10 / D2 | The branch `Arvind/external-templates` | Still not merged. Phase 6 does not change the resume template pages. |

The phase adds endpoints, one data file and optional properties on `jobs.json` and `applications.json`, and changes no existing response.

## 21. Phase 6: as built

Built as the five steps of section 20.3, each with its tests. An independent code review read the whole phase, the app ran in a browser, and a list of deliberate defects was run (section 21.7). **Committed** on 3 December 2026 on the branch `arvind-tatpudi-global-career-agent`, on top of the Phase 5 commits, as two commits: `8e7edd5`, the code with its tests, the user documentation and this section as written at the end of the build, then the commit that records it as committed. As in Phases 4 and 5, the steps share files (`Api/Program.cs`, the Settings page, the job and application records the analytics read), so the phase is not one commit per step. `8e7edd5` was checked out on its own into an empty folder, restored, built and tested there: it builds with the two warnings of the baseline only, and all 3,081 .NET tests, all 315 Vitest tests and the Angular build pass. The record commit changes only documentation. Not pushed: the computer's credential helper gives no GitHub login. The decisions of section 20.4 were not answered before the build; it follows the recommendation of each, and section 21.9 says where it differs.

The acceptance rule of the phase holds as follows. Every check CI runs passes on the final working tree, and CI now also runs the smoke test against the API it built; that step was run as written on this computer, since the branch cannot be pushed. The analytics reconcile with the events they come from: each figure is counted from the records on request and lists the jobs it counts, the page compares every move of the applications counted with the audit log and lists what does not match, and the smoke test requires both lists to be empty for the jobs it adds. There is no telemetry, and any in the future is to be opt-in and anonymised (ADR-010). Setup, backup and restore are documented in the user guide (sections 4 and 15) and checked by the setup check in Settings. Nothing new calls an outside service: the analytics, the AI usage and the setup check read local records and settings, the setup check asks only the Worker on this computer, and the AI provider is called where it was called before, now with retries.

### 21.1 What each step does

| Step | What it does | Main files |
|---|---|---|
| 6.1 Reasons and role family | Dismissing a job may take a reason from a short list and a note; an application that was rejected, withdrawn or closed may be given the reason it closed, also later, on the board and in the list. Neither is required or ever chosen by the app. A job keeps the role family its title matched when a search imported it or when it was analysed. The timeline shows both reasons. | `Domain/Entities/OutcomeReason.cs`, `Job.cs`, `JobApplication.cs`, `Application/Features/JobService.cs`, `ApplicationService.cs`, `RoleFamilyMatch.cs`, `JobDiscoveryService.cs`, `ApplicationTimelineService.cs`, `Agents/AgentOrchestrator.cs`, `Api/Endpoints/JobEndpoints.cs`, `ApplicationEndpoints.cs`, `Web/.../shared/reason-dialog.component.ts`, `jobs/jobs.component.ts`, `applications/application-board.component.ts`, `applications.component.ts` |
| 6.2 Analytics | `GET /api/analytics` and the **Insights** page: how far applications got, what came back, where rejections came, the jobs grouped by source, role family, country and resume file, the reasons given, the skills the postings asked for, and the check against the audit log, for the jobs found in a range (section 21.2). | `Application/Features/AnalyticsService.cs`, `Abstractions/IJobDiscoverySource.cs` (`ISkillDemandSource` takes a range), `Api/Endpoints/AnalyticsEndpoints.cs`, `Web/.../insights/insights.ts`, `insights.component.ts`, `app.routes.ts`, `shell/shell.component.ts` |
| 6.3 The AI provider | Retries and time limits, answers read as the shape asked for, versioned prompts recorded with what they produced, and every call counted with its tokens, with a cost only from prices the user enters (section 21.3). | `Application/Abstractions/ILlmProvider.cs`, `Application/Features/LlmAnswer.cs`, `LlmUsageService.cs`, `Domain/Entities/LlmUsage.cs`, `Agents/Llm/OpenAiLlmProvider.cs`, `Agents/Tools/Tools.cs`, `ToolFramework.cs`, `ResumeAnalysisService.cs`, `LinkedInProfileReviewService.cs`, `InterviewPlanService.cs`, `Api/Endpoints/LlmUsageEndpoints.cs`, `Api/Program.cs`, `Web/.../settings/llm-usage.component.ts`, `activity/activity.component.ts` |
| 6.4 Health and diagnostics | `/health` says only that the API answers; a setup check of the data folder, the data files, the Worker, the AI provider's settings and the follow-up task, and a diagnostics file without secrets; the correlation id at the end of the message of a 5xx (section 21.3). | `Api/Diagnostics/DiagnosticsService.cs`, `Api/FollowUpTaskStatus.cs`, `FollowUpProposalHostedService.cs`, `Api/Endpoints/DiagnosticsEndpoints.cs`, `Logging/LogRedactor.cs`, `Web/.../core/auth.interceptor.ts`, `settings/setup-check.component.ts`, `settings.component.ts` |
| 6.5 Decisions, distribution and documentation | Four decision records and an index; the user guide (the setup check, AI usage, backing up and restoring, dismissing with a reason, why an application closed, Insights, troubleshooting), `llm-provider.md`, `json-storage.md`, `local-development.md`, `logging.md`, the README, the roadmap and three Help Center articles; the Angular CLI's usage analytics off; the smoke test in CI. | `docs/adr/`, `docs/*.md`, `README.md`, `Web/.../help/help-content.ts`, `Web/angular.json`, `.github/workflows/ci.yml`, `scripts/smoke-test.ps1` |

### 21.2 Reasons, role family and analytics

**Reasons are the user's.** Ten reasons for a job (`OutcomeReasons.Dismissal`) and twelve for an application that closed (`OutcomeReasons.Closing`), each with an optional note of at most 500 characters; a note needs a reason. A code is accepted in any case and stored in capitals; a code the list does not have is refused (400), and nothing changes. A job's reason stands while it is dismissed: dismissing it again replaces the reason, and analysing it on purpose takes it up again and clears the reason, while a new score alone brings no dismissed job back. An application's reason is set by a request of its own, and only while the application is rejected, withdrawn or closed (409 otherwise), so a card moves on the board without a dialog and the reason can be given when it is known; a move from Rejected or Withdrawn to Closed keeps it. The audit log records the code and whether a note was written, never the note (`JOB_DISMISSED`, `APPLICATION_CLOSING_REASON_SET`, `APPLICATION_CLOSING_REASON_CLEARED`). A code that a later list no longer has is shown as the code.

**The role family is recorded, not worked out again.** `RoleFamilyMatch` names the role of the job search preferences whose name or alias the title matched: at import from discovery's match of the posting's title, at analysis from the role part of the fit score. The job keeps it as the role was named then; a job of an earlier version has none until it is analysed again, and is counted as "Not recorded".

**Analytics are counted from the records (ADR-009).** `AnalyticsService` reads, on each request, the jobs found in the range (by `CreatedAt`: the start included, the end not; the last 90 days by default), their applications, the resume versions and the audit log. Nothing is stored for it. An application counts at the furthest of eight stages its history reached: Found, Shortlisted, Resume prepared, Approved, Applied, Replied, Interview, Offer; each stage shows its share of the stage before. What came back counts, of the applications sent, those answered by a reply, an interview or an offer, and apart from them those whose only answer was a rejection; where rejections came gives the furthest stage before each rejection. The groups: the source (`MANUAL` as "Added by hand"), the role family, the country (the one the user set, else the first the posting names, else "Not stated") and the file name of the master or country resume the application's tailored version was made from ("No tailored resume"). A share gets a percentage only from 20 up (`MinimumForRate`); below that the counts are shown, labelled too few to compare. The skill demand is that of the Jobs page over the same range. Every figure carries the ids of the jobs it counts.

**The check against the audit log.** For each application counted, the moves of its history (its creation is no move) are paired, status by status and in time order, with its `APPLICATION_TRANSITION` events. Moves without an event and events without a move are counted, and the latest 50 of each listed; the events of applications deleted since are counted apart. Every move the app makes is audited (Phase 5), so the two agree unless the data came from an earlier version or from a restore without its audit log, which the page says.

### 21.3 The AI provider, and diagnostics

**Retries and time limits (ADR-006).** A call is tried again after a `408` or `429` answer, a `5xx` other than `501` and `505`, no answer in time, or no connection: at most `Llm:MaxRetries` (2) more times, after 1 second and then 2, or after what `Retry-After` asks for. Each attempt has `Llm:AttemptTimeoutSeconds` (100) or what is left of the call's `Llm:CallTimeoutSeconds` (120), whichever is less. A wait longer than what is left is not made, and the message says so; the message of a call that failed after more than one attempt says how many were made. Redirects stay refused, and every other answer fails at once, as before. A request the user cancels is neither tried again nor counted. The settings are read at start-up and kept within bounds.

**Answers read as the shape asked for.** `LlmAnswer.AskAsync<T>` names the type in the request (`LlmRequest.Answer`), so the provider checks an answer before it counts it, and reads the answer with `System.Text.Json` respecting required constructor parameters and nullable annotations. A required part that is missing or null, or a part of another kind, refuses the answer with the reason (`LlmAnswerException`), and nothing of it is used or filled in. Required: `requiredSkills` of a job analysis; `changes` of resume changes; `subject` and `body` of a cover letter or recruiter e-mail; `suggestions` of LinkedIn drafts; `outlines` of interview outlines; nothing of a resume import, which falls back to the built-in rules as before. Within a list each item is judged on its own (review finding R1). The parsers each caller had (`LlmJson`, `ParseJson`) are gone.

**Prompt versions.** Seven prompts in `PromptCatalog`, all at version 1. The prompt and its version (`job-analysis@1`) are recorded on the tool call of an agent run, shown on the Activity page, on the provenance of a fact a model helped import (`llmPrompt`), on a LinkedIn review (`llmPrompt`) and on an interview plan (`wordedWithPrompt`). They are recorded when the provider answered, whether or not the answer could be used, and not when the call failed.

**Usage and cost.** `LlmUsageService`, one for the API, counts under a lock each call that went out, by month (in this computer's time), provider, model and prompt, in `llm-usage.json`: calls, answered, unusable, failed, retries, and the prompt and completion tokens the provider reported. Counting never fails a call; a count it cannot write is logged. A call not made (no key, or an address that may not be used), a call the user cancelled and the Demo provider are not counted. A cost is worked out only from the prices the user enters per provider and model, in their own currency, rounded to four decimals; lines without a price are counted as such. Saving the prices replaces them all and is audited (`LLM_PRICES_SAVED`).

**Health and diagnostics.** `GET /health` answers `{"status":"ok"}`, without a session as before. `DiagnosticsService`, in the API host, checks on request: the data folder (it writes and deletes a file; less than 1 GB free is a warning, less than 200 MB a failure), each data file (read as JSON without loading it into the stores; a file set aside earlier as damaged is a warning), the Worker (its `/health` within 3 seconds, when one is set up), the AI provider's settings (no call is made: no key, or an address that may not be used, is a failure; an unknown provider, or plain `http` to another computer, a warning) and the follow-up task (`FollowUpTaskStatus`, which the hosted service reports to: off, not run yet, last run failed, or late). The diagnostics file holds the report with the app's version, .NET and the operating system, the settings without secrets (whether a key is set; the address as shown on the page) and the last 200 lines of the latest API log passed through `LogRedactor`. Then every secret the installation holds (the saved API key, `OpenAI:ApiKey`, `Worker:SharedSecret`, the Google client secret), as written and as JSON escapes it, becomes `[secret]`, and the user's folder becomes `%USERPROFILE%`. The web app ends the message of a 5xx with `(Reference: <X-Correlation-Id>)`: CORS lets the page read the header, and the exception handler keeps it.

### 21.4 API

| Endpoint | Change |
|---|---|
| `GET /api/jobs/dismissal-reasons` | New. `code` and `label` of each reason a job can be dismissed for. |
| `POST /api/jobs/{id}/dismiss` | Takes an optional body, `reasonCode` and `note`; without one the job is dismissed with no reason, as before. 400 keyed `reasonCode` for a code the list does not have, `note` for a note without a reason or over 500 characters; 404. |
| `GET /api/applications/transitions` | Adds `closingReasons` (`code`, `label`). |
| `PUT /api/applications/{id}/closing-reason` | New. `reasonCode` and `note`; no reason clears the one recorded. 200 with the application; 400 as above; 404; 409 when the application is not rejected, withdrawn or closed. |
| `GET /api/analytics?from=&to=` | New. The report of section 21.2: the range, the minimum for a share, the funnel, the responses, the four groupings, the reasons, the stages rejections came at, the skill demand, the reconciliation and the jobs counted. 400 keyed `to` when the range does not end after it starts. |
| `GET /api/llm-usage` | New. The months, the latest first, each with its lines (provider, model, prompt, calls, answered, unusable, failed, retries, tokens, cost and currency), its costs per currency and the number of lines without a price; and the prices. |
| `PUT /api/llm-usage/prices` | New. `prices` (`provider`, `model`, `inputPerMillion`, `outputPerMillion`, `currency`) replaces the prices; 400 keyed `prices`. |
| `GET /api/diagnostics` | New. `checkedAt`, `appVersion`, `runtime`, `operatingSystem` and `checks` (`key`, `title`, `status`: `OK`, `WARN`, `FAIL` or `OFF`, `detail`). |
| `GET /api/diagnostics/bundle` | New. The diagnostics file, `application/json`, named `jobhunter-diagnostics-<UTC time>.json`. |
| `GET /health` | Answers `{"status":"ok"}`; the phase name left from an earlier version is gone. |
| Jobs, applications, agent runs, facts, LinkedIn reviews, interview plans | A job adds `dismissal` and `roleFamily`; an application `closingReason`; a tool call `prompt`; each entry of a fact's `provenance` `llmPrompt`; a review `llmPrompt`; a plan `wordedWithPrompt`. |

The API has 135 endpoints (128 before).

### 21.5 Stored data and compatibility

| File | This version reading an earlier file | An earlier build reading this version's file |
|---|---|---|
| `jobs.json` | Without `dismissal` and `roleFamily`: a dismissed job has no reason, and the role family is "Not recorded" until the job is analysed again. | Passes over both; if it saves a job, it drops them. |
| `applications.json` | Without `closingReason`: none was given. | Passes over it; if it saves an application, it drops it. |
| `agent-runs.json`, `candidate-facts.json`, `profile-reviews.json`, `interview-plans.json` | Without the prompt: the earlier version had no prompt versions. | Passes over it; if it saves the file, it drops it. |
| `settings.json` | Without `llmPrices`: no price. | Passes over it; if it saves the settings, it drops the prices. |
| `llm-usage.json` | New, and part of a backup; written at the first call to a provider. | Not read. An earlier build that imports a backup holding it skips it and names it as skipped. |
| `audit.json` | New event names: `APPLICATION_CLOSING_REASON_SET`, `APPLICATION_CLOSING_REASON_CLEARED`, `LLM_PRICES_SAVED`; `JOB_DISMISSED` names the reason, if one was given. | Events are text; an earlier build lists them. |
| `appsettings.json` | `Llm:MaxRetries`, `Llm:AttemptTimeoutSeconds` and `Llm:CallTimeoutSeconds` are new; without them the defaults apply. | Not read. |

`IntegrationTests · JobStoreCompatibilityTests.AJobOfAnEarlierBuild_HasNoDismissalReasonNorRoleFamily_AndAReasonGivenNowIsWrittenAndReadBack`, `PipelineStoreCompatibilityTests.AnApplicationOfAnEarlierBuild_HasNoClosingReason_AndOneGivenWhenItClosesIsReadBackByBothBuilds`, `AnAgentRunOfAnEarlierBuild_HasToolCallsWithoutAPrompt_AndAPromptRecordedNowIsReadBack` and `JsonRuntimeSettingsProviderTests.ASettingsFileOfAnEarlierBuild_HasNoPrices_AndPricesSavedNowAreReadBack` load files in the earlier shapes and read back what this version writes; the earlier-file tests of facts, reviews and plans from Phases 1, 3 and 5 pass unchanged.

### 21.6 Behaviour a user will notice

- **Dismiss** on a job opens a dialog with an optional reason and note, where it asked only to confirm. A dismissed job shows its reason.
- A closed application has **Add a reason** or **Change reason** on its board card and in its details; its history shows the reason.
- **Insights** is in the menu after **Applications**.
- **Settings** ends with **Setup check** and **AI usage**.
- A provider that refuses for a while is tried again, so an analysis may take up to two minutes before it fails. An answer without a part the feature needs is refused with the reason, where some features read it as empty before.
- A failure on the API's side ends its message with "(Reference: …)".
- The **Activity** page names the prompt and its version of each tool call that asked the AI provider.

### 21.7 Verification

An independent code review read the whole phase, the smoke test and a browser run used the app, and a list of deliberate defects was run after the review. Verified on 1 December 2026.

**The review.** The reviewer found no way around the approvals, no new call to an outside service, no path for a secret into the diagnostics file, the log, an export or a response, and no data file of an earlier version that would no longer load. It reported three findings. Each was fixed with tests that fail without the fix.

| # | Severity | Finding | Fix | Tests |
|---|---|---|---|---|
| R1 | Medium | An item of a list that left out a part (a resume change without `evidence`, a LinkedIn draft or an interview point without `factIds`, an outline without `points`) made the whole answer unusable: the strict reading required every constructor parameter without a default, nullable or not. Before, each item was judged on its own. | The parts of the items have defaults, so a part that is left out is absent there and the item is judged as before; the lists themselves stay required. | `Agents.Tests · EvidenceGuardTests.AChangeThatLeavesOutAPart_IsJudgedOnItsOwn_AndTheAnswerIsNotRefusedForIt`, `Application.Tests · LinkedInProfileReviewTests.ADraftThatLeavesOutAPart_IsJudgedOnItsOwn_AndTheOtherDraftsAreStillUsed`, `InterviewPlanServiceTests.AnOutlineOrAPointThatLeavesOutAPart_IsJudgedOnItsOwn_AndTheOthersAreStillWorded` |
| R2 | Low | When an attempt had less than its own time because the end of the call was near, and the call's limit ended it, the message could name the attempt's 100 seconds instead of the call's 120. | An attempt keeps the limit it was given, and one that had less than its own time names the call's limit. A `Retry-After` longer than what is left now says "longer than what is left of the 120 seconds a call may take". | `Agents.Tests · LlmResilienceTests.AnAttemptLeftLessThanItsOwnTime_IsEndedByTheCallsLimit_AndTheReasonNamesThatLimit` |
| R3 | Low | The retry tests ran with a call limit that was never reached, so they would pass without the call's limit, or with a wait measured against the whole call instead of what is left of it. | Tests with a call limit of three seconds: one where the limit ends the second attempt, and one where a `Retry-After` fits the call but not what is left of it. | `LlmResilienceTests.AWaitThatFitsTheCallButNotWhatIsLeftOfIt_IsNotWaited_AndTheReasonSaysSo`, and the test of R2 |

**Found while building.**

| # | Finding | Fix |
|---|---|---|
| B1 | Reading answers strictly at first refused resume imports whose model left out empty lists, which models commonly do. | A resume import requires no part: a resume need not state each, and nothing is filled in for one left out. A part that is given must be of its kind. |
| B2 | The cover-letter tool's message for an answer without a subject or a body would have become the general refusal. | It keeps its own message and adds the reason. |
| B3 | The "(too few)" labels of the Insights page lost their leading space: Angular drops text that is only white space. | The space is inside the label's element. |
| B4 | The CI smoke step stopped the `dotnet run` launcher but not the API it starts. | It stops the launcher's child processes as well. |
| B5 | `scripts/smoke-test.ps1` printed a middle dot, which Windows PowerShell 5.1 misreads in a file without a byte-order mark. | A hyphen. |
| B6 | The Help Center's answer about backups did not name the files that Phases 3 to 6 added. | It names them, and three articles were added: the setup check, Insights and AI usage. |

**Found in the browser run.**

| # | Finding | Fix |
|---|---|---|
| V1 | At 390 pixels the Insights page was 646 pixels wide. The visually hidden heading of the group table's last column is placed outside the layout (`position: absolute`), and nothing inside the table's scrolling frame was its reference: the same cause as B6 of Phase 5. | The frame is its reference (`position: relative`). Checked: the page is as wide as the window, and the table scrolls inside its card. |
| V2 | At 1280 pixels the bars and counts of **Skills the postings asked for** did not line up: each row is a grid of its own, and the words of the chip at its end differ in length. | Above 720 pixels the chip has a column of fixed width. Checked: every bar spans the same pixels. |
| V3 | On the board, **Change reason** broke over two lines in a narrow Closed card. | The button stays on one line, and **Move** goes under it when the column is too narrow. Checked at both widths. |

Seen, and left as they are because they predate the phase: the PrimeNG "Invalid PrimeUI License" banner (section 17.9); the Dashboard's **Add a job** label (section 19.7); and the dialogs that `NotifyService` opens, the new reason dialog among them, which have no padding above their title: the rule meant for it (`.p-dynamicdialog .p-dialog-content` in `_primeng-layout.scss`) does not match the classes PrimeNG 22 gives the dialog. In the browser the sign-in form could not be filled by the automation tool, which typed into the wrong field; the session was signed in through the API instead. The form is unchanged in this phase.

**Deliberate defects.** The list was written with the code and, after the review, held 59 entries: 53 for the steps and 6 for the review's fixes (L16, L17 and N1 to N4). Each was put into the code on its own and the tests that should notice it were run. On the first run 51 made a test fail. Of the other eight, two named the wrong test project in the list (R1, R6: the tests that notice them are `Application.Tests · OutcomeReasonServiceTests` and `IntegrationTests · JobStoreCompatibilityTests`), and one did not compile and was rewritten (W5). Five showed a gap, and a test or an assertion was added for each: R4, a note without a reason when dismissing; A8, a rejection recorded before an application was sent, which only a restored or hand-edited file holds, counted as an answer in the groups; A9, a stage's share taken of every job found instead of the stage before; L7, the user's cancellation taken for a timeout and tried again; D2, a secret that JSON escapes, such as one with a `+`, left in the diagnostics file. Then all 59 made a test fail, and the working tree was the same afterwards. The group of the diagnostics was run again after the planted secret of `DiagnosticsTests` was changed for D2, with the same result.

**Results.** The build, the tests, the smoke test and the design detector ran on the final working tree.

| Command | Result |
|---|---|
| `dotnet build ArvindJobHunter.slnx --no-restore --no-incremental` | Passed. 0 errors. The only compiler warnings are the two from the baseline (`CS8604`, `CA1416`). |
| `dotnet test ArvindJobHunter.slnx --no-build` | **3,081 passed**, 0 failed, 0 skipped (3,000 after Phase 5). Domain 382, Application 2,105, Agents 125, Integration 185, Logging 49, Api 203, Worker 32. |
| The same with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` | **3,081 passed**. |
| `npm test -- --watch=false` | **315 passed** in 36 spec files (284 in 31 after Phase 5). |
| `npm run build` | Passed. Initial bundle 792.33 kB, 182.97 kB transferred (792.16 kB after Phase 5): the Insights page is a chunk of its own, 28.85 kB, loaded with the page. |
| `scripts/smoke-test.ps1` | Passed, started as the CI step starts it: the step's script taken from `ci.yml` and run in Windows PowerShell 5.1 against an empty data directory, `DEMO` mode, offline provider. It ends with "smoke test passed", which it prints only when every check held, among them the dismissal with a reason, the analytics of the jobs it added with no move or event left unmatched, and the setup check without a failure of the data folder or the data files. The API was no longer running once the step ended (B4). |
| Run in a browser | Chromium through Playwright, 1280 and 390 pixels wide, on the smoke test's data with one application rejected and given a reason and one closed without: the Insights page with every card; Settings' **Setup check** (the Worker not working: this computer's own settings name one, and none ran) and **AI usage** (no call yet); dismissing a job with a reason and a note, and the dismissed card; the reason in an application's details with **Change reason**; the board's Closed column with **Add a reason** and **Change reason**. After V1 to V3 nothing ran over the width of the Insights, Settings and Applications pages at either width. |
| Design detector (`impeccable`) | No findings in the nine changed components. |

Not run against a live service: an OpenAI-compatible provider with retries, usage and prices; these rest on the tests with a scripted HTTP handler. The CI workflow has not run on GitHub, because the branch is not pushed. `appsettings.json` gained its `Llm` section, at the defaults, after the runs above; the API's tests (203 passed) and the smoke test ran again with it.

### 21.8 Tests changed or removed, with the reason

No test was removed, and no assertion was weakened. Phase 6 adds 81 .NET tests and 31 Vitest tests.

| Test | Change | Reason |
|---|---|---|
| `Application.Tests · LinkedInProfileReviewTests` | The fake skill-demand source takes the range of `SkillDemandAsync`; one assertion also names the prompt version beside the provider and the model. | The interface gained the range (step 6.2); the review records its prompt (6.3). |
| `Application.Tests · ResumeAnalysisServiceTests`, `InterviewPlanServiceTests` | Assertions on the prompt version recorded. | Step 6.3. |
| `Api.Tests · PipelineApiTests`, `Application.Tests · JobDiscoveryServiceTests`, `ApplicationTimelineServiceTests`, `Agents.Tests · ToolRobustnessTests`, `EvidenceGuardTests`, `IntegrationTests · JobStoreCompatibilityTests`, `PipelineStoreCompatibilityTests`, `JsonRuntimeSettingsProviderTests` | Cases added; none changed. | Steps 6.1 to 6.3, the review, and section 21.5. |
| Vitest `application-board.component.spec.ts`, `applications.component.spec.ts` | The transitions of the fixtures carry `closingReasons`; the mocks gain `setClosingReason` and `chooseReason`; cases added. | The response gained `closingReasons` (step 6.1). |
| Vitest `jobs.component.spec.ts` | The mocks gain `chooseReason` and `dismissalReasons`; cases added. | Dismissing asks for a reason (step 6.1). |
| Vitest `settings.component.spec.ts` | The mock API gains `llmUsage` and `diagnostics`. | The page holds the two new cards (steps 6.3 and 6.4). |
| Vitest `api.service.spec.ts`, `auth.interceptor.spec.ts`, `help-content.spec.ts` | Cases added. | Steps 6.1 to 6.5. |
| `scripts/smoke-test.ps1` | Expects `status` `ok` from `/health`, where it printed the phase; checks added (section 7 of `local-development.md`). | Step 6.4. |

### 21.9 Decisions, and where the build differs from section 20

| Item | As built |
|---|---|
| Q1 The stage of an application | The furthest stage its history reached, as recommended; the jobs a figure counts show their status now beside it. |
| Q2 A response | A reply, an interview or an offer, and apart from them a rejection that was the only answer, as recommended. |
| Q3 Minimum and range | A percentage from 20 up and the counts below it; the last 90 days by the time a job was found, with 30 days, 12 months, all, and a range of the user's own, as recommended. |
| Q4 By resume | By the master or country resume file a tailored version was made from, as recommended; a version that is gone counts as "Not recorded". |
| Q5 Reasons and role family | Optional codes, never required; the role family from now on and "Not recorded" for earlier jobs, as recommended. **Differs:** section 20.3 put the closing reason on the move to a closed status (`reasonCode` on `POST /transition`). It is a request of its own on the application, allowed only while it is closed, so that a reason can be given or changed later and a move on the board needs no dialog. Analysing a dismissed job clears its reason, as the job is no longer dismissed. |
| Q6 Retries | At most two more attempts after `408`, `429`, a `5xx` other than `501` and `505`, no answer in time or no connection, honouring `Retry-After`, within 120 seconds a call, as recommended. **Differs:** a loop of the adapter's own instead of `Microsoft.Extensions.Http.Resilience`, so no package is added (ADR-006), and a limit for each attempt as well (`Llm:AttemptTimeoutSeconds`, 100 seconds, the earlier default of `HttpClient`). |
| Q7 Cost | Only from the user's prices, as recommended. The month is this computer's; the Demo provider is not counted; an answer that could not be used is counted with its tokens, since the provider charges for it. |
| Q8 Telemetry and CI | None, recorded in ADR-010; R24 closed; the smoke test in CI; as recommended. |
| Q9 Distribution | A decision record only (ADR-007, proposed), as recommended. |
| Q10 / D2 branch | Not decided. `Arvind/external-templates` is not merged. |
| Diagnostics | Section 20.3 put `DiagnosticsService` in the Application project. It is in the API host, because what it checks belongs to the host: the data folder, the Worker client and the follow-up task. The card is named **Setup check**. The reference is shown with a 5xx only, because a 4xx answer says what to change. |
| Responses | Section 20.4 said no existing response changes. Jobs, applications, the transitions, agent runs, facts, reviews and plans gain properties, and `/health` no longer names a phase (planned in section 20.3). Nothing else was removed or renamed. |
| Decision records | Numbered as the engineering review of 8 October 2026 reserved them: ADR-006 for the AI provider and ADR-007 for distribution; analytics and telemetry are ADR-009 and ADR-010. `docs/adr/README.md` lists them. |
| `appsettings.json` | Carries the three `Llm` settings at their defaults, so that they can be found beside `FollowUps`. |
| Insights | Keeps the small heading over the title ("Tracking") that the other pages have. |

### 21.10 Open risks

| Risk | Detail |
|---|---|
| Small numbers | Below 20 no percentage is shown, but counts of a handful can still be read as a trend. The reasons cover only what the user chose to give. |
| Large data | The analytics read every job, application and audit event on each request. That is quick for one person's search; it was not measured with thousands of jobs. |
| Slower failures | A provider that keeps refusing fails after up to two minutes with the defaults, where it failed at once before; the page shows it is busy meanwhile. |
| Usage and cost | Only this computer's calls, from this version on; tokens as the provider reports them, and none when it reports none; a cost only as good as the price entered, with no currency converted. |
| Prompt versions | They trace a result to its prompt only if whoever changes a prompt's words raises its version (ADR-006); no test can tell. |
| The diagnostics file | It removes the secrets the app knows and those the log rules recognise. The log lines still name jobs, companies and files, and text that is secret without looking like it stays. The page says to read the file before sharing it. |
| Going back to an earlier build | It drops the reasons, the role family, the prompts and the prices when it saves the files that hold them (section 21.5). |
| Distribution | Not built: three development processes, as before (ADR-007). |
| CI | The workflow, the smoke step included, has not run on GitHub, since the branch is not pushed; the step was run on this computer as written. |
