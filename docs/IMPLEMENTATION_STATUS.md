# Implementation status

Phase 0 rebaseline of the repository against the [Global Career Agent plan](GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md). Every status below was checked against source, tests or a live run. Nothing is taken from older documentation.

| | |
|---|---|
| Baseline commit | `808da83` on `main` ("Arvind/analyze all jobs (#14)") |
| Measured | 21–23 November 2026 on Windows 11, .NET SDK 10.0.402, Node 24.18.1, npm 11.16.0 |
| Scope | 10 source projects, 7 test projects, the Angular app, scripts and docs |
| Since the baseline | Phase 1, PR 1 (candidate facts and resume import trust) is implemented and described in [section 10](#10-phase-1-pr-1-candidate-facts-and-resume-import-trust). Sections 2 to 9 describe the baseline unless a line says otherwise. |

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
4. **Generated resume text is not required to carry evidence.** On a fresh install with no verified facts, "Prepare application" proposed a resume change with an empty evidence list and the invented phrase "verified experience in modern .NET technologies", and requested approval for it (R3).
5. **Job discovery and browser apply exist.** The README and roadmap said they did not. Discovery is hard-wired for a sponsorship-required search: sponsorship is always required, the 60% skill threshold is a constant, and the default Jobs list hides every job that does not mention sponsorship, including jobs the user adds by hand (R5). The sponsorship check itself can read a refusal as an offer (R6).
6. **Missing entirely:** LinkedIn profile audit, GitHub and portfolio review, ATS keyword estimate, per-edit accept/reject, Kanban board, offer tracker, funnel analytics.
7. **First-run seeding of the author's profile is already gone** and has a regression test. Some author-specific strings remain (R21).
8. **Security has improved since the October review.** Secrets are in a protected store and password reset needs the current password. Still open: host filtering is off (R4), account setup is not rate limited and authentication changes are not audited (R12).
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

96 endpoints in `Api/Endpoints/*.cs` and `Api/Program.cs` at the baseline. 87 require a session token; 9 are anonymous. The OpenAPI document is served in Development only. Phase 1, PR 1 adds two that require a token (98 in total), marked below.

| Group | Count | Endpoints |
|---|---|---|
| `/api/auth` (anonymous) | 6 | `GET status`, `POST setup`, `POST signup`, `POST reset-password`, `POST login`, `POST logout`. `signup`, `reset-password` and `login` are limited to 10 requests a minute per address; `setup` is not. |
| `/api/candidate-profile` | 2 | `GET`, `PUT` |
| `/api/candidate-profile/facts` | 5 | `GET`, `POST`, `POST {id}/verify`, `POST {id}/invalidate`, `DELETE {id}` |
| `/api/candidate-profile/import` (PR 1) | 2 | `POST preview`, `POST confirm` |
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

All three are always registered (`Infrastructure/DependencyInjection.cs`). There is no per-source switch, the sources are queried one after another with a 20-second timeout per request, and none has a test.

### 3.4 Settings

| Where | Keys |
|---|---|
| `Api/appsettings.json` | `Storage:DataDirectory`, `Web:BaseUrl`, `Runtime:*` (mode, LLM provider, model, base URL, master resume path, `QualificationThreshold`, `ApprovalTtlHours`), `OpenAI:*`, `Google:*`, `Worker:BaseUrl`, `Worker:SharedSecret`, `Logging:MarkdownFile:*`, `AllowedHosts` |
| `settings.json` (`RuntimeSettings`) | Mode, LLM settings, master resume path, country resumes, resume library, site switches and daily caps, saved searches. `RoleResumePaths` is read but no endpoint or page writes it. `QualificationThreshold` and `ApprovalTtlHours` always come from configuration. |
| `job-search-preferences.json` (`JobSearchPreferences`) | Preferred countries, preferred roles, work mode, salary expectation (free text), work authorisation (free text), LinkedIn URL, LinkedIn URL detected in the CV |
| `Worker/appsettings.json` | `Worker:Port`, `SharedSecret`, `OutputDirectory`, `BrowserDirectory`, `Headless`, `DownloadsDirectory` |
| Constants in code | Sponsorship always required (`JobDiscoveryService.cs` L224), 60% skill threshold (L17), default country list (L20), country keywords, technology vocabulary (L73), sponsorship phrases (L83, L89), 11 country resume profiles (`Domain/Entities/CountryProfile.cs`), site selectors (`Worker/Browser/sites.json`) |

### 3.5 Web routes

`Web/src/app/app.routes.ts`: `login`, `signup`, `forgot-password`, and behind the session guard `dashboard`, `jobs`, `jobs/:id`, `jobs/:id/interview-prep`, `interview-prep`, `approvals`, `applications`, `emails`, `profile`, `profile/import` (PR 1), `activity`, `help`, `settings`.

### 3.6 Data files

Under the data directory: `account.json`, `candidate.json`, `candidate-facts.json`, `jobs.json`, `applications.json`, `approvals.json`, `receipts.json`, `resumes.json`, `emails.json`, `agent-runs.json`, `application-packages.json`, `submissions.json`, `audit.json`, `settings.json`, `job-search-preferences.json`, `google-oauth.json`, `google-token.json`, `secrets.json`, and the folders `keys/`, `logs/`, `resumes/` and `backups/`. `backups/` holds a `pre-import-<time>` folder for each data import and, since PR 1, a `pre-fact-review-<time>` folder with the facts file as it was before automatically verified facts were reset (section 10.4).

## 4. Capability matrix

### 4.1 Candidate profile and evidence (plan 4.1)

Status after Phase 1, PR 1. Rows marked PR 1 changed since the baseline; section 10 has the details.

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Profile: name, role, company | Implemented | `Application/Features/CandidateProfileService.cs`, `Api/Endpoints/CandidateProfileEndpoints.cs`. `Application.Tests · CandidateProfileServiceTests` | Timestamps are not persisted and `Version` is always empty (`Infrastructure/Persistence/CandidateProfileDocument.cs`). |
| Manual facts: add, verify, revoke, delete, each audited | Implemented | `Domain/Entities/CandidateFact.cs`, `Application/Features/CandidateFactService.cs`, `Api/Endpoints/CandidateFactEndpoints.cs`. `Application.Tests · CandidateFactServiceTests` (PR 1), `Api.Tests · ApprovalFirstWorkflowTests.FullPipeline_RequiresApprovalBeforeExecution_AndIsIdempotent` | No edit, reject or merge. |
| Only verified facts reach matching, discovery, tailoring and form answers | Implemented | `CandidateFactService.ListVerifiedAsync` is the only source used by `Agents/AgentOrchestrator.cs`, `JobDiscoveryService.cs` and `ApplicationSubmissionService.cs`. PR 1: it returns only facts for which `CandidateFact.IsTrusted()` holds, so a document fact that a file marks verified without naming a user is left out as well (`Application.Tests · CandidateFactServiceTests.ADocumentFactMarkedVerifiedWithoutAUser_IsNotUsed_WhetherOrNotTheMigrationHasRun`). `Api.Tests · ResumeImportApiTests.ImportedFacts_StayOutOfMatchingDiscoveryAndFormAnswers_UntilTheUserVerifiesThem`; `Application.Tests · FactVerificationGuardTests` fails the build if any code outside `CandidateFactService` verifies a fact. | |
| CV import from DOCX and PDF | Implemented (PR 1; was **Risky**) | `Application/Features/ResumeAnalysisService.cs` (`PreviewAsync`, `ConfirmAsync`), `ResumeTextExtractor.cs`, `ResumeEvidenceLocator.cs`, `Api/Endpoints/ResumeImportEndpoints.cs`. `Application.Tests · ResumeAnalysisServiceTests`, `ResumeTextExtractorTests`, `ResumeEvidenceLocatorTests`; `Api.Tests · ResumeImportApiTests` (Word and PDF) | A PDF is read as text lines, so a resume laid out in columns can give lines in an odd order and coarser proposals. A proposed item cannot be edited before it is accepted. |
| Provenance for each fact | Implemented (PR 1; was Partial) | `Domain/Entities/FactProvenance.cs`; `CandidateFact.Provenance` keeps the last 10 source documents. `Domain.Tests · CandidateFactTests` | Facts typed in by hand and facts imported by earlier versions have none. |
| Import preview, duplicate detection, conflict handling | Implemented (PR 1; was Missing) | `ResumeAnalysisService.cs`, `Web/src/app/features/profile/resume-import.component.ts` | A duplicate is the same fact type and name (ignoring case and spacing). Near-duplicates such as "ASP.NET" and "ASP.NET Core" are not merged. |
| Review of facts imported by earlier versions | Implemented (PR 1) | `Application/Features/AutoVerifiedFactMigration.cs`. `Application.Tests · AutoVerifiedFactMigrationTests`, `IntegrationTests · CandidateFactStoreCompatibilityTests`, `Api.Tests · ResumeImportApiTests.Start_PutsFactsVerifiedWithoutTheUserBackToUnverified_AndLeavesEverythingElseAlone` and `WhenTheStoredFactsCannotBeTidiedUp_TheApplicationStillStarts_AndUsesNoFactTheUserDidNotVerify` | Decision D1 was applied as recommended; confirm it. |
| LinkedIn content as a profile source | Missing | Only a profile URL is stored (`JobSearchPreferences.LinkedInProfileUrl`); it is used as a form answer. Since PR 1, a URL found in the CV is stored only when the user accepts it in the import review. | |
| GitHub and portfolio as a profile source | Missing | | |
| Neutral first run | Implemented | No seeding code. `Api.Tests · ApprovalFirstWorkflowTests.FirstRun_StartsWithoutProfileOrVerifiedFacts` | Author-specific strings remain (R21). |

### 4.2 Job discovery (plan 4.2)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Manual entry and import preview from a URL | Implemented | `Api/Endpoints/JobEndpoints.cs`, `Infrastructure/Jobs/HttpJobPostingFetcher.cs`. `IntegrationTests · HttpJobPostingFetcherTests` (10 tests) | |
| Capture from the visible browser and saved searches, one page at the user's request | Implemented | `Api/Endpoints/SubmissionEndpoints.cs` (`/api/browser/*`), `Worker/Browser/BrowserSessionManager.cs`, `Worker/Browser/JobLinkFilter.cs`. `Api.Tests · BrowserEndpointsTests`, `Worker.Tests · JobLinkFilterTests` | Saved searches may point at LinkedIn or Indeed result pages (R10). |
| Source abstraction with three adapters | Partial | `Application/Abstractions/IJobDiscoverySource.cs`, `Infrastructure/Jobs/*JobDiscoverySource.cs` | Adapters are untested, always on, with hard-coded boards and no limit on response size or concurrency (R13). |
| Filter, rank, de-duplicate, import | Partial | `Application/Features/JobDiscoveryService.cs`. `Application.Tests · JobDiscoveryServiceTests`, `Api.Tests · JobDiscoveryApiTests.DiscoverEndpoint_ReturnsOnlyImportedUkEuSponsoredJobs` | Sponsorship is always required and the skill threshold is fixed (R6). De-duplication compares the raw URL, or title, company and location (L368). |
| Source status and failure visibility | Partial | Result carries source names and free-text notes | A failing board is logged and skipped; the user is not told (R13). |
| Editable preferences | Partial | `GET` and `PUT /api/settings/job-search-preferences`. `IntegrationTests · JsonJobSearchPreferencesProviderTests` | No role aliases, city or region, language, seniority, salary range, sponsorship mode, freshness or source selection. Saving twice merges the roles (R11). |
| Sponsorship evidence | **Risky** | `Domain/Entities/JobEvidence.cs` (`UNKNOWN`, `MENTIONED`, `EXCLUDED`), `JobDiscoveryService.EvaluateSponsorship` (L358). `Application.Tests · ApplicationPackageServiceTests.Sponsorship_IsUnknown_WhenPostingIsSilent_AndKeepsMatchedPhrase` | A refusal can be read as an offer, relocation counts as sponsorship, no snippet or URL is kept, and the user cannot correct the status (R6). |
| Language, work mode, seniority and salary from the posting | Missing | Work mode is a keyword bonus only. Seniority exists in `JobAnalysis.SeniorityLevel`. | |
| External ID, canonical URL, posted date, first and last seen, stale handling | Missing | `DiscoveredJobPosting.ExternalId` and `PostedAt` are parsed, then dropped. | |
| Discovery runs only when the user asks | Implemented | No hosted services exist; discovery starts from `POST /api/jobs/discover`. | |
| Jobs list | **Risky** | `JobEndpoints.cs` L17–L23, `Web/src/app/features/jobs/jobs.component.ts` L256 | Hides jobs without a sponsorship mention (R5). |

### 4.3 Job fit ranking (plan 4.3)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Discovery ranking | Partial | `JobDiscoveryService.Rank` (L228–L244) adds points for skills, role, preferences, sponsorship, country and work mode, and builds reasons. | Score and reasons are neither stored nor returned. |
| Match score for a job | **Risky** | `Agents/Tools/Tools.cs` `MatchJobTool` (L36–L52). `Agents.Tests · ToolRobustnessTests.MatchJobTool_AcceptsDecimalAndStringScores` | The score comes from the LLM (R8). No breakdown, weights or version. |
| Preferred-country bonus | Implemented | `CountryProfiles.BoostForPreferredCountry`. `Domain.Tests · PreferredCountryBoostTests` | |
| Thresholds the user can choose | Partial | `Runtime:QualificationThreshold` in configuration | Not editable in the app. The discovery threshold is a constant. |
| Reasons shown to the user | Partial | Job detail shows the match reason and matched and missing skills. | Discovery reasons are not shown. |
| Separate fit score and ATS score | Missing | | |

### 4.4 LinkedIn audit and 4.5 GitHub and portfolio review (plan 4.4, 4.5)

Both are **Missing**. There is no code that reads, scores or rewrites LinkedIn profile content, and none that reads GitHub or a portfolio site. Nothing in the repository logs in to LinkedIn or edits a profile. LinkedIn appears only as a stored profile URL, an outbound search link in interview prep, a site adapter for application forms and a possible saved-search target (R10).

### 4.6 Resume tailoring and ATS (plan 4.6)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Master resume is read-only; tailored output is a copy | Implemented | `ResumeAutomation/Word/OpenXmlResumeDocumentService.cs`, `ExecuteApprovedActionCommand.ApplyResumeAsync`. `IntegrationTests · OpenXmlResumeDocumentServiceTests`, `Application.Tests · ExecuteApprovedActionCommandTests.Live_WithAnExistingMaster_WritesTheTailoredCopy` | |
| Proposed edits linked to evidence | **Risky** | `Tools.cs` `CustomizeResumeTool` (L79–L98) | Edits with no evidence are accepted (R3). |
| Accept or reject each edit | Missing | The approval covers the whole version. | |
| Before and after preview | Partial | Per-change before and after on the job page; text preview of the tailored copy with a template check (`ResumeService.PreviewAsync`). `IntegrationTests · OpenXmlTemplateFidelityCheckerTests` | No side-by-side document comparison. |
| Cover letter from verified facts | Partial | `Tools.cs` `GenerateCoverLetterTool` (L108) sends up to 40 verified fact names. | The output is not checked against the facts. |
| Cover letter as a document, approval-gated | Implemented | `GENERATE_COVER_LETTER` in `ExecuteApprovedActionCommand`. `IntegrationTests · CoverLetterWriterTests` | |
| ATS keyword estimate | Missing | | |
| Country conventions | Partial | `Domain/Entities/CountryProfile.cs` (11 countries), `CountryResumeAdvisor.cs`. `Domain.Tests · CountryProfileTests`, `CountryResumeAdvisorTests` | Built in, not configurable, and prescriptive about photo, date of birth and nationality. |
| Choice of resume file for a job | Implemented | `Application/Features/ResumeSelector.cs`. `Application.Tests · CoverLetterSelectionTests` | `RoleResumePaths` cannot be set from the app. |
| PDF export | Implemented | `ResumeAutomation/Word/OfficeDocumentExporter.cs` (needs Word or LibreOffice). `IntegrationTests · OfficeDocumentExporterTests` | |
| Golden-file tests | Partial | Formatting tests build their fixtures in code. | No stored golden documents. |

### 4.7 Applications, outreach and interviews (plan 4.7)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Application state machine with history | Implemented | `Domain/Entities/JobApplication.cs` (16 states). `Domain.Tests · JobApplicationStateMachineTests`, `JobApplicationFollowUpTests` | |
| Pipeline view | Partial | `Web/.../applications/applications.component.ts`: a list with a status selector | No Kanban board. The selector offers every status; the API rejects invalid moves with 409. |
| Timeline | Partial | Status transitions only | |
| Recruiter contact with its source, never guessed | Implemented | `RecruiterContact.Create`, `JobService.SetRecruiterContactAsync`. `Api.Tests · ApprovalFirstWorkflowTests.RecruiterEmail_RequiresARecordedContact_AndNeverGuessesOne` | |
| Follow-up reminders and drafts | Implemented | `JobApplication.ScheduleFollowUp`, `Application/Features/FollowUpDraftService.cs` (fixed template). `Application.Tests · FollowUpDraftServiceTests` | The user starts the draft; nothing is proposed when a reminder falls due. |
| Interview preparation | Partial | `Application/Features/InterviewPrepService.cs` builds outbound links. `Application.Tests · InterviewPrepServiceTests` | No questions or answer outlines. |
| Offer tracker | Missing | | |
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
| Funnel, response rates, dismissal reasons, sample-size labels | Missing | | |
| Telemetry | None | No application telemetry exists. | Angular CLI usage analytics are enabled for developers (R24). |

### 4.9 Cross-cutting (plan 3, 7, 8)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Approvals: payload hash, expiry, single use, mode binding, invalidation on change | Implemented | `Domain/Entities/ApprovalRequest.cs`, `ApprovalService.cs`, `ExternalActionGuard.cs`, `ExecuteApprovedActionCommand.cs`. `Domain.Tests · ApprovalRequestTests`, `Application.Tests · ExternalActionGuardTests`, `ExecuteApprovedActionCommandTests` | Expiry and supersede are logged but not audited. |
| Agents can only propose | Implemented | `Agents/Tools/ToolFramework.cs` `ToolRegistry.Get`. `Agents.Tests · DemoLlmProviderTests.HighRiskTools_CannotBeResolvedByAgents` | |
| DEMO, DRY_RUN and LIVE modes | Implemented | `Application.Tests · ExecuteApprovedActionCommandTests.DryRun_RecordsTheApproval_WithoutWritingADocument`, `ExternalActionGuardTests.Blocks_ModeMismatch_DemoApprovalCannotRunLive` | |
| Local account and sessions | Partial | `Application/Features/LocalAuthenticationService.cs`: PBKDF2-SHA512 with 210,000 iterations, 8-hour sessions in memory. `Api.Tests · ApprovalFirstWorkflowTests.ResetPassword_WithWrongCurrentPassword_IsRejected` | R12. |
| Host header filtering | **Risky** | `Api/appsettings.json` L48 | R4. |
| Server-side request forgery protection for URL import | Implemented | `HttpJobPostingFetcher.cs` (`IsPublicAddress` L97, `ConnectToPublicAddressAsync` L127, 2 MB limit). `IntegrationTests · HttpJobPostingFetcherTests` | |
| Secrets at rest and in logs | Implemented | `Infrastructure/Persistence/DataProtectionSecretStore.cs`, `JsonRuntimeSettingsProvider.cs`, `Infrastructure/Google/JsonGoogleOAuthSettingsProvider.cs`, `Logging/LogRedactor.cs`. `Api.Tests · ApprovalFirstWorkflowTests.GoogleOAuthSettings_DoNotReturnOrPersistTheClientSecretInPlainText`, `IntegrationTests · JsonRuntimeSettingsProviderTests` | |
| JSON storage: versioned envelope, atomic replace, backup, quarantine | Implemented | `Infrastructure/Persistence/JsonFileStore.cs`. `IntegrationTests · JsonFileStoreTests`, `JsonFileStoreRecoveryTests` | No migration mechanism. `audit.json` grows without limit (R22). |
| Backup and restore | Partial | `Infrastructure/Persistence/DataPortabilityService.cs`. `IntegrationTests · DataPortabilityServiceTests` | Two data files are left out (R15). |
| Logging and correlation ids | Implemented | `src/ArvindJobHunter.Logging`. `Logging.Tests` (42 tests) | |
| LLM providers: offline Demo and any OpenAI-compatible endpoint | Partial | `Agents/Llm/*`. `Agents.Tests · DemoLlmProviderTests` | No retries, no schema-validated output, no prompt versions, no token or cost record on the run. |
| Untrusted content in prompts | Partial | `Tools.cs` `Prompts.Guardrail`; matched skills are filtered against verified facts. PR 1: resume import uses a model's answer only to find text in the resume and proposes that text (`ResumeEvidenceLocator.cs`), so nothing a model writes can be stored. | Free text returned by the model for resume edits and letters is not validated. |
| Personal data sent to the LLM | Partial | `ResumeAnalysisService.cs` (`ExtractWithModelAsync`), `Tools.cs` L87–L90 | R14. Since PR 1 nothing is sent on upload; the import page names the provider before the user starts the read. |
| API conventions | Partial | Authentication on all but 9 endpoints; OpenAPI in Development | Three error shapes; data annotations on contracts are not enforced; several endpoints return domain records. |
| Deterministic time | Missing | Only the logger and, since PR 1, the import preview store (`ResumeImportPreviewStore.cs`) use `TimeProvider`. | |
| Health and diagnostics | Partial | `GET /health` returns a fixed payload. | No dependency checks. |
| CI | Added in Phase 0 | `.github/workflows/ci.yml` | `main` is a protected branch on GitHub. No workflow existed, so no check could be required; make the new ones required once they have run. |
| Packaging | Missing | Launcher scripts start three development processes. | |

## 5. Risky or incorrect behaviour

Ordered by impact on the product's promise that nothing untrue or unapproved leaves the machine.

### High

**R1. CV import marks extracted facts verified.** `ResumeAnalysisService.cs` L92 calls `SetVerification(true)` on every fact produced by the LLM or by heuristics. Those facts immediately feed matching, discovery, tailoring and application forms. With the default Demo provider, some of them are wrong (section 6). **Fixed in Phase 1, PR 1** (section 10).

**R2. CV import overwrites the profile and replaces earlier CV facts.** It writes the extracted name, role and company over the saved profile (L49) and deletes every fact whose source is `RESUME` before creating new ones (L52–L55). Observed: a fact the user had marked unverified came back verified on the next upload, and a hand-edited profile was overwritten. **Fixed in Phase 1, PR 1** (section 10).

**R3. Resume edits without evidence are accepted, and the Demo provider invents text.** `CustomizeResumeTool` removes evidence references that do not name a verified fact but keeps the edit even when none remain (`Tools.cs` L93–L96). `DemoLlmProvider.ProposeResumeChanges` writes "verified experience in modern .NET technologies" when there are no matched skills (L87). When the resume has no paragraph longer than 60 characters, it rewrites a stock sentence or the prompt's own instruction line instead (L86). Observed on an empty install: one proposed edit with no evidence whose text began with the prompt instruction, an approval requested for it, and a cover letter reading "My verified experience includes , which aligns directly with your requirements". Phase 1 for the guard, Phase 4 for the full evidence map.

**R4. Host filtering is off.** `AllowedHosts` is `*` (`Api/appsettings.json` L48) and a request with `Host: evil.example` is served. A web page whose domain is re-pointed at 127.0.0.1 can therefore call the anonymous endpoints: create the account before the user does, guess passwords within the rate limit, or write to the log. Phase 1.

### Medium

**R5. The Jobs list hides jobs.** `GET /api/jobs` returns only jobs in a target country whose text matches a sponsorship phrase unless `?all=true` is passed (`JobEndpoints.cs` L17–L23), and the Jobs page never passes it (`jobs.component.ts` L256). Observed: a job added by hand for "Berlin, Germany" was saved and then absent from the listing the Jobs page uses. The Dashboard, Applications and Interview prep pages do pass `all=true`, so such a job stays reachable only indirectly, through the job picker on the Interview prep page. Phase 2, or Phase 1 if you prefer (decision D6).

**R6. Sponsorship logic is hard-coded and overstates.** Discovery always requires sponsorship (`JobDiscoveryService.cs` L224), and `ApplicationPackageService.cs` L110 blocks any job that excludes it. The classifier matches fixed phrases: 16 positive (L83–L87) and 5 negative (L89–L92). Measured against the baseline code:

| Posting text | Classified as |
|---|---|
| "We offer visa sponsorship for this role." | `MENTIONED` |
| "We do not provide visa sponsorship for this role." | `MENTIONED`: a refusal read as an offer |
| "Relocation package available for candidates moving within Germany." | `MENTIONED`: relocation is not sponsorship |
| "We are not able to sponsor visas." | `UNKNOWN` |
| "Sponsorship is not available." | `UNKNOWN` |
| "Unfortunately we cannot sponsor work permits." | `EXCLUDED` |

A job classified `MENTIONED` is imported by discovery and shown in the Jobs list. Phase 2.

**R7. Preferences and certifications are guessed from keywords.** `DetectPreferences` (`ResumeAnalysisService.cs` L229–L235) creates a preference fact for each of "Remote", "UK", "Europe", "Visa Sponsorship", "Relocation" and others that appears anywhere in the CV. `IsCertificationLine` (L257) treats up to three lines that mention "cert", "aws", "azure" or "scrum" as certifications. Both fill in when the model returns none, and R1 then verifies them. **Fixed in Phase 1, PR 1** (section 10): both scans are gone, and a certification or preference is proposed only from a section with that heading.

**R8. The match score is produced by the LLM.** `MatchJobTool` asks the model for the score and clamps it (`Tools.cs` L50). With a real provider the same job can score differently on each run. Phase 2.

**R9. Gmail read access is requested but unused.** The OAuth scope list includes `gmail.readonly` (`GoogleOAuthService.cs` L39) and four read endpoints exist (`ReadModelEndpoints.cs` L283), but the web app calls none of them. `docs/gmail-integration.md` used to say the mailbox is never read; it now states what the code does. Decision D4.

**R10. Automation on LinkedIn and Indeed.** `Worker/Browser/sites.json` defines form adapters for both; they are off by default (`SiteSettings.Defaults`). The form filler imitates a person's typing rhythm (`JobSiteAdapters.cs` L46, L147), and the user guide suggests LinkedIn and Indeed result pages as saved searches, which reads job links from a page behind the user's login. The plan forbids scraping these sites and working around anti-bot controls. Decision D5.

**R11. Saving preferences twice merges the roles.** The Settings page shows roles joined by commas (`settings.component.ts` L432) but splits only on new lines when saving (L461). After the second save, "Backend Engineer, .NET Developer" is one role. Phase 2.

**R12. Authentication gaps.** `POST /api/auth/setup` creates the account and is not rate limited (`AuthEndpoints.cs` L17). Sign-up and password reset are logged but not written to the audit trail. "Forgot password" requires the current password, so a forgotten password cannot be recovered. Phase 1.

**R13. Discovery failures are invisible and adapters are untested.** Each adapter catches a failing board, logs it and continues, so the result looks complete. Responses are read whole with no size limit. Phase 2.

**R14. CV text goes to the configured LLM without notice.** The first 8,000 characters, including contact details, are sent on upload (`ResumeAnalysisService.cs` L104–L114), and each "Prepare application" sends the text of every paragraph of the master resume (`Tools.cs` L87–L90). The provider is chosen independently of the execution mode, so with a cloud provider this text leaves the machine in DEMO and DRY_RUN as well. Phase 1: say so before upload and offer heuristics only. **Partly addressed in PR 1:** an upload no longer sends anything, and the import page says which provider will read the resume before the user starts the read. Still open: the same notice before "Prepare application", and a switch to read with the built-in rules only while a provider is configured (task 21).

**R15. Backups omit two data files.** `DataPortabilityService.ExportableFiles` (L21) lacks `job-search-preferences.json` and `submissions.json`. Phase 1.

### Low

**R16.** Worker browser tests pass without running when Chromium is absent, and the PDF export test does the same when neither Word nor LibreOffice is installed (section 2.2).

**R17.** The smoke test assumed seeded data. Fixed in Phase 0.

**R18.** NuGet restore inherits machine-level feeds (section 2.2).

**R19.** npm advisories in build tooling (section 2.3).

**R20.** A Worker log file is tracked in this public repository: `src/ArvindJobHunter.Worker/logs/jobhunter-worker-2026-10-09.md` contains a machine name and local paths. `.gitignore` already excludes `**/logs/`; the file predates the rule.

**R21.** Author-specific strings remain: "Healthcare", "DICOM" and "Medical Imaging" in the Demo provider's skill list (`DemoLlmProvider.cs` L15), the fallback sentences in R3, the owner's name and LinkedIn URL in test fixtures (`Api.Tests · LoggingAndRegressionTests`, `Agents.Tests · DemoLlmProviderTests`, `Application.Tests · CandidateProfileServiceTests`, `IntegrationTests · JsonJobSearchPreferencesProviderTests`), and the placeholder `Arvind-Resume.docx` (`settings.component.ts`). PR 1 rewrote `Application.Tests · ResumeAnalysisServiceTests` with a fictional candidate, and the Demo provider no longer answers "Candidate" and "Software Engineer" when a resume gives no name or title.

**R22.** `audit.json` is rewritten in full for every event and never trimmed (`Infrastructure/Persistence/JsonAuditStore.cs`).

**R23.** Stale strings and unused code: the `/health` payload says `phase-3-approval-first-core` (`Program.cs` L114); `SubmitApplicationTool` describes itself as "Disabled in this build" (`Tools.cs` L152); `ArvindJobHunter.Api.http` calls `/weatherforecast`; `ISiteSettingsProvider` and `IDocumentExporter.TryConvertPdfToDocxAsync` have no callers; the Worker's `/resume/export-pdf` is not used by the API.

**R24.** `angular.json` enables Angular CLI usage analytics (`cli.analytics`). This affects developers running `ng`, not users of the app.

**R25.** `Arvind/external-templates` (on `origin`) and the local branch `Arvind/trust-sprint-1` point at the same commit, `5955256`, which moves every component template and style into separate files. 61 files differ from `main`; the work is not merged and has no pull request, and merging it into `main` today already produces two conflicts. Every further Angular change on `main` adds to them. Decision D2.

**R26.** The web app loads its text font and its icons from Google Fonts at run time (`Web/src/styles.scss` L6). Every page load therefore contacts Google, and without a connection the icons render as their names. Bundling the two fonts removes both effects.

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
- The Help Center text in `Web/src/app/features/help/help-content.ts` is source code and was not changed. One entry is inaccurate: it says the execution mode controls "whether the app stays offline" (L126–L128), but the mode only decides what executing an approved action does (R14). It is on the Phase 1 list.

Where a historical record disagrees with this document, this document is current.

## 8. Proposed Phase 1 task list

Phase 1 is the plan's "trust and security foundation". Each group below is one pull-request-sized change.

**A. Facts are verified only by the user.** Done in PR 1 (section 10), except the fact-editing endpoint in item 4.

1. `Domain/Entities/CandidateFact.cs`: add the optional `Provenance` record. *Done.*
2. `Application/Features/ResumeAnalysisService.cs`: replace `AnalyzeAndSaveAsync` with `PreviewAsync` and `ConfirmAsync` as designed in section 6; remove the automatic verification, the delete loop, the profile overwrite and the keyword scans. *Done.*
3. `Contracts/Api`: add `ResumeImportPreviewResponse`, `ConfirmResumeImportRequest` and a `CandidateFactResponse` that includes provenance. *Done.*
4. `Api/Endpoints/ReadModelEndpoints.cs`: the upload returns the preview. `Api/Endpoints/CandidateFactEndpoints.cs`: add the confirm endpoint and `PUT {id}` to edit a fact, which resets its verification. *Done differently: the upload only stores the file, and preview and confirm are two endpoints under `/api/candidate-profile/import`. `PUT {id}` is not part of PR 1.*
5. Migration for facts verified by earlier versions, according to decision D1. *Done, following the recommendation.*
6. Web: after an upload, `settings.component.ts` shows what was proposed and links to the review; `profile.component.ts` shows source and excerpt and adds a "needs review" filter; `models.ts` and `api.service.ts` follow the contracts. *Done; the review is its own page, `profile/import`.*
7. The tests listed in section 6, plus Vitest specs for the two components. *Done.*

**B. Generated content needs evidence**

8. `Agents/Tools/Tools.cs`: `CustomizeResumeTool` drops an edit whose evidence list is empty after filtering; `GenerateCoverLetterTool` fails cleanly when there are no verified facts.
9. `Agents/AgentOrchestrator.cs`: no resume version and no approval request when no edit survives.
10. `Agents/Llm/DemoLlmProvider.cs`: remove the invented fallback text, and stop `ParseSections` from reading the instruction at the end of a prompt as content.
11. `Agents.Tests`: a test for each of the three.

**C. Neutral onboarding**

12. Remove the strings listed in R21 and remove the tracked log file (R20).
13. Sample data, according to decision D3.

**D. Account and host hardening**

14. `Application/Features/LocalAuthenticationService.cs`: issue a one-time recovery code at sign-up, store only its hash in `account.json`, and accept either the current password or the code for a reset.
15. Audit `ACCOUNT_CREATED`, `PASSWORD_RESET` and `PASSWORD_RESET_REJECTED`.
16. `Api/Endpoints/AuthEndpoints.cs`: rate limit `setup`.
17. `Api/appsettings.json`: `AllowedHosts` becomes `localhost;127.0.0.1;[::1]`. The Worker rejects other hosts as well.
18. Web: `signup.component.ts` shows the recovery code once; `forgot-password.component.ts` accepts it.
19. `Api.Tests`: a spoofed `Host` header is rejected; `setup` is rate limited; a reset writes an audit event; a wrong recovery code is rejected.

**E. Data handling**

20. `Infrastructure/Persistence/DataPortabilityService.cs`: export and import `job-search-preferences.json` and `submissions.json`, with tests.
21. Tell the user, before a CV upload and before an application is prepared, that CV text is sent to the configured LLM, and offer extraction by heuristics only (R14). Correct the Help Center entry that says DEMO mode keeps the app offline (`help-content.ts` L126–L128).
22. Review the discovery adapters and the LLM base URL against the URL-import protections, and record the result here.

**F. Housekeeping, if approved**

23. `npm audit fix`, and replace `@angular-devkit/build-angular` with `@angular/build`; then make the npm audit step in CI blocking.
24. `nuget.config` according to decision D7.
25. Bundle the Inter and Material Symbols fonts with the web app instead of loading them from Google Fonts (R26).

Phase 1 is done when no extracted fact can become verified without a user action, a fresh install contains nobody's data, and every test passes.

## 9. Decisions needed before Phase 1

| # | Question | Recommendation |
|---|---|---|
| D1 | Facts that earlier versions verified automatically: reset them to unverified, or leave them? | Reset them and show a review prompt. Leaving them keeps unconfirmed claims in use. **PR 1 was built on this recommendation** (section 10.4); say so if you want the other option. |
| D2 | Should Phase 1 build on `main` or on `Arvind/external-templates`? | Merge `Arvind/external-templates` into `main` first, then branch from `main`. **Not decided yet.** PR 1 was built on the Phase 0 branch, which has inline templates, and changes three components that the other branch also changes (section 10.6). |
| D3 | Sample data for trying the app: none, or an explicit "load sample workspace" action? | An explicit action whose facts are labelled as samples. Never loaded automatically. |
| D4 | Gmail read access (`gmail.readonly` and four endpoints): remove it, or keep it for reply tracking in Phase 5? | Remove it now and request it again when a feature needs it. |
| D5 | LinkedIn and Indeed form adapters, typing that imitates a person, and saved searches on their result pages: keep, restrict or remove? | Remove the two adapters and the typing imitation, and stop recommending those sites for saved searches. Keep the generic adapter for company career sites. |
| D6 | Show every job in the Jobs list with sponsorship as a badge and a filter: now or in Phase 2? | Phase 1. It is a small change and jobs currently disappear. |
| D7 | Add `<clear />` and package source mapping to `nuget.config`? | Yes, unless a private feed is required for this repository. |
| D8 | Password recovery: one-time recovery code, or current password only? | Recovery code, shown once at sign-up. |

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

Where the implementation differs from section 6:

- **The upload does not return a preview.** It stores the file only, and the preview is a separate request that the user starts. Otherwise the resume would still go to a model at upload, before the user is told (R14).
- **Model wording is never stored.** Section 6 said extracted items are stored with an excerpt. The implementation goes further: the stored text is the resume's, not the model's.
- **Provenance is a history**, not one record: a fact found in two resumes lists both.
- **Trust is decided when facts are read**, not only by the migration (10.1).
- **`PUT facts/{id}` is not included.** A fact still cannot be edited; a wrong one is deleted and added again. It is the remaining part of task 4.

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
| Tailoring still reads the plain text of a Word paragraph | The import reads a paragraph as it shows on the page. "Prepare application" reads the stored text, in which a tab is missing and text deleted with change tracking on is still present. That was so before PR 1 and belongs to group B. |
| Previews are in memory | A preview is lost when the API restarts and after two hours; the user starts the read again. Nothing was saved, so nothing is lost. |
| A data export is trusted as the user's own | Restoring an export restores its facts with the verifications recorded in it. An archive edited by hand to name a verifier would be accepted as verified. This is inherent to a restore; the import already replaces every data file. |
| The guard tests are a tripwire | They match source text, so code written to get round them would pass. They catch the mistakes that are likely, and the behaviour tests cover what they cannot. |
| R14 is only partly closed | No switch yet to read with the built-in rules while a provider is configured, and no notice before "Prepare application" (task 21). |
| Pre-existing display defects were found | A filled `<a pButton>` shows its label in the link colour on the button colour, so "Add a job" on the Dashboard is unreadable. The "Invalid PrimeUI License" badge covers the bottom-right corner of every page. Neither is changed here; the new pages use outlined link buttons and have no bar fixed to the bottom of the window. |

Decisions for you:

1. **D1**: confirm reset-and-review, which PR 1 implements.
2. **D2**: PR 1 changed `profile.component.ts`, `settings.component.ts` and `dashboard.component.ts` with inline templates and added `resume-import.component.ts`. Merging `Arvind/external-templates` later means moving these templates too. Decide the order before more Angular work.
3. **The profile and the resume LinkedIn URL written by uploads in earlier versions**: keep them as they are, or clear the stored URL so that it has to be accepted in an import review?
4. **Fact editing** (`PUT facts/{id}`): include it in the next PR, or leave it out of Phase 1?
5. **Strictness**: keep the section rule for certifications and preferences, the whole-line rule and the ruling-out rule as they are, or relax one of them? Each leaves some true statements for the user to add by hand; relaxing one shows more proposals, still unverified and still for review. In the other direction: with a model, should a current company be proposed only from a line whose dates say that the job goes on, as the built-in rules require?
