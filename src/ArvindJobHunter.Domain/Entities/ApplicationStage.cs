namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// A column of the application board: the statuses of one part of the pipeline. Every status is in exactly one stage.
/// The stages only group statuses; which moves are allowed is decided by <see cref="JobApplication"/> alone.
/// </summary>
public sealed record ApplicationStage(string Key, string Label, IReadOnlyList<ApplicationStatus> Statuses)
{
    public static readonly IReadOnlyList<ApplicationStage> All =
    [
        new("FOUND", "Found", [ApplicationStatus.DISCOVERED, ApplicationStatus.MATCHED, ApplicationStatus.SHORTLISTED]),
        new("PREPARING", "Preparing", [ApplicationStatus.RESUME_PREPARED, ApplicationStatus.AWAITING_APPROVAL, ApplicationStatus.APPROVED]),
        new("APPLIED", "Applied", [ApplicationStatus.APPLIED, ApplicationStatus.RECRUITER_CONTACTED, ApplicationStatus.RECRUITER_REPLIED]),
        new("INTERVIEWING", "Interviewing", [ApplicationStatus.INTERVIEW, ApplicationStatus.TECHNICAL_INTERVIEW, ApplicationStatus.HR_INTERVIEW]),
        new("OFFER", "Offer", [ApplicationStatus.OFFER]),
        new("CLOSED", "Closed", [ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN, ApplicationStatus.CLOSED])
    ];

    /// <summary>
    /// The statuses that the app also sets by itself, and when. A user may still set them by hand, for an application
    /// made outside the app; setting one by hand records no approval and sends nothing.
    /// </summary>
    public static readonly IReadOnlyDictionary<ApplicationStatus, string> SetByTheApp = new Dictionary<ApplicationStatus, string>
    {
        [ApplicationStatus.MATCHED] = "Set by the app when a job is matched against your profile.",
        [ApplicationStatus.SHORTLISTED] = "Set by the app when you choose \u201cPrepare application\u201d.",
        [ApplicationStatus.RESUME_PREPARED] = "Set by the app when resume changes are proposed.",
        [ApplicationStatus.AWAITING_APPROVAL] = "Set by the app when you ask for approval of resume changes. Set by hand, no approval is asked for.",
        [ApplicationStatus.APPROVED] = "Set by the app when you approve the resume changes. Set by hand, no approval is recorded.",
        [ApplicationStatus.APPLIED] = "Set by the app when an approved submission goes through in the browser, in Live mode.",
        [ApplicationStatus.RECRUITER_CONTACTED] = "Set by the app when an approved recruiter email is sent, or recorded outside Live mode."
    };

    public static ApplicationStage Of(ApplicationStatus status) => All.First(stage => stage.Statuses.Contains(status));
}
