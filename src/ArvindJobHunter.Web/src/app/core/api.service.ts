import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import {
  AgentRun, AnalyticsReport, ApplicationPackage, ApplicationReview, ApplicationTimeline, ApplicationTransitions, ApprovalRequest, AtsEstimate, AuditEvent, CandidateFact, CandidateProfile, ConfirmResumeImportRequest, Dashboard, DataImportResult, DiagnosticsReport, DraftedEmail, EmailDraft, ExecutionReceipt,
  GoogleOAuthSettings, GoogleStatus, InterviewPlan, InterviewPrepPlan, InterviewRequest, Job, JobApplication, JobDiscoveryResult, JobPipelineResult, JobPostingDraft, JobSearchPreferences, JobSearchPreferencesUpdate, LlmPrice, LlmUsageReport, MasterResumeUploadResult,
  OfferNote, OfferNoteRequest, ReasonChoice,
  LinkedInExport, LinkedInReviewRequest, PortfolioReview, PortfolioReviewSummary, ProfileReview, ProfileReviewSummary, SuggestionStatus,
  ResumeChangeDecision, ResumeImportPreview, ResumeImportResult, ResumePreview, ResumeReview, ResumeVersion, Settings, SimilarFacts, SkillDemandReport, CountryProfile, SubmissionPackage, SiteSetting, SponsorshipStatus
} from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/api`;

  private get<T>(path: string) { return firstValueFrom(this.http.get<T>(`${this.base}${path}`)); }
  private post<T>(path: string, body: unknown = {}) { return firstValueFrom(this.http.post<T>(`${this.base}${path}`, body)); }
  private put<T>(path: string, body: unknown) { return firstValueFrom(this.http.put<T>(`${this.base}${path}`, body)); }
  private delete(path: string) { return firstValueFrom(this.http.delete<void>(`${this.base}${path}`)); }

  dashboard() { return this.get<Dashboard>('/dashboard'); }
  profile() { return this.get<CandidateProfile>('/candidate-profile'); }
  updateProfile(body: { name: string; currentRole: string; currentCompany: string | null }) { return this.put<CandidateProfile>('/candidate-profile', body); }

  facts() { return this.get<CandidateFact[]>('/candidate-profile/facts'); }
  createFact(body: { factType: string; name: string; value: string; sourceReference: string | null }) { return this.post<CandidateFact>('/candidate-profile/facts', body); }
  /** Rewords a fact. The answer is the fact as it is now: unverified whenever the wording changed. */
  updateFact(id: string, body: { name: string; value: string }) { return this.put<CandidateFact>(`/candidate-profile/facts/${id}`, body); }
  verifyFact(id: string) { return this.post<CandidateFact>(`/candidate-profile/facts/${id}/verify`); }
  invalidateFact(id: string) { return this.post<CandidateFact>(`/candidate-profile/facts/${id}/invalidate`); }
  deleteFact(id: string) { return this.delete(`/candidate-profile/facts/${id}`); }
  /** Pairs of facts that may say the same thing. A hint for the user; nothing is merged. */
  similarFacts() { return this.get<SimilarFacts[]>('/candidate-profile/facts/similar'); }
  profileReviews() { return this.get<ProfileReviewSummary[]>('/profile-reviews'); }
  profileReview(id: string) { return this.get<ProfileReview>(`/profile-reviews/${id}`); }
  /** Scores the LinkedIn text and stores the review. With `draftWithAi` the text, verified facts and target roles go to the AI provider. */
  reviewLinkedIn(body: LinkedInReviewRequest) { return this.post<ProfileReview>('/profile-reviews', body); }
  /** Reads LinkedIn's export on the server, in memory, for the user to check. Nothing is stored. */
  readLinkedInExport(file: File) { const form = new FormData(); form.append('file', file, file.name); return this.post<LinkedInExport>('/profile-reviews/linkedin-export', form); }
  decideSuggestion(reviewId: string, suggestionId: string, status: SuggestionStatus) { return this.post<ProfileReview>(`/profile-reviews/${reviewId}/suggestions/${suggestionId}/decision`, { status }); }
  deleteProfileReview(id: string) { return this.delete(`/profile-reviews/${id}`); }
  portfolioReviews() { return this.get<PortfolioReviewSummary[]>('/portfolio-reviews'); }
  portfolioReview(id: string) { return this.get<PortfolioReview>(`/portfolio-reviews/${id}`); }
  /** Reads public repositories from GitHub's API and stores the review. No fact is added. */
  reviewPortfolio(body: { username: string | null; repositories: string[] }) { return this.post<PortfolioReview>('/portfolio-reviews', body); }
  /** Adds a proposed skill as an unverified fact, with the repositories that show it as its evidence. */
  addPortfolioSkill(reviewId: string, proposalId: string) { return this.post<{ review: PortfolioReview; fact: CandidateFact }>(`/portfolio-reviews/${reviewId}/skills/${proposalId}/add`); }
  deletePortfolioReview(id: string) { return this.delete(`/portfolio-reviews/${id}`); }
  /** Removes `mergeFactId` and keeps its documents with `keptId`, whose wording and verification do not change. */
  mergeFacts(keptId: string, mergeFactId: string) { return this.post<CandidateFact>(`/candidate-profile/facts/${keptId}/merge`, { mergeFactId }); }

  /**
   * Reads the master resume and returns what it would add. Nothing is saved.
   * With `builtInRulesOnly` the resume is read on this computer even when an AI provider is configured.
   */
  previewResumeImport(builtInRulesOnly = false) { return this.post<ResumeImportPreview>(`/candidate-profile/import/preview${builtInRulesOnly ? '?builtInRulesOnly=true' : ''}`); }
  /** Saves only what the request lists; every fact it stores is unverified. */
  confirmResumeImport(body: ConfirmResumeImportRequest) { return this.post<ResumeImportResult>('/candidate-profile/import/confirm', body); }

  jobs() { return this.get<Job[]>('/jobs'); }
  job(id: string) { return this.get<Job>(`/jobs/${id}`); }
  createJob(body: { title: string; company: string; location: string | null; source: string | null; url: string | null; description: string }) { return this.post<Job>('/jobs', body); }
  previewJobImport(url: string) { return this.post<JobPostingDraft>('/jobs/import-preview', { url }); }
  skillDemand() { return this.get<SkillDemandReport>('/jobs/skill-demand'); }
  /** `askAgain` asks every source anew, also one whose answer to the same search is a few minutes old. */
  discoverJobs(maxResults = 20, askAgain = false) { return this.post<JobDiscoveryResult>('/jobs/discover', askAgain ? { maxResults, askAgain: true } : { maxResults }); }
  interviewPrep(jobId: string) { return this.get<InterviewPrepPlan>(`/jobs/${jobId}/interview-prep`); }
  interviewPlan(jobId: string) { return this.get<InterviewPlan>(`/jobs/${jobId}/interview-plan`); }
  /** Builds the questions, or builds them again; with wordWithAi the AI provider words the outlines. */
  buildInterviewPlan(jobId: string, wordWithAi: boolean) { return this.post<InterviewPlan>(`/jobs/${jobId}/interview-plan`, { wordWithAi }); }
  saveInterviewNotes(jobId: string, questionId: string, notes: string | null) {
    return this.put<InterviewPlan>(`/jobs/${jobId}/interview-plan/questions/${encodeURIComponent(questionId)}/notes`, { notes });
  }
  addInterview(jobId: string, interview: InterviewRequest) { return this.post<InterviewPlan>(`/jobs/${jobId}/interview-plan/interviews`, interview); }
  updateInterview(jobId: string, interviewId: string, interview: InterviewRequest) { return this.put<InterviewPlan>(`/jobs/${jobId}/interview-plan/interviews/${interviewId}`, interview); }
  deleteInterview(jobId: string, interviewId: string) { return firstValueFrom(this.http.delete<InterviewPlan>(`${this.base}/jobs/${jobId}/interview-plan/interviews/${interviewId}`)); }
  exportData() { return firstValueFrom(this.http.get(`${environment.apiBaseUrl}/api/data/export`, { responseType: 'blob' })); }
  importData(file: File) { const form = new FormData(); form.append('file', file, file.name); return firstValueFrom(this.http.post<DataImportResult>(`${environment.apiBaseUrl}/api/data/import`, form)); }
  analyzeJob(id: string) { return this.post<JobPipelineResult>(`/jobs/${id}/analyze`); }
  /** Works the fit score out again from the stored analysis. No model is asked. */
  updateJobScore(id: string) { return this.post<JobPipelineResult>(`/jobs/${id}/score`); }
  prepareJob(id: string) { return this.post<JobPipelineResult>(`/jobs/${id}/prepare`); }
  recruiterEmail(id: string, recipient: string | null) { return this.post<DraftedEmail>(`/jobs/${id}/recruiter-email`, { recipient }); }
  /** The keyword estimate of the job's master resume, or of a resume version with its accepted changes. Read on this computer; nothing is sent. */
  atsEstimate(id: string, resumeVersionId?: string) { return this.get<AtsEstimate>(`/jobs/${id}/ats-estimate${resumeVersionId ? `?resumeVersionId=${encodeURIComponent(resumeVersionId)}` : ''}`); }
  setRecruiterContact(id: string, status: string, name: string | null, email: string | null, source: string | null) {
    return firstValueFrom(this.http.put<Job>(`${this.base}/jobs/${id}/recruiter-contact`, { status, name, email, source }));
  }
  /** Dismisses a job, with the reason the user gave, if any; a note goes only with a reason. */
  dismissJob(id: string, reason: { code: string | null; note: string | null } | null = null) {
    return this.post<Job>(`/jobs/${id}/dismiss`, reason?.code ? { reasonCode: reason.code, note: reason.note } : {});
  }
  /** The reasons a user can give for dismissing a job. */
  dismissalReasons() { return this.get<ReasonChoice[]>('/jobs/dismissal-reasons'); }
  setJobCountry(id: string, countryCode: string | null) { return firstValueFrom(this.http.put<Job>(`${this.base}/jobs/${id}/country`, { countryCode })); }
  /** The user's own status for what the posting says about sponsorship. With `status` null the posting's own words count again. */
  setJobSponsorship(id: string, status: SponsorshipStatus | null, note: string | null) { return this.put<Job>(`/jobs/${id}/sponsorship`, { status, note }); }
  countryProfile(id: string) { return this.get<CountryProfile>(`/jobs/${id}/country-profile`); }
  deleteJob(id: string) { return this.delete(`/jobs/${id}`); }

  applications() { return this.get<JobApplication[]>('/applications'); }
  /** The moves allowed from each status, the stages of the board, and the statuses the app also sets by itself. */
  applicationTransitions() { return this.get<ApplicationTransitions>('/applications/transitions'); }
  offers() { return this.get<OfferNote[]>('/applications/offers'); }
  saveOffer(applicationId: string, offer: OfferNoteRequest) { return this.put<OfferNote>(`/applications/${applicationId}/offer`, offer); }
  deleteOffer(applicationId: string) { return this.delete(`/applications/${applicationId}/offer`); }
  applicationTimeline(applicationId: string) { return this.get<ApplicationTimeline>(`/applications/${applicationId}/timeline`); }
  /** The figures of the jobs found from `from` (included) to `to` (not included), counted from the records. */
  analytics(from: Date, to: Date) {
    return this.get<AnalyticsReport>(`/analytics?from=${encodeURIComponent(from.toISOString())}&to=${encodeURIComponent(to.toISOString())}`);
  }
  /** The calls to the AI provider by month, model and prompt, with a cost only where a price was entered. */
  llmUsage() { return this.get<LlmUsageReport>('/llm-usage'); }
  /** Replaces the prices with these. */
  saveLlmPrices(prices: LlmPrice[]) { return this.put<LlmUsageReport>('/llm-usage/prices', { prices }); }
  /** The setup check of this installation. No call is made to the AI provider. */
  diagnostics() { return this.get<DiagnosticsReport>('/diagnostics'); }
  /** The checks, the settings without secrets and the end of the log with secrets taken out, as a file. */
  diagnosticsBundle() { return firstValueFrom(this.http.get(`${this.base}/diagnostics/bundle`, { responseType: 'blob' })); }
  applicationReview(id: string) { return this.get<ApplicationReview>(`/applications/${id}/review`); }
  createApplicationPackage(id: string) { return this.post<ApplicationPackage>(`/applications/${id}/packages`); }
  transitionApplication(id: string, status: string, reason: string | null) { return this.post<JobApplication>(`/applications/${id}/transition`, { status, reason }); }
  /** Why a closed application closed, as the user says; with `reasonCode` null the reason is cleared. */
  setClosingReason(id: string, reasonCode: string | null, note: string | null) { return this.put<JobApplication>(`/applications/${id}/closing-reason`, { reasonCode, note }); }
  dueFollowUps() { return this.get<JobApplication[]>('/applications/follow-ups/due'); }
  scheduleFollowUp(id: string, dueAt: string, note: string | null) { return firstValueFrom(this.http.put<JobApplication>(`${environment.apiBaseUrl}/api/applications/${id}/follow-up`, { dueAt, note })); }
  clearFollowUp(id: string) { return firstValueFrom(this.http.delete<JobApplication>(`${environment.apiBaseUrl}/api/applications/${id}/follow-up`)); }
  draftFollowUpEmail(id: string) { return this.post<EmailDraft>(`/applications/${id}/follow-up-email`); }

  openInBrowser(url: string) { return this.post<void>('/browser/open', { url }); }
  browserDownloads() { return this.get<{ path: string; name: string; size: number; modified: string }[]>('/browser/downloads'); }
  importDownload(path: string, label: string | null, keywords: string[], kind: 'RESUME' | 'COVER_LETTER' = 'RESUME') { return this.post<{ path: string; label: string; keywords: string[]; kind: string }>('/browser/downloads/import', { path, label, keywords, kind }); }
  resumeLibrary() { return this.get<{ path: string; label: string; keywords: string[]; kind?: string }[]>('/browser/resume-library'); }
  savedSearches() { return this.get<{ name: string; url: string }[]>('/browser/searches'); }
  saveSearches(searches: { name: string; url: string }[]) { return this.put<{ name: string; url: string }[]>('/browser/searches', { searches }); }
  browserLinks() { return this.post<{ pageUrl: string; links: { text: string; url: string }[] }>('/browser/links'); }
  captureJobFromBrowser() { return this.post<JobPostingDraft>('/browser/capture-job'); }

  submissions(jobId?: string) { return this.get<SubmissionPackage[]>(jobId ? `/submissions?jobId=${jobId}` : '/submissions'); }
  prepareSubmission(jobId: string, adapter?: string) { return this.post<SubmissionPackage>(`/submissions/jobs/${jobId}/prepare`, { adapter: adapter ?? null }); }
  answerSubmission(id: string, answers: Record<string, string>) { return this.post<SubmissionPackage>(`/submissions/${id}/answers`, { answers }); }
  submissionScreenshot(id: string) { return firstValueFrom(this.http.get(`${this.base}/submissions/${id}/screenshot`, { responseType: 'blob' })); }
  sites() { return this.get<SiteSetting[]>('/sites'); }
  updateSites(sites: { adapter: string; enabled: boolean; dailyCap: number }[]) { return this.put<SiteSetting[]>('/sites', { sites }); }

  approvals() { return this.get<ApprovalRequest[]>('/approvals'); }
  approve(id: string, note: string | null) { return this.post<ApprovalRequest>(`/approvals/${id}/approve`, { note }); }
  reject(id: string, note: string | null) { return this.post<ApprovalRequest>(`/approvals/${id}/reject`, { note }); }
  execute(id: string, idempotencyKey: string) { return this.post<ExecutionReceipt>(`/approvals/${id}/execute`, { idempotencyKey }); }
  receipts() { return this.get<ExecutionReceipt[]>('/approvals/receipts'); }

  resumes() { return this.get<ResumeVersion[]>('/resumes'); }
  resumePreview(id: string) { return this.get<ResumePreview>(`/resumes/${id}/preview`); }
  /** The master and the tailored copy side by side, with the estimate before and after. Nothing is written for it. */
  resumeReview(id: string) { return this.get<ResumeReview>(`/resumes/${id}/review`); }
  requestResumeApproval(id: string) { return this.post<ApprovalRequest>(`/resumes/${id}/request-approval`); }
  /** Accepts or rejects one proposed change, or makes it undecided again. The answer is the version as it is now. */
  decideResumeChange(id: string, changeId: string, status: ResumeChangeDecision) { return this.post<ResumeVersion>(`/resumes/${id}/changes/${encodeURIComponent(changeId)}/decision`, { status }); }
  setResumeTemplate(id: string, template: string) { return this.put<ResumeVersion>(`/resumes/${id}/template`, { template }); }

  emails() { return this.get<EmailDraft[]>('/emails'); }
  updateEmail(id: string, body: { to: string; subject: string; body: string }) { return this.put<EmailDraft>(`/emails/${id}`, body); }
  /** `send` is a required API flag: true asks to approve sending, false asks to approve creating a Gmail draft. */
  requestEmailApproval(id: string, send = true) { return this.post<ApprovalRequest>(`/emails/${id}/request-approval?send=${send}`); }
  requestCoverLetterDocument(id: string, resumeVersionId?: string) { return this.post<ApprovalRequest>(`/emails/${id}/request-document-approval${resumeVersionId ? `?resumeVersionId=${resumeVersionId}` : ''}`); }
  deleteEmail(id: string) { return this.delete(`/emails/${id}`); }

  agentRuns() { return this.get<AgentRun[]>('/agent-runs'); }
  auditLogs() { return this.get<AuditEvent[]>('/audit-logs'); }

  settings() { return this.get<Settings>('/settings'); }
  updateSettings(body: { mode: string | null; llmProvider: string | null; llmDisplayName: string | null; llmBaseUrl: string | null; llmApiKey: string | null; llmModel: string | null; masterResumePath: string | null }) { return this.put<unknown>('/settings', body); }
  jobSearchPreferences() { return this.get<JobSearchPreferences>('/settings/job-search-preferences'); }
  updateJobSearchPreferences(body: JobSearchPreferencesUpdate) { return this.put<JobSearchPreferences>('/settings/job-search-preferences', body); }
  googleOAuthSettings() { return this.get<GoogleOAuthSettings>('/settings/google-oauth'); }
  updateGoogleOAuthSettings(body: { clientId: string; clientSecret: string | null; redirectUri: string }) { return this.put<GoogleOAuthSettings>('/settings/google-oauth', body); }
  uploadMasterResume(file: File, country?: string) { const form = new FormData(); form.append('file', file, file.name); const query = country ? `?country=${encodeURIComponent(country)}` : ''; return firstValueFrom(this.http.post<MasterResumeUploadResult>(`${environment.apiBaseUrl}/api/settings/master-resume${query}`, form)); }
  removeCountryResume(country: string) { return firstValueFrom(this.http.delete<void>(`${environment.apiBaseUrl}/api/settings/country-resumes/${encodeURIComponent(country)}`)); }
  googleStatus() { return this.get<GoogleStatus>('/integrations/google/status'); }
  googleAuthorizeUrl() { return this.get<{ url: string }>('/integrations/google/authorize'); }
  googleRevoke() { return this.post<void>('/integrations/google/revoke'); }
}
