# Implementation status

Phase 0 rebaseline of the repository against the [Global Career Agent plan](GLOBAL_CAREER_AGENT_COPILOT_IMPLEMENTATION_PLAN.md). Every status below was checked against source, tests or a live run. Nothing is taken from older documentation.

| | |
|---|---|
| Baseline commit | `808da83` on `main` ("Arvind/analyze all jobs (#14)") |
| Measured | 21–23 November 2026 on Windows 11, .NET SDK 10.0.402, Node 24.18.1, npm 11.16.0 |
| Scope | 10 source projects, 7 test projects, the Angular app, scripts and docs |

**Reading the references.** Code paths are relative to `src/ArvindJobHunter.<Project>/`, so `Application/Features/JobService.cs` means `src/ArvindJobHunter.Application/Features/JobService.cs`. Tests are written `Suite · Class.Method`, where the suite is a project under `tests/` (`Api.Tests` is `tests/ArvindJobHunter.Api.Tests`). Line numbers (`L92`) refer to the baseline commit.

**Status words.**

- **Implemented**: works as the plan describes and is covered by tests.
- **Partial**: exists, but is narrower than the plan.
- **Missing**: no code.
- **Risky**: exists, but breaks a product rule or its own documentation. It needs a change, not an extension.

## 1. Summary

1. **The baseline is green.** 312 .NET tests and 28 Vitest tests pass, and the full solution builds, including the Worker and the Angular app. The only build failure is caused by a NuGet feed configured on the development machine, not by the repository (section 2.2).
2. **The approval-first kernel is implemented and well tested.** Approvals are bound to a payload hash, an action, a mode and an expiry. They are consumed once, and every execution goes through `ExecuteApprovedActionCommand` and `ExternalActionGuard`.
3. **The trust gap named in the plan is real, and wider than one line.** CV import marks extracted facts verified, overwrites the profile, deletes earlier CV facts, and turns keywords found in the CV into verified preferences. A nine-line sample CV produced ten verified facts, two of them certifications the CV does not contain (section 6).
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

96 endpoints in `Api/Endpoints/*.cs` and `Api/Program.cs`. 87 require a session token; 9 are anonymous. The OpenAPI document is served in Development only.

| Group | Count | Endpoints |
|---|---|---|
| `/api/auth` (anonymous) | 6 | `GET status`, `POST setup`, `POST signup`, `POST reset-password`, `POST login`, `POST logout`. `signup`, `reset-password` and `login` are limited to 10 requests a minute per address; `setup` is not. |
| `/api/candidate-profile` | 2 | `GET`, `PUT` |
| `/api/candidate-profile/facts` | 5 | `GET`, `POST`, `POST {id}/verify`, `POST {id}/invalidate`, `DELETE {id}` |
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

`Web/src/app/app.routes.ts`: `login`, `signup`, `forgot-password`, and behind the session guard `dashboard`, `jobs`, `jobs/:id`, `jobs/:id/interview-prep`, `interview-prep`, `approvals`, `applications`, `emails`, `profile`, `activity`, `help`, `settings`.

### 3.6 Data files

Under the data directory: `account.json`, `candidate.json`, `candidate-facts.json`, `jobs.json`, `applications.json`, `approvals.json`, `receipts.json`, `resumes.json`, `emails.json`, `agent-runs.json`, `application-packages.json`, `submissions.json`, `audit.json`, `settings.json`, `job-search-preferences.json`, `google-oauth.json`, `google-token.json`, `secrets.json`, and the folders `keys/`, `logs/`, `resumes/` and `backups/`.

## 4. Capability matrix

### 4.1 Candidate profile and evidence (plan 4.1)

| Capability | Status | Evidence | Gap |
|---|---|---|---|
| Profile: name, role, company | Implemented | `Application/Features/CandidateProfileService.cs`, `Api/Endpoints/CandidateProfileEndpoints.cs`. `Application.Tests · CandidateProfileServiceTests` | Timestamps are not persisted and `Version` is always empty (`Infrastructure/Persistence/CandidateProfileDocument.cs`). |
| Manual facts: add, verify, revoke, delete, each audited | Implemented | `Domain/Entities/CandidateFact.cs`, `Application/Features/CandidateFactService.cs`, `Api/Endpoints/CandidateFactEndpoints.cs`. Exercised by `Api.Tests · ApprovalFirstWorkflowTests.FullPipeline_RequiresApprovalBeforeExecution_AndIsIdempotent` | No edit, reject or merge. `CandidateFactService` has no tests of its own. |
| Only verified facts reach matching, discovery, tailoring and form answers | Implemented | `CandidateFactService.ListVerifiedAsync` is the only source used by `Agents/AgentOrchestrator.cs` (L78, L200), `JobDiscoveryService.cs` (L97, L322) and `ApplicationSubmissionService.cs` (L110) | No test asserts that an unverified fact is ignored. |
| CV import from DOCX and PDF | **Risky** | `Application/Features/ResumeAnalysisService.cs`. `Api.Tests · LoggingAndRegressionTests.MasterResumeUpload_KeepsTheConfiguredLlmProviderAndApiKey` | Auto-verifies, overwrites the profile, deletes earlier CV facts. See section 6. |
| Provenance for each fact | Partial | `CandidateFact.SourceType` (`MANUAL` or `RESUME`) and `SourceReference` (file name or free text) | No document identity, location, excerpt, extraction method or source history. |
| Import preview, duplicate merge, conflict handling | Missing | | |
| LinkedIn content as a profile source | Missing | Only a profile URL is stored (`JobSearchPreferences.LinkedInProfileUrl`); it is used as a form answer. | |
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
| Untrusted content in prompts | Partial | `Tools.cs` `Prompts.Guardrail`; matched skills are filtered against verified facts. | Free text returned by the model is not validated. |
| Personal data sent to the LLM | Partial | `ResumeAnalysisService.cs` L107, `Tools.cs` L87–L90 | R14. |
| API conventions | Partial | Authentication on all but 9 endpoints; OpenAPI in Development | Three error shapes; data annotations on contracts are not enforced; several endpoints return domain records. |
| Deterministic time | Missing | Only the logger uses `TimeProvider`. | |
| Health and diagnostics | Partial | `GET /health` returns a fixed payload. | No dependency checks. |
| CI | Added in Phase 0 | `.github/workflows/ci.yml` | `main` is a protected branch on GitHub. No workflow existed, so no check could be required; make the new ones required once they have run. |
| Packaging | Missing | Launcher scripts start three development processes. | |

## 5. Risky or incorrect behaviour

Ordered by impact on the product's promise that nothing untrue or unapproved leaves the machine.

### High

**R1. CV import marks extracted facts verified.** `ResumeAnalysisService.cs` L92 calls `SetVerification(true)` on every fact produced by the LLM or by heuristics. Those facts immediately feed matching, discovery, tailoring and application forms. With the default Demo provider, some of them are wrong (section 6). Phase 1.

**R2. CV import overwrites the profile and replaces earlier CV facts.** It writes the extracted name, role and company over the saved profile (L49) and deletes every fact whose source is `RESUME` before creating new ones (L52–L55). Observed: a fact the user had marked unverified came back verified on the next upload, and a hand-edited profile was overwritten. Phase 1.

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

**R7. Preferences and certifications are guessed from keywords.** `DetectPreferences` (`ResumeAnalysisService.cs` L229–L235) creates a preference fact for each of "Remote", "UK", "Europe", "Visa Sponsorship", "Relocation" and others that appears anywhere in the CV. `IsCertificationLine` (L257) treats up to three lines that mention "cert", "aws", "azure" or "scrum" as certifications. Both fill in when the model returns none, and R1 then verifies them. Phase 1.

**R8. The match score is produced by the LLM.** `MatchJobTool` asks the model for the score and clamps it (`Tools.cs` L50). With a real provider the same job can score differently on each run. Phase 2.

**R9. Gmail read access is requested but unused.** The OAuth scope list includes `gmail.readonly` (`GoogleOAuthService.cs` L39) and four read endpoints exist (`ReadModelEndpoints.cs` L283), but the web app calls none of them. `docs/gmail-integration.md` used to say the mailbox is never read; it now states what the code does. Decision D4.

**R10. Automation on LinkedIn and Indeed.** `Worker/Browser/sites.json` defines form adapters for both; they are off by default (`SiteSettings.Defaults`). The form filler imitates a person's typing rhythm (`JobSiteAdapters.cs` L46, L147), and the user guide suggests LinkedIn and Indeed result pages as saved searches, which reads job links from a page behind the user's login. The plan forbids scraping these sites and working around anti-bot controls. Decision D5.

**R11. Saving preferences twice merges the roles.** The Settings page shows roles joined by commas (`settings.component.ts` L432) but splits only on new lines when saving (L461). After the second save, "Backend Engineer, .NET Developer" is one role. Phase 2.

**R12. Authentication gaps.** `POST /api/auth/setup` creates the account and is not rate limited (`AuthEndpoints.cs` L17). Sign-up and password reset are logged but not written to the audit trail. "Forgot password" requires the current password, so a forgotten password cannot be recovered. Phase 1.

**R13. Discovery failures are invisible and adapters are untested.** Each adapter catches a failing board, logs it and continues, so the result looks complete. Responses are read whole with no size limit. Phase 2.

**R14. CV text goes to the configured LLM without notice.** The first 8,000 characters, including contact details, are sent on upload (`ResumeAnalysisService.cs` L104–L114), and each "Prepare application" sends the text of every paragraph of the master resume (`Tools.cs` L87–L90). The provider is chosen independently of the execution mode, so with a cloud provider this text leaves the machine in DEMO and DRY_RUN as well. Phase 1: say so before upload and offer heuristics only.

**R15. Backups omit two data files.** `DataPortabilityService.ExportableFiles` (L21) lacks `job-search-preferences.json` and `submissions.json`. Phase 1.

### Low

**R16.** Worker browser tests pass without running when Chromium is absent, and the PDF export test does the same when neither Word nor LibreOffice is installed (section 2.2).

**R17.** The smoke test assumed seeded data. Fixed in Phase 0.

**R18.** NuGet restore inherits machine-level feeds (section 2.2).

**R19.** npm advisories in build tooling (section 2.3).

**R20.** A Worker log file is tracked in this public repository: `src/ArvindJobHunter.Worker/logs/jobhunter-worker-2026-10-09.md` contains a machine name and local paths. `.gitignore` already excludes `**/logs/`; the file predates the rule.

**R21.** Author-specific strings remain: "Healthcare", "DICOM" and "Medical Imaging" in the Demo provider's skill list (`DemoLlmProvider.cs` L15), the fallback sentences in R3, the owner's name and LinkedIn URL in test fixtures (`Application.Tests · ResumeAnalysisServiceTests`, `Api.Tests · LoggingAndRegressionTests`), and the placeholder `Arvind-Resume.docx` (`settings.component.ts` L246).

**R22.** `audit.json` is rewritten in full for every event and never trimmed (`Infrastructure/Persistence/JsonAuditStore.cs`).

**R23.** Stale strings and unused code: the `/health` payload says `phase-3-approval-first-core` (`Program.cs` L114); `SubmitApplicationTool` describes itself as "Disabled in this build" (`Tools.cs` L152); `ArvindJobHunter.Api.http` calls `/weatherforecast`; `ISiteSettingsProvider` and `IDocumentExporter.TryConvertPdfToDocxAsync` have no callers; the Worker's `/resume/export-pdf` is not used by the API.

**R24.** `angular.json` enables Angular CLI usage analytics (`cli.analytics`). This affects developers running `ng`, not users of the app.

**R25.** `Arvind/external-templates` (on `origin`) and the local branch `Arvind/trust-sprint-1` point at the same commit, `5955256`, which moves every component template and style into separate files. 61 files differ from `main`; the work is not merged and has no pull request, and merging it into `main` today already produces two conflicts. Every further Angular change on `main` adds to them. Decision D2.

**R26.** The web app loads its text font and its icons from Google Fonts at run time (`Web/src/styles.scss` L6). Every page load therefore contacts Google, and without a connection the icons render as their names. Bundling the two fonts removes both effects.

## 6. `ResumeAnalysisService`: current behaviour and the Phase 1 fix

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

**A. Facts are verified only by the user**

1. `Domain/Entities/CandidateFact.cs`: add the optional `Provenance` record.
2. `Application/Features/ResumeAnalysisService.cs`: replace `AnalyzeAndSaveAsync` with `PreviewAsync` and `ConfirmAsync` as designed in section 6; remove the automatic verification, the delete loop, the profile overwrite and the keyword scans.
3. `Contracts/Api`: add `ResumeImportPreviewResponse`, `ConfirmResumeImportRequest` and a `CandidateFactResponse` that includes provenance.
4. `Api/Endpoints/ReadModelEndpoints.cs`: the upload returns the preview. `Api/Endpoints/CandidateFactEndpoints.cs`: add the confirm endpoint and `PUT {id}` to edit a fact, which resets its verification.
5. Migration for facts verified by earlier versions, according to decision D1.
6. Web: after an upload, `settings.component.ts` shows what was proposed and links to the review; `profile.component.ts` shows source and excerpt and adds a "needs review" filter; `models.ts` and `api.service.ts` follow the contracts.
7. The tests listed in section 6, plus Vitest specs for the two components.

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
| D1 | Facts that earlier versions verified automatically: reset them to unverified, or leave them? | Reset them and show a review prompt. Leaving them keeps unconfirmed claims in use. |
| D2 | Should Phase 1 build on `main` or on `Arvind/external-templates`? | Merge `Arvind/external-templates` into `main` first, then branch from `main`. |
| D3 | Sample data for trying the app: none, or an explicit "load sample workspace" action? | An explicit action whose facts are labelled as samples. Never loaded automatically. |
| D4 | Gmail read access (`gmail.readonly` and four endpoints): remove it, or keep it for reply tracking in Phase 5? | Remove it now and request it again when a feature needs it. |
| D5 | LinkedIn and Indeed form adapters, typing that imitates a person, and saved searches on their result pages: keep, restrict or remove? | Remove the two adapters and the typing imitation, and stop recommending those sites for saved searches. Keep the generic adapter for company career sites. |
| D6 | Show every job in the Jobs list with sponsorship as a badge and a filter: now or in Phase 2? | Phase 1. It is a small change and jobs currently disappear. |
| D7 | Add `<clear />` and package source mapping to `nuget.config`? | Yes, unless a private feed is required for this repository. |
| D8 | Password recovery: one-time recovery code, or current password only? | Recovery code, shown once at sign-up. |
