export type ExecutionMode = 'DEMO' | 'DRY_RUN' | 'LIVE';

/** `recoveryCodeSet` is told to the signed-in owner only; it is null for anyone else. */
export interface AuthStatus { configured: boolean; authenticated: boolean; recoveryCodeSet?: boolean | null; }
/** A recovery code a request issued, or null when it issued none. It is shown once and cannot be read again. */
export interface RecoveryCodeResult { recoveryCode: string | null; }
export interface Session { token: string; expiresAt: string; userId: string; }

export interface Dashboard {
  jobs: number; qualifiedJobs: number; applications: number; pendingApprovals: number;
  agentRuns: number; externalActions: number; verifiedFacts: number; mode: ExecutionMode; llmProvider: string;
  /** Facts read from a document that the user has not verified yet. */
  factsNeedingReview: number;
}

/**
 * The times are null for a profile an earlier version wrote, which recorded none. `history` lists each change the
 * user made or accepted, oldest first; `revision` counts them.
 */
export interface CandidateProfile {
  id: string; name: string; currentRole: string; currentCompany: string | null; createdAt?: string | null; updatedAt: string | null; version: string;
  revision?: number; history?: ProfileChange[];
}
/** `source` is MANUAL (typed by the user) or RESUME_IMPORT (accepted from the document in `sourceReference`). */
export interface ProfileChange { at: string; revision: number; field: string; from: string | null; to: string | null; source: string; sourceReference: string | null; }

/** Where an imported fact was found. It is evidence only and does not say the fact is true. */
export interface FactProvenance {
  documentName: string; documentHash: string; section: string | null; paragraph: number | null; excerpt: string | null;
  method: string; llmProvider: string | null; llmModel: string | null; importedAt: string;
}

export interface CandidateFact {
  id: string; factType: string; name: string; value: string; sourceType: string; sourceReference: string;
  isVerified: boolean; verifiedAt: string | null; createdAt: string; updatedAt: string;
  /** True for a fact read from a document that the user has not verified. */
  needsReview: boolean;
  provenance: FactProvenance[];
}

/** Two facts of one type whose names may say the same thing. Only a hint: nothing has been merged. */
export interface SimilarFacts { firstId: string; secondId: string; }

/** The LinkedIn sections as the user supplied them. */
export interface LinkedInSections { headline: string | null; about: string | null; experience: string | null; skills: string[]; featured: string | null; }
/** A section's points by the fixed rules, out of `maxPoints`, with a sentence for each rule it does not meet. */
export interface SectionScore { section: string; points: number; maxPoints: number; findings: string[]; }
/** A verified fact a suggestion rests on, as it is now. `name` is null when the fact was deleted. */
export interface SupportingFact { id: string; name: string | null; stillVerified: boolean; }
export type SuggestionKind = 'STATEMENT' | 'QUESTION';
export type SuggestionStatus = 'PROPOSED' | 'ACCEPTED' | 'DISMISSED';
/** A STATEMENT rests on the verified facts it lists; a QUESTION asks about something no verified fact supports. */
export interface ProfileSuggestion {
  id: string; section: string; kind: SuggestionKind; existing: string | null; suggested: string;
  supportingFacts: SupportingFact[]; supportingText: string[]; reason: string; draftedBy: 'RULES' | 'LLM'; status: SuggestionStatus; decidedAt: string | null;
}
export interface ProfileReview {
  id: string; createdAt: string; origin: 'PASTED' | 'LINKEDIN_EXPORT'; originReference: string | null; overallScore: number;
  profile: LinkedInSections; targetRoles: string[]; scores: SectionScore[]; suggestions: ProfileSuggestion[]; notes: string[];
  rulesVersion: number; llmProvider: string | null; llmModel: string | null;
}
export interface ProfileReviewSummary { id: string; createdAt: string; origin: 'PASTED' | 'LINKEDIN_EXPORT'; overallScore: number; suggestions: number; accepted: number; }
/** What was read from LinkedIn's export for the user to check. Nothing of it was stored. */
export interface LinkedInExport { fileName: string; headline: string | null; about: string | null; experience: string | null; skills: string | null; featured: string | null; notes: string[]; }
/** One rule of a repository's scorecard, with the path, address or text that shows it. */
/** One check of the scorecard. `passed` is null when it could not be made: GitHub did not answer for the part it needs. */
export interface RepositoryCheck { key: string; label: string; passed: boolean | null; evidence: string | null; }
export interface LanguageShare { language: string; percent: number; }
export interface RepositoryReview {
  fullName: string; url: string; defaultBranch: string | null; description: string | null; homepage: string | null; topics: string[];
  isFork: boolean; isArchived: boolean; pushedAt: string | null; languages: LanguageShare[]; checks: RepositoryCheck[]; score: number; gaps: string[];
}
export interface SkillEvidence { repository: string; url: string; what: string; path: string | null; }
/** PROPOSED until the user adds it (ADDED: an unverified fact now); VERIFIED or ON_PROFILE when it was a fact already. */
export type SkillProposalStatus = 'PROPOSED' | 'ADDED' | 'VERIFIED' | 'ON_PROFILE';
export interface SkillProposal { id: string; name: string; evidence: SkillEvidence[]; status: SkillProposalStatus; factId: string | null; }
export interface PortfolioReview {
  id: string; createdAt: string; username: string | null; repositories: RepositoryReview[]; skills: SkillProposal[]; pinOrder: string[]; notes: string[]; rulesVersion: number;
}
export interface PortfolioReviewSummary { id: string; createdAt: string; username: string | null; repositories: number; skillsProposed: number; }

export interface LinkedInReviewRequest {
  headline: string | null; about: string | null; experience: string | null; skills: string | null; featured: string | null;
  targetRoles: string[]; draftWithAi: boolean; exportFileName: string | null;
}

export type ResumeImportItemStatus = 'NEW' | 'DUPLICATE' | 'CONFLICT';
export type ResumeImportFieldStatus = 'NONE' | 'SAME' | 'NEW' | 'CONFLICT';

export interface ResumeImportItem {
  id: string; factType: string; name: string; value: string; status: ResumeImportItemStatus;
  section: string | null; paragraph: number; excerpt: string;
  existingFactId: string | null; existingValue: string | null; existingIsVerified: boolean | null; existingSourceType: string | null;
  sourceAlreadyRecorded: boolean;
}
export interface ResumeImportProfileField {
  field: string; current: string | null; proposed: string | null; status: ResumeImportFieldStatus;
  section: string | null; paragraph: number | null; excerpt: string | null;
}
export interface ResumeImportLinkedInUrl {
  detected: string | null; manual: string | null; stored: string | null; status: ResumeImportFieldStatus;
  paragraph: number | null; excerpt: string | null;
}
export interface ResumeImportUnsupportedItem { factType: string; text: string; reason: string; }

/** What a resume would add to the profile. Nothing in it has been saved. */
export interface ResumeImportPreview {
  previewId: string; documentName: string; documentHash: string; method: string; llmProvider: string | null; llmModel: string | null;
  extractedAt: string; expiresAt: string;
  profile: ResumeImportProfileField[]; linkedIn: ResumeImportLinkedInUrl; items: ResumeImportItem[];
  unsupported: ResumeImportUnsupportedItem[]; importedEarlierNotInDocument: CandidateFact[]; warnings: string[];
}
export interface ConfirmResumeImportRequest {
  previewId: string; acceptedItemIds: string[]; replaceValueItemIds: string[]; acceptedProfileFields: string[]; acceptLinkedInUrl: boolean;
  /** Accepted facts in the user's own words. They are stored unverified; the evidence keeps the resume's text. */
  editedItems?: EditedResumeImportItem[];
}
export interface EditedResumeImportItem { itemId: string; name: string; value: string; }
export interface ResumeImportResult {
  created: CandidateFact[]; sourceAdded: CandidateFact[]; valueReplaced: CandidateFact[];
  updatedProfileFields: string[]; linkedInUrlAccepted: boolean; skipped: string[];
}
export interface MasterResumeUploadResult {
  masterResumePath: string; fileName: string; size: number; country?: string;
  /** Set for the default master resume: its facts can be reviewed and added from the import page. */
  importReviewAvailable?: boolean; warning?: string | null;
}
export interface DataImportResult { importedFiles: string[]; skippedEntries: string[]; backupDirectory: string; factsResetForReview: number; }

export interface JobAnalysis { requiredSkills: string[]; niceToHaveSkills: string[]; seniorityLevel: string; summary: string; responsibilities: string[]; }
/**
 * One part of a fit score. `points` is null when the part could not be evaluated: it then counts neither for nor
 * against the job. `matched` and `missing` are requirements of the posting, in its words.
 */
export interface JobFitComponent { key: string; label: string; weight: number; points: number | null; detail: string; matched: string[]; missing: string[]; }
/** How a fit score was worked out: every part with its weight and its points, and what the score rests on. */
export interface JobFitBreakdown { rulesVersion: number; components: JobFitComponent[]; evaluatedWeight: number; warnings: string[]; }
/** `fit` is absent on a match that an earlier version stored: how that score was worked out is not recorded. */
export interface JobMatch { score: number; matchedSkills: string[]; missingSkills: string[]; reason: string; matchedAt: string; fit?: JobFitBreakdown | null; }
/**
 * Whether a match has a score to show. A fit of which nothing could be evaluated has none: its number is 0, and
 * "0%" would say that the job fits badly.
 */
export function hasScore(match: JobMatch | null | undefined): match is JobMatch {
  return !!match && !(match.fit && match.fit.evaluatedWeight === 0);
}
export interface Job {
  id: string; title: string; company: string; location: string; source: string; url: string | null; description: string;
  status: 'DISCOVERED' | 'ANALYZED' | 'QUALIFIED' | 'DISMISSED'; createdAt: string; updatedAt: string;
  analysis: JobAnalysis | null; match: JobMatch | null;
  sponsorship?: SponsorshipEvidence | null; recruiter?: RecruiterContact | null; countryCode?: string | null;
  /**
   * Where the posting stands at its source, for a job that a search found: the name it has there, when the source
   * says it was published, when a search last found it listed, and when a search last read all of the board it
   * stands on. A job that was added by hand has none of these.
   */
  externalId?: string | null; postedAt?: string | null; lastSeenAt?: string | null; lastCheckedAt?: string | null;
  /** Why the user dismissed the job, when they said. Cleared when the job is taken up again. */
  dismissal?: OutcomeReason | null;
  /** The role family of the user's that the title matched when the job was found or analysed; none for older jobs. */
  roleFamily?: string | null;
}

/** Why a job was dismissed or an application closed, as the user said it: never worked out by the app. */
export interface OutcomeReason { code: string; note: string | null; at: string; }
/** A reason the user can give, with the words it is shown in. */
export interface ReasonChoice { code: string; label: string; }

/**
 * Whether the posting was gone from its source when the source was last read in full: a search listed it there
 * before, and a later search that read all of that board did not. The job is marked, not hidden.
 */
export function noLongerListed(job: Job): boolean {
  return !!job.lastSeenAt && !!job.lastCheckedAt && new Date(job.lastCheckedAt).getTime() > new Date(job.lastSeenAt).getTime();
}

export interface CountryProfile {
  code: string; name: string; documentName: string; maxPages: number; photoExpected: boolean; includeDateOfBirth: boolean;
  includeNationality: boolean; spelling: 'US' | 'UK'; dateFormat: string; requiredSections: string[]; notes: string[];
  /** Each personal detail some resumes carry, with what is usual in the country. None is ever added. */
  optionalDetails?: OptionalResumeDetail[] | null;
}
export interface OptionalResumeDetail { key: string; label: string; common: boolean; custom: string; }

export interface SkillDemand { skill: string; postings: number; percentOfPostings: number; onResume: boolean; }
export interface CountrySkillDemand { country: string; postings: number; topSkills: SkillDemand[]; }
/** `postings` counts the stored postings in a target country that the sponsorship setting lets through. */
export interface SkillDemandReport { postings: number; postingsMatchingResume: number; resumeSkills: string[]; skills: SkillDemand[]; countries: CountrySkillDemand[]; sponsorshipMode: SponsorshipMode; /** The share of a posting's skills that must be verified skills for it to count as matching. */ minimumSkillCoveragePercent: number; }

/** What a posting says about visa sponsorship. It describes the posting, never the reader's eligibility for a visa. */
export type SponsorshipStatus = 'EXPLICITLY_AVAILABLE' | 'POSSIBLE_OR_CONSIDERED' | 'EXPLICITLY_NOT_AVAILABLE' | 'NOT_MENTIONED' | 'UNKNOWN';
/** How sponsorship counts in discovery and in the Jobs list: only explicit offers, everything but a refusal, or not at all. */
export type SponsorshipMode = 'STRICT' | 'RELAXED' | 'OFF';
/** The user's own status for a job. `readFromPosting` is what the posting's text was read as. */
export interface SponsorshipCorrection { readFromPosting: SponsorshipStatus; correctedBy: string; correctedAt: string; note: string | null; }
export interface SponsorshipEvidence {
  status: SponsorshipStatus; matchedPhrase: string | null; source: string; checkedAt: string;
  /** The sentence the status rests on, at most 300 characters. */
  snippet: string | null; sourceUrl: string | null; classifierVersion: number;
  /** What the posting says about relocation. Help with relocation is not sponsorship. */
  relocationSnippet: string | null;
  /** A sentence that reads as an offer in a posting that was read as a refusal. */
  conflictingSnippet: string | null;
  correction: SponsorshipCorrection | null;
}
export interface RecruiterContact { status: 'NOT_FOUND' | 'USER_PROVIDED' | 'VERIFIED'; name: string | null; email: string | null; source: string | null; recordedAt: string; }

export interface ApplicationPackage {
  id: string; applicationId: string; jobId: string; version: number; jobSnapshotHash: string;
  resumeVersionId: string | null; resumeHash: string | null; coverLetterDraftId: string | null; coverLetterHash: string | null;
  packageHash: string; createdAt: string;
}

export interface ApplicationReview {
  application: JobApplication; job: Job; resume: ResumeVersion | null; coverLetter: EmailDraft | null;
  latestPackage: ApplicationPackage | null; packageIsCurrent: boolean; issues: string[];
}

export interface ApplicationTransition { from: string | null; to: string; at: string; reason: string; }
export interface JobApplication {
  id: string; jobId: string; status: string; resumeVersionId: string | null; coverLetterDraftId: string | null;
  notes: string | null; createdAt: string; updatedAt: string; history: ApplicationTransition[];
  followUpDueAt?: string | null; followUpNote?: string | null;
  /** The due time the app proposed a follow-up draft for. */
  followUpProposedFor?: string | null;
  /** Why a closed application closed, when the user said. */
  closingReason?: OutcomeReason | null;
}

/** A column of the application board: the statuses of one part of the pipeline. */
export interface ApplicationStage { key: string; label: string; statuses: string[]; }
/**
 * The moves the state machine allows from each status, the stages of the board, what the app sets by itself, and
 * the reasons a user can give for an application that closed.
 */
export interface ApplicationTransitions { moves: Record<string, string[]>; stages: ApplicationStage[]; setByTheApp: Record<string, string>; closingReasons: ReasonChoice[]; }

export type OfferPayPeriod = 'YEAR' | 'MONTH' | 'DAY' | 'HOUR';
export type OfferWorkMode = 'REMOTE' | 'HYBRID' | 'ONSITE';
/** The notes of an offer as the user entered them; nothing in them is converted or compared with a market. Dates are days (yyyy-MM-dd). */
export interface OfferNote {
  applicationId: string; jobId: string; basePay: number | null; currency: string | null; payPeriod: OfferPayPeriod | null;
  bonus: string | null; equity: string | null; location: string | null; workMode: OfferWorkMode | null;
  startDate: string | null; respondBy: string | null; benefits: string | null; notes: string | null; createdAt: string; updatedAt: string;
}
export type OfferNoteRequest = Omit<OfferNote, 'applicationId' | 'jobId' | 'createdAt' | 'updatedAt' | 'payPeriod' | 'workMode'>
  & { payPeriod: string | null; workMode: string | null };

/** One thing that happened to an application, or is still to come, with the record it comes from. */
export interface TimelineEntry { at: string; kind: string; title: string; detail: string | null; source: string; sourceId: string; upcoming: boolean; }
export interface ApplicationTimeline { applicationId: string; jobId: string; entries: TimelineEntry[]; }

/** A count out of a total; `percent` only when the total is at least the report's minimum, otherwise too few to compare. */
export interface Ratio { count: number; of: number; percent: number | null; }
/** A stage of the funnel: the applications that got at least this far, and those that got no further. */
export interface FunnelStage { key: string; label: string; reached: number; stoppedHere: number; fromPrevious: Ratio | null; jobIds: string[]; }
export interface ResponseFigures {
  applied: number; responses: Ratio; replies: number; rejections: number; interviews: Ratio; offers: Ratio; replyJobIds: string[]; rejectionJobIds: string[];
}
export interface GroupFigures { label: string; found: number; applied: number; responses: Ratio; interviews: Ratio; offers: number; jobIds: string[]; }
/** How often a reason was given; `code` null for the jobs or applications with none. */
export interface ReasonCount { code: string | null; label: string; count: number; jobIds: string[]; }
export interface StageCount { key: string; label: string; count: number; jobIds: string[]; }
export interface UnmatchedMove { applicationId: string; jobId: string; from: string | null; to: string; at: string; }
export interface UnmatchedEvent { eventId: string; applicationId: string; jobId: string; to: string; at: string; }
/** The moves of the applications counted, checked against the audit log. The lists hold the latest; the counts hold all. */
export interface AuditReconciliation {
  applications: number; moves: number; events: number;
  movesWithoutEventCount: number; movesWithoutEvent: UnmatchedMove[];
  eventsWithoutMoveCount: number; eventsWithoutMove: UnmatchedEvent[];
  eventsOfApplicationsNoLongerStored: number;
}
export interface AnalyticsJob {
  jobId: string; applicationId: string | null; title: string; company: string; foundAt: string; status: string; applicationStatus: string | null; furthestStage: string | null;
}
/** The figures of the jobs found from `from` (included) to `to` (not included), counted from the records on request. */
export interface AnalyticsReport {
  from: string; to: string; minimumForRate: number; jobsFound: number; funnel: FunnelStage[]; responses: ResponseFigures;
  bySource: GroupFigures[]; byRoleFamily: GroupFigures[]; byCountry: GroupFigures[]; byResume: GroupFigures[];
  dismissalReasons: ReasonCount[]; closingReasons: ReasonCount[]; rejectedAfter: StageCount[];
  skillDemand: SkillDemandReport; reconciliation: AuditReconciliation; jobs: AnalyticsJob[];
}

/** What the user pays a provider for a model, per million tokens sent (input) and received (output). */
export interface LlmPrice { provider: string; model: string; inputPerMillion: number; outputPerMillion: number; currency: string; }
/** The calls of a month for one model and prompt. `cost` only from a price the user entered. */
export interface LlmUsageLine {
  provider: string; model: string; prompt: string; calls: number; answered: number; unusable: number; failed: number; retries: number;
  promptTokens: number; completionTokens: number; cost: number | null; currency: string | null;
}
export interface LlmCost { currency: string; amount: number; }
export interface LlmUsageMonth { month: string; calls: number; promptTokens: number; completionTokens: number; costs: LlmCost[]; unpricedLines: number; lines: LlmUsageLine[]; }
export interface LlmUsageReport { months: LlmUsageMonth[]; prices: LlmPrice[]; }

/** One part of the installation as the setup check found it. OFF: not set up, and it need not be. */
export interface DiagnosticCheck { key: string; title: string; status: 'OK' | 'WARN' | 'FAIL' | 'OFF'; detail: string; }
export interface DiagnosticsReport { checkedAt: string; appVersion: string; runtime: string; operatingSystem: string; checks: DiagnosticCheck[]; }

export interface ApprovalRequest {
  id: string; actionType: string; targetType: string; targetId: string; payloadHash: string; summary: string; mode: ExecutionMode;
  status: 'PENDING' | 'APPROVED' | 'REJECTED' | 'EXPIRED' | 'INVALIDATED' | 'CONSUMED';
  requestedAt: string; expiresAt: string; decidedAt: string | null; decisionNote: string | null; consumedAt: string | null;
}

export interface ExecutionReceipt {
  id: string; approvalId: string; idempotencyKey: string; actionType: string; mode: ExecutionMode;
  result: 'SUCCESS' | 'FAILED' | 'UNKNOWN'; externalReference: string | null; websiteUrl: string | null; message: string | null; executedAt: string;
}

/** The user's decision on a proposed resume change. A change stored before decisions existed has none and counts as accepted. */
export type ResumeChangeDecision = 'PROPOSED' | 'ACCEPTED' | 'REJECTED';
export interface ResumeChange {
  section: string; oldText: string; newText: string; evidence: string[];
  /** c1, c2… in the order of the changes. */
  id?: string; decision?: ResumeChangeDecision | null; decidedAt?: string | null;
}
export interface ResumeVersion {
  id: string; jobId: string; masterPath: string; outputPath: string | null; status: string; changes: ResumeChange[];
  approvalId: string | null; createdAt: string;
  pdfPath?: string | null; countryCode?: string | null; template?: 'KeepMasterTemplate' | 'CountryTemplate';
}

export interface ResumePreviewParagraph { index: number; text: string; style: string | null; }
export interface TemplateFidelity { templatePreserved: boolean; issues: string[]; masterPageEstimate: number; tailoredPageEstimate: number; }
export interface ResumePreview { id: string; jobId: string; status: string; paragraphs: ResumePreviewParagraph[]; generatedAt: string; templateFidelity?: TemplateFidelity | null; }

/** How many terms of one kind the resume has, of how many the posting names. */
export interface AtsCoverage { found: number; total: number; percent: number | null; }
export interface AtsTerm {
  term: string; importance: 'REQUIRED' | 'PREFERRED'; found: boolean; foundAs: string[]; sections: string[];
  occurrences: number; repeated: boolean; evidence: string[]; advice: string | null;
}
export interface AtsCheck { key: string; label: string; outcome: 'OK' | 'WARN' | 'INFO'; detail: string; restsOn: string; }
/** An estimate by fixed rules of how much of a posting's wording a resume covers; never how an employer's system reads it. */
export interface AtsEstimate {
  rulesVersion: string; source: 'MASTER' | 'TAILORED'; resumeVersionId: string | null; resumeFile: string;
  required: AtsCoverage; preferred: AtsCoverage; score: number | null; terms: AtsTerm[]; checks: AtsCheck[]; estimatedAt: string; disclaimer: string;
}

export interface ResumeReviewParagraph { index: number; style: string | null; master: string; tailored: string; changed: boolean; changeIds: string[]; }
export interface ResumeReviewChange {
  id: string; section: string; decision: ResumeChangeDecision | null; outcome: 'APPLIED' | 'NOT_FOUND' | 'NOT_ACCEPTED';
  paragraphIndex: number | null; oldText: string; newText: string; evidence: string[];
}
/** A resume version beside its master, with the outcome of each change and the estimate before and after. */
export interface ResumeReview {
  resumeVersionId: string; jobId: string; status: string; paragraphs: ResumeReviewParagraph[]; changes: ResumeReviewChange[];
  before: AtsEstimate | null; after: AtsEstimate | null; estimateUnavailable: string | null;
}

export interface EmailDraft {
  id: string; jobId: string | null; kind: string; to: string; subject: string; body: string; status: string;
  approvalId: string | null; externalId: string | null; createdAt: string; updatedAt: string;
}
/** A drafted recruiter email, with the sentences of the model's draft that were left out and why. */
export type DraftedEmail = EmailDraft & { notes?: string[] };

export interface AgentToolCall { toolName: string; inputSummary: string; outputSummary: string; succeeded: boolean; at: string; durationMs: number; /** The prompt and its version the tool asked the AI provider with. */ prompt?: string | null; }
export interface AgentRun {
  id: string; agentName: string; workflow: string; jobId: string | null; status: 'RUNNING' | 'COMPLETED' | 'FAILED'; mode: ExecutionMode;
  startedAt: string; completedAt: string | null; error: string | null; llmProvider: string; toolCalls: AgentToolCall[];
}

export interface AuditEvent { id: string; action: string; targetType: string; targetId: string; outcome: string; details: string | null; correlationId?: string | null; at: string; }

/** A posting in scope that was not imported because too few of the skills it names are verified skills. It is shown, not stored. */
export interface BorderlinePosting {
  title: string; company: string; location: string; source: string; url: string;
  /** Null when the posting names too few skills the app knows for a share to be worked out. */
  skillCoveragePercent: number | null;
}

/** How a source answered: in full, in part, not at all, or it was not asked. */
export type JobSourceState = 'OK' | 'PARTIAL' | 'FAILED' | 'DISABLED';

/** What one source gave to a discovery run, and how complete that is. */
export interface JobSourceStatus {
  source: string; status: JobSourceState;
  /** The boards, accounts or pages that were asked, and how many of them answered. */
  asked: number; answered: number;
  /** The postings the source listed, and how many of them were kept: those close to a role, or that name a verified skill. */
  postingsRead: number; postingsKept: number;
  /** What went wrong, the first ones of `problemCount`. A source that was not asked says why here. */
  problems: string[]; problemCount: number;
  elapsedMilliseconds: number;
  /** When the source was asked. Before this run when the answer to the same search was used again. */
  readAt: string | null; fromMemory: boolean;
}

export interface JobDiscoveryResult {
  /** `sources` names the sources that gave postings; `sourceStatuses` says how every source answered. */
  jobs: Job[]; imported: number; updated: number; skipped: number; sources: string[]; notes: string[];
  sourceStatuses: JobSourceStatus[];
  /** The sponsorship setting the run used. */
  sponsorshipMode: SponsorshipMode;
  /** The share of a posting's skills that had to be verified skills in this run. */
  minimumSkillCoveragePercent: number;
  /** How many postings in scope were below that share, and the closest of them. */
  belowSkillThreshold: number;
  borderline: BorderlinePosting[];
}

/** `notes` says what was not produced or was left out, and why. */
export interface JobPipelineResult { run: AgentRun; job: Job; resume: ResumeVersion | null; coverLetter: EmailDraft | null; resumeApproval: ApprovalRequest | null; notes?: string[]; }

export interface Settings { mode: ExecutionMode; llmProvider: string; llmDisplayName: string; llmBaseUrl: string; llmConfigured: boolean; llmModel: string; openAiConfigured: boolean; masterResumePath: string; masterResumeExists: boolean; dataDirectory: string; masterResumeWarning?: string | null; countryResumePaths?: Record<string, string> | null; llmWarning?: string | null; }
/** A role the user looks for, with the other words postings use for it. */
export interface RoleFamily { name: string; aliases: string[]; }
export type WorkMode = 'Remote' | 'Hybrid' | 'Onsite';

/** The starting values of the app's configuration. They apply to a setting only while the user has saved nothing for it. */
export interface JobSearchDefaults { roleFamilies: RoleFamily[]; countries: string[]; priorityCountries: string[]; minimumSkillCoveragePercent: number; /** The fit score from which a job is marked as qualified while the user has saved none. */ minimumFitScore: number; }

/** What a search uses now: for each setting the saved value, or the starting value while none is saved. */
export interface EffectiveJobSearchPreferences {
  roleFamilies: RoleFamily[]; rolesAreDefaults: boolean;
  countries: string[]; countriesAreDefaults: boolean;
  priorityCountries: string[]; workModes: WorkMode[];
  minimumSkillCoveragePercent: number; minimumSkillCoverageIsDefault: boolean;
  /** The fit score from which an analysed job is marked as qualified, and whether that is the starting value. */
  minimumFitScore: number; minimumFitScoreIsDefault: boolean;
  /** Whether a remote role that names no place is in scope. It is, until the user says otherwise. */
  includeRemoteWithoutArea: boolean;
  locationKeywords: string[];
  /** Countries searched that the app knows no city and no other name of. They are found by their name only. */
  countriesMatchedByNameOnly: string[];
}

/** What the user saved, beside the starting values and what a search uses. */
export interface JobSearchPreferences {
  preferredCountries: string[];
  priorityCountries: string[];
  linkedInProfileUrl: string | null;
  resumeLinkedInProfileUrl: string | null;
  effectiveLinkedInProfileUrl: string | null;
  /** The names of `roleFamilies`, as earlier versions returned them. */
  preferredRoles: string[];
  roleFamilies: RoleFamily[];
  /** The one work mode when exactly one is chosen, as earlier versions returned it. */
  workMode: string | null;
  workModes: WorkMode[];
  salaryExpectation: string | null;
  workAuthorization: string | null;
  sponsorshipMode: SponsorshipMode;
  /** Null until the user has saved one; the starting value applies until then. */
  minimumSkillCoveragePercent: number | null;
  /** The user's own minimum fit score. Null while none is saved: the starting value then applies. */
  minimumFitScore: number | null;
  /** Null until the user has decided; such roles count until then. */
  includeRemoteWithoutArea: boolean | null;
  /** Places the user also looks in, as postings write them. */
  locationKeywords: string[];
  /** The countries the app can tell from a location, for the form to offer. */
  knownCountries: string[];
  /** The job sources of the app, in the order they are asked, and those of them the user switched off. */
  knownSources: string[];
  disabledSources: string[];
  /** The personal details the user chose to have on a resume. None unless chosen; an earlier API leaves it out. */
  resumePersonalDetails?: string[] | null;
  defaults: JobSearchDefaults;
  effective: EffectiveJobSearchPreferences;
}

/**
 * What the preferences form saves. Every setting the user has chosen is named, so that nothing is left to what the
 * API keeps. The two that have a starting value are named only once the user has decided them: a save of something
 * else must not write the starting value into the user's data.
 */
export interface JobSearchPreferencesUpdate {
  preferredCountries: string[]; priorityCountries: string[]; roleFamilies: RoleFamily[]; workModes: WorkMode[];
  /** The user's own minimum. Left out while the field is empty. */
  minimumSkillCoveragePercent?: number;
  /** Takes a saved minimum away, so that the starting value applies again. */
  resetMinimumSkillCoveragePercent?: boolean;
  /** The user's own minimum fit score. Left out while the field is empty. */
  minimumFitScore?: number;
  /** Takes a saved minimum fit score away, so that the starting value applies again. */
  resetMinimumFitScore?: boolean;
  sponsorshipMode: SponsorshipMode;
  /** Left out until the user has ticked or cleared the box, or had decided it before. */
  includeRemoteWithoutArea?: boolean;
  locationKeywords: string[];
  /** The sources that are not to be asked. Left out when the app named no source to choose from. */
  disabledSources?: string[];
  /** The personal details chosen for a resume; an empty list chooses none. */
  resumePersonalDetails: string[];
  linkedInProfileUrl: string | null; salaryExpectation: string | null; workAuthorization: string | null;
}
export interface GoogleOAuthSettings { clientId: string; redirectUri: string; clientSecretConfigured: boolean; configured: boolean; }
export interface GoogleStatus { configured: boolean; connected: boolean; accountEmail?: string | null; }
export interface JobPostingDraft { url: string; title: string | null; company: string | null; location: string | null; description: string; source: string; warnings: string[]; }
export interface InterviewResource { title: string; url: string; provider: string; kind: 'video' | 'website' | 'search'; why: string | null; }
export interface InterviewResourceGroup { topic: string; resources: InterviewResource[]; }
export interface InterviewPrepPlan { jobId: string; jobTitle: string; company: string; focusSkills: string[]; groups: InterviewResourceGroup[]; generatedAt: string; }

export type InterviewQuestionKind = 'SKILL' | 'RESPONSIBILITY' | 'SENIORITY';
/** A point of an answer, made of the verified facts it cites: their own words (RULES), or the AI provider's wording of them (AI). */
export interface OutlinePoint { text: string; factIds: string[]; source: 'RULES' | 'AI'; }
export interface InterviewQuestion {
  id: string; kind: InterviewQuestionKind; text: string; restsOn: string; outline: OutlinePoint[]; userNotes: string | null;
  /** Kept for the user's notes, although the posting no longer leads to it. */
  noLongerInPosting: boolean; isGap: boolean;
}
export type InterviewKind = 'SCREENING' | 'TECHNICAL' | 'HR' | 'ONSITE' | 'OTHER';
export interface ScheduledInterview { id: string; kind: InterviewKind; at: string | null; notes: string | null; createdAt: string; }
export interface InterviewPlan {
  jobId: string; rulesVersion: number; questions: InterviewQuestion[]; interviews: ScheduledInterview[]; builtAt: string | null; updatedAt: string;
  wordedBy: string | null; wordedByModel: string | null; buildNotes: string[] | null;
}
export interface InterviewRequest { kind: string; at: string | null; notes: string | null; }

export interface SubmissionField { label: string; value: string | null; required: boolean; source: string; }
export interface SubmissionPackage {
  id: string; jobId: string; applicationId: string; url: string; adapter: string;
  resumeFilePath: string; resumeSha256: string; coverLetterText: string | null;
  fields: SubmissionField[]; unansweredFields: string[]; screenshotPath: string | null;
  status: 'PREPARED' | 'NEEDS_ANSWERS' | 'AWAITING_APPROVAL' | 'SUBMITTED' | 'FAILED';
  approvalId: string | null; createdAt: string; updatedAt: string; sessionId: string | null;
  confirmationText: string | null; readyForApproval: boolean;
}
export interface SiteSetting { adapter: string; enabled: boolean; dailyCap: number; submittedToday: number; }
