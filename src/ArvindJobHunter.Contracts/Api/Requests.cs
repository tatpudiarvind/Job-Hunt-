using System.ComponentModel.DataAnnotations;

namespace ArvindJobHunter.Contracts.Api;

public sealed record AuthRequest([property: Required] string Username, [property: Required] string Password);

/// <summary>The owner proves who they are with the current password or, when it is forgotten, with the recovery code.</summary>
public sealed record ResetPasswordRequest([property: Required] string Username, string? CurrentPassword, [property: Required] string NewPassword, string? RecoveryCode = null);

/// <summary><c>RecoveryCodeSet</c> is told to the signed-in owner only.</summary>
public sealed record AuthStatusResponse(bool Configured, bool Authenticated, bool? RecoveryCodeSet = null);

/// <summary>
/// A recovery code issued by the request, or null when none was. It is shown this once: only a hash of it is kept,
/// so it cannot be read again.
/// </summary>
public sealed record RecoveryCodeResponse(string? RecoveryCode);

public sealed record IssueRecoveryCodeRequest([property: Required] string Password);

public sealed record SessionResponse(string Token, DateTimeOffset ExpiresAt, Guid UserId);

public sealed record CreateFactRequest(
    [property: Required] string FactType,
    [property: Required] string Name,
    [property: Required] string Value,
    string? SourceReference);

/// <summary>The new wording of a fact. Saving it withdraws the fact's verification.</summary>
public sealed record UpdateFactRequest(
    [property: Required] string Name,
    [property: Required] string Value);

/// <summary>
/// The fact that says the same as the fact in the route. It is removed, and the documents it was read from are kept
/// with the fact in the route, whose wording and verification do not change.
/// </summary>
public sealed record MergeFactsRequest([property: Required] Guid MergeFactId);

public sealed record CreateJobRequest(
    [property: Required, MaxLength(200)] string Title,
    [property: Required, MaxLength(200)] string Company,
    [property: MaxLength(200)] string? Location,
    [property: MaxLength(100)] string? Source,
    [property: MaxLength(2000)] string? Url,
    [property: Required] string Description);

public sealed record ApprovalDecisionRequest(string? Note);

public sealed record ExecuteApprovalRequest([property: Required] string IdempotencyKey);

public sealed record TransitionApplicationRequest([property: Required] string Status, string? Reason);

public sealed record CreateEmailDraftRequest(
    Guid? JobId,
    [property: Required] string Kind,
    [property: Required] string To,
    [property: Required] string Subject,
    [property: Required] string Body);

public sealed record UpdateEmailDraftRequest(
    [property: Required] string To,
    [property: Required] string Subject,
    [property: Required] string Body);

public sealed record SettingsResponse(string Mode, string LlmProvider, string LlmDisplayName, string LlmBaseUrl, bool LlmConfigured, string LlmModel, bool OpenAiConfigured, string MasterResumePath, bool MasterResumeExists, string DataDirectory, string? MasterResumeWarning = null, IReadOnlyDictionary<string, string>? CountryResumePaths = null, string? LlmWarning = null);

public sealed record SetJobCountryRequest(string? CountryCode);

/// <summary>The user's status for what a posting says about sponsorship. Without a status, what the posting says is used again.</summary>
public sealed record SetSponsorshipRequest(string? Status, string? Note);

public sealed record SetResumeTemplateRequest(string Template);

/// <summary>The user's decision on one proposed resume change: ACCEPTED, REJECTED, or PROPOSED to undecide it.</summary>
public sealed record ResumeChangeDecisionRequest(string? Status);

public sealed record GoogleOAuthSettingsResponse(string ClientId, string RedirectUri, bool ClientSecretConfigured, bool Configured);

/// <summary>A role the user looks for, with the other words postings use for it.</summary>
public sealed record RoleFamilyDto(string? Name, IReadOnlyList<string>? Aliases = null);

/// <summary>The starting values of the configuration. They apply to a setting only while the user has saved nothing for it.</summary>
public sealed record JobSearchDefaultsResponse(
    IReadOnlyList<RoleFamilyDto> RoleFamilies,
    IReadOnlyList<string> Countries,
    IReadOnlyList<string> PriorityCountries,
    int MinimumSkillCoveragePercent,
    int MinimumFitScore = 60);

/// <summary>What a search uses now: for each setting the saved value, or the starting value while none is saved.</summary>
public sealed record EffectiveJobSearchPreferencesResponse(
    IReadOnlyList<RoleFamilyDto> RoleFamilies,
    bool RolesAreDefaults,
    IReadOnlyList<string> Countries,
    bool CountriesAreDefaults,
    IReadOnlyList<string> PriorityCountries,
    IReadOnlyList<string> WorkModes,
    int MinimumSkillCoveragePercent,
    bool MinimumSkillCoverageIsDefault,
    bool IncludeRemoteWithoutArea = true,
    IReadOnlyList<string>? LocationKeywords = null,
    // Target countries the application knows no city and no other name of. They are looked for by their name only.
    IReadOnlyList<string>? CountriesMatchedByNameOnly = null,
    // The fit score from which an analysed job is marked as qualified, and whether that is the starting value.
    int MinimumFitScore = 60,
    bool MinimumFitScoreIsDefault = true);

/// <summary>
/// What the user saved, beside the starting values and what a search uses. <c>PreferredRoles</c> holds the names of
/// <c>RoleFamilies</c>, and <c>WorkMode</c> the one work mode when exactly one is chosen, as earlier versions returned them.
/// </summary>
public sealed record JobSearchPreferencesResponse(
    IReadOnlyList<string> PreferredCountries,
    string? LinkedInProfileUrl,
    string? ResumeLinkedInProfileUrl,
    string? EffectiveLinkedInProfileUrl,
    IReadOnlyList<string> PreferredRoles,
    string? WorkMode,
    string? SalaryExpectation,
    string? WorkAuthorization,
    string SponsorshipMode = "RELAXED",
    IReadOnlyList<RoleFamilyDto>? RoleFamilies = null,
    IReadOnlyList<string>? PriorityCountries = null,
    IReadOnlyList<string>? WorkModes = null,
    int? MinimumSkillCoveragePercent = null,
    JobSearchDefaultsResponse? Defaults = null,
    EffectiveJobSearchPreferencesResponse? Effective = null,
    // Null while the user has not decided: such roles then count.
    bool? IncludeRemoteWithoutArea = null,
    IReadOnlyList<string>? LocationKeywords = null,
    // The countries the application can tell from a location, for the form to offer.
    IReadOnlyList<string>? KnownCountries = null,
    // Null while the user has saved none: the starting value then applies.
    int? MinimumFitScore = null,
    // The job sources the user switched off, and the sources there are, for the form to offer.
    IReadOnlyList<string>? DisabledSources = null,
    IReadOnlyList<string>? KnownSources = null,
    // The personal details the user chose to have on a resume (photo, dateOfBirth, nationality, maritalStatus).
    IReadOnlyList<string>? ResumePersonalDetails = null);

public sealed record UpdateSettingsRequest(string? Mode, string? LlmProvider, string? LlmDisplayName, string? LlmBaseUrl, string? LlmApiKey, string? LlmModel, string? MasterResumePath);

/// <summary>
/// The settings up to <c>WorkAuthorization</c> are replaced by what the request holds. Each later one is kept as saved
/// when the request leaves it out. <c>RoleFamilies</c> stands in for <c>PreferredRoles</c>, and <c>WorkModes</c> for
/// <c>WorkMode</c>, when the request names them. <c>ResetMinimumSkillCoveragePercent</c> takes the saved minimum away,
/// so that the starting value applies again; it cannot be combined with a minimum.
/// </summary>
public sealed record UpdateJobSearchPreferencesRequest(
    IReadOnlyList<string>? PreferredCountries,
    string? LinkedInProfileUrl,
    IReadOnlyList<string>? PreferredRoles,
    string? WorkMode,
    string? SalaryExpectation,
    string? WorkAuthorization,
    string? SponsorshipMode = null,
    IReadOnlyList<RoleFamilyDto>? RoleFamilies = null,
    IReadOnlyList<string>? PriorityCountries = null,
    IReadOnlyList<string>? WorkModes = null,
    int? MinimumSkillCoveragePercent = null,
    bool? IncludeRemoteWithoutArea = null,
    IReadOnlyList<string>? LocationKeywords = null,
    bool? ResetMinimumSkillCoveragePercent = null,
    // The fit score from which a job is marked as qualified. Left out, the saved one stays; reset, the starting value applies again.
    int? MinimumFitScore = null,
    bool? ResetMinimumFitScore = null,
    // The job sources that are not asked. Left out, the saved switches stay; an empty list switches every source on.
    IReadOnlyList<string>? DisabledSources = null,
    // The personal details chosen for a resume. Left out, the saved choice stays; an empty list chooses none.
    IReadOnlyList<string>? ResumePersonalDetails = null);

public sealed record UpdateGoogleOAuthSettingsRequest(
    [property: Required] string ClientId,
    string? ClientSecret,
    [property: Required] string RedirectUri);

public sealed record ResumePreviewParagraph(int Index, string Text, string? Style);

public sealed record ResumePreviewResponse(Guid Id, Guid JobId, string Status, IReadOnlyList<ResumePreviewParagraph> Paragraphs, DateTimeOffset GeneratedAt, TemplateFidelityResponse? TemplateFidelity = null);

public sealed record TemplateFidelityResponse(bool TemplatePreserved, IReadOnlyList<string> Issues, int MasterPageEstimate, int TailoredPageEstimate);

/// <summary>An error or warning reported by the browser so it lands in the same Markdown log as server events.</summary>
public sealed record ClientLogRequest(
    string? Level,
    [property: Required, MaxLength(2000)] string Message,
    [property: MaxLength(500)] string? Url,
    [property: MaxLength(8000)] string? Stack);

public sealed record DashboardResponse(
    int Jobs,
    int QualifiedJobs,
    int Applications,
    int PendingApprovals,
    int AgentRuns,
    int ExternalActions,
    int VerifiedFacts,
    string Mode,
    string LlmProvider,
    int FactsNeedingReview = 0);

// Browser auto-apply: API <-> Worker and API <-> Web.
public sealed record FillFieldDto(string Label, string? Value, bool Required, string Source);

public sealed record FillPreviewRequest(
    string Url,
    string ResumeFilePath,
    string? CoverLetterText,
    IReadOnlyDictionary<string, string> Answers,
    string? Adapter = null,
    string? CoverLetterFilePath = null);

public sealed record FillPreviewResponse(
    string SessionId,
    string Adapter,
    IReadOnlyList<FillFieldDto> Fields,
    IReadOnlyList<string> UnansweredFields,
    string? ScreenshotPath,
    string? Blocker = null);

public sealed record SubmitRequest(string SessionId, string ExpectedPayloadHash, string IdempotencyKey);

public sealed record SubmitResponse(bool Submitted, string? ConfirmationText, string? ScreenshotPath, string? Error = null);

public sealed record SiteSettingsDto(string Adapter, bool Enabled, int DailyCap, int SubmittedToday = 0);

public sealed record UpdateSiteSettingsRequest(IReadOnlyList<SiteSettingsDto> Sites);

public sealed record PrepareSubmissionRequest(Guid? ResumeVersionId = null, string? Adapter = null);

public sealed record AnswerSubmissionRequest(IReadOnlyDictionary<string, string> Answers);
