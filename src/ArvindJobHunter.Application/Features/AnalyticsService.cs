using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>A count out of a total, with the share only when the total is large enough to compare.</summary>
/// <param name="Percent">The share, rounded; null when <paramref name="Of"/> is under the minimum: too few to compare.</param>
public sealed record Ratio(int Count, int Of, int? Percent);

/// <summary>A stage of the funnel: how many applications got at least this far, and how many got no further.</summary>
/// <param name="FromPrevious">Of the applications that reached the stage before, how many reached this one. None for the first.</param>
/// <param name="JobIds">The jobs whose applications reached the stage.</param>
public sealed record FunnelStage(string Key, string Label, int Reached, int StoppedHere, Ratio? FromPrevious, IReadOnlyList<Guid> JobIds);

/// <summary>
/// What came back from the applications sent: a reply, an interview or an offer; or a rejection, counted apart, when
/// it was the only answer.
/// </summary>
public sealed record ResponseFigures(int Applied, Ratio Responses, int Replies, int Rejections, Ratio Interviews, Ratio Offers,
    IReadOnlyList<Guid> ReplyJobIds, IReadOnlyList<Guid> RejectionJobIds);

/// <summary>The jobs of one source, role family, country or resume, and how far their applications got.</summary>
public sealed record GroupFigures(string Label, int Found, int Applied, Ratio Responses, Ratio Interviews, int Offers, IReadOnlyList<Guid> JobIds);

/// <summary>How often a reason was given. <c>Code</c> is null for the jobs or applications that have none.</summary>
public sealed record ReasonCount(string? Code, string Label, int Count, IReadOnlyList<Guid> JobIds);

/// <summary>How many applications a stage of the funnel holds for one question, such as where a rejection came.</summary>
public sealed record StageCount(string Key, string Label, int Count, IReadOnlyList<Guid> JobIds);

/// <summary>A move in the history of an application that no audit event records.</summary>
public sealed record UnmatchedMove(Guid ApplicationId, Guid JobId, string? From, string To, DateTimeOffset At);

/// <summary>An audit event of a move that the history of its application does not hold.</summary>
public sealed record UnmatchedEvent(Guid EventId, Guid ApplicationId, Guid JobId, string To, DateTimeOffset At);

/// <summary>
/// The moves in the histories of the applications counted, paired with the audit log's events of them: the records the
/// figures rest on, checked against the second record the app keeps. The lists hold the latest
/// <see cref="AnalyticsService.MaxListed"/>; the counts hold all.
/// </summary>
/// <param name="EventsOfApplicationsNoLongerStored">Events, in the whole audit log, of applications deleted since.</param>
public sealed record AuditReconciliation(
    int Applications, int Moves, int Events,
    int MovesWithoutEventCount, IReadOnlyList<UnmatchedMove> MovesWithoutEvent,
    int EventsWithoutMoveCount, IReadOnlyList<UnmatchedEvent> EventsWithoutMove,
    int EventsOfApplicationsNoLongerStored);

/// <summary>A job counted, as a figure lists it, with its application and the furthest stage that reached.</summary>
public sealed record AnalyticsJob(Guid JobId, Guid? ApplicationId, string Title, string Company, DateTimeOffset FoundAt, JobStatus Status,
    ApplicationStatus? ApplicationStatus, string? FurthestStage);

/// <summary>
/// The figures of the jobs found in a range of time. Each figure names the jobs it counts (<see cref="Jobs"/>), and a
/// share is given only of at least <see cref="MinimumForRate"/>.
/// </summary>
public sealed record AnalyticsReport(
    DateTimeOffset From,
    DateTimeOffset To,
    int MinimumForRate,
    int JobsFound,
    IReadOnlyList<FunnelStage> Funnel,
    ResponseFigures Responses,
    IReadOnlyList<GroupFigures> BySource,
    IReadOnlyList<GroupFigures> ByRoleFamily,
    IReadOnlyList<GroupFigures> ByCountry,
    IReadOnlyList<GroupFigures> ByResume,
    IReadOnlyList<ReasonCount> DismissalReasons,
    IReadOnlyList<ReasonCount> ClosingReasons,
    IReadOnlyList<StageCount> RejectedAfter,
    SkillDemandReport SkillDemand,
    AuditReconciliation Reconciliation,
    IReadOnlyList<AnalyticsJob> Jobs);

/// <summary>
/// Figures of the job search, counted on request from the records that exist: the jobs, the histories of their
/// applications, the resume versions and the audit log. Nothing is stored for them and nothing is estimated. A job
/// counts in the range by the time it was found; its application counts at the furthest stage its history reached, not
/// where it stands now, since an application rejected after an interview had an interview.
/// </summary>
public sealed class AnalyticsService(
    IRepository<Job> jobs,
    IRepository<JobApplication> applications,
    IRepository<ResumeVersion> resumes,
    IAuditStore auditLog,
    ISkillDemandSource skillDemand,
    TimeProvider? clock = null)
{
    /// <summary>The smallest number a share is given of; below it the counts are shown, labelled too few to compare.</summary>
    public const int MinimumForRate = 20;

    /// <summary>The range when none is asked for: the last 90 days.</summary>
    public static readonly TimeSpan DefaultRange = TimeSpan.FromDays(90);

    /// <summary>The most moves and events listed in a reconciliation; the counts hold all.</summary>
    public const int MaxListed = 50;

    internal const string NotRecorded = "Not recorded";

    /// <summary>The stages of the funnel, in order, with the statuses that stand in each.</summary>
    private static readonly (string Key, string Label, ApplicationStatus[] Statuses)[] Stages =
    [
        ("FOUND", "Found", [ApplicationStatus.DISCOVERED, ApplicationStatus.MATCHED]),
        ("SHORTLISTED", "Shortlisted", [ApplicationStatus.SHORTLISTED]),
        ("PREPARED", "Resume prepared", [ApplicationStatus.RESUME_PREPARED, ApplicationStatus.AWAITING_APPROVAL]),
        ("APPROVED", "Approved", [ApplicationStatus.APPROVED]),
        ("APPLIED", "Applied", [ApplicationStatus.APPLIED, ApplicationStatus.RECRUITER_CONTACTED]),
        ("REPLIED", "Replied", [ApplicationStatus.RECRUITER_REPLIED]),
        ("INTERVIEW", "Interview", [ApplicationStatus.INTERVIEW, ApplicationStatus.TECHNICAL_INTERVIEW, ApplicationStatus.HR_INTERVIEW]),
        ("OFFER", "Offer", [ApplicationStatus.OFFER])
    ];

    private static readonly int Applied = StageIndex("APPLIED");
    private static readonly int Replied = StageIndex("REPLIED");
    private static readonly int Interviewed = StageIndex("INTERVIEW");
    private static readonly int Offered = StageIndex("OFFER");

    /// <param name="from">The start of the range, included; by default <see cref="DefaultRange"/> before <paramref name="to"/>.</param>
    /// <param name="to">The end of the range, not included; by default now.</param>
    /// <exception cref="ArgumentException">The range ends before it starts.</exception>
    public async Task<AnalyticsReport> GetAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        var end = to ?? (clock ?? TimeProvider.System).GetUtcNow();
        var start = from ?? end - DefaultRange;
        if (start >= end) throw new ArgumentException("The range has to end after it starts.", nameof(to));

        var found = (await jobs.ListAsync(cancellationToken)).Where(job => job.CreatedAt >= start && job.CreatedAt < end).OrderByDescending(job => job.CreatedAt).ToList();
        var allApplications = await applications.ListAsync(cancellationToken);
        var applicationOf = allApplications.GroupBy(application => application.JobId).ToDictionary(group => group.Key, group => group.OrderBy(a => a.CreatedAt).First());
        var versions = (await resumes.ListAsync(cancellationToken)).ToDictionary(version => version.Id);
        var counted = found.Select(job => new Counted(job, applicationOf.GetValueOrDefault(job.Id))).ToList();

        var funnel = Stages.Select((stage, index) =>
        {
            var reached = counted.Where(item => item.Furthest >= index).ToList();
            int? before = index == 0 ? null : counted.Count(item => item.Furthest >= index - 1);
            return new FunnelStage(stage.Key, stage.Label, reached.Count, counted.Count(item => item.Furthest == index),
                before is { } of ? Rate(reached.Count, of) : null, Ids(reached));
        }).ToList();

        var applied = counted.Where(item => item.Furthest >= Applied).ToList();
        var replies = applied.Where(item => item.Furthest >= Replied).ToList();
        // A rejection was the only answer when nothing better came before it.
        var rejections = applied.Where(item => item.Furthest < Replied && item.WasRejected).ToList();
        var responses = new ResponseFigures(applied.Count, Rate(replies.Count + rejections.Count, applied.Count), replies.Count, rejections.Count,
            Rate(applied.Count(item => item.Furthest >= Interviewed), applied.Count), Rate(applied.Count(item => item.Furthest >= Offered), applied.Count),
            Ids(replies), Ids(rejections));

        var rejectedAfter = counted.Where(item => item.WasRejected).GroupBy(item => item.FurthestBeforeRejection).OrderBy(group => group.Key)
            .Select(group => new StageCount(Stages[group.Key].Key, Stages[group.Key].Label, group.Count(), Ids(group))).ToList();

        var dismissalReasons = Reasons(counted.Where(item => item.Job.Status == JobStatus.DISMISSED), item => item.Job.Dismissal, OutcomeReasons.Dismissal);
        var closingReasons = Reasons(counted.Where(item => item.Application?.IsClosed() == true), item => item.Application!.ClosingReason, OutcomeReasons.Closing);

        return new AnalyticsReport(start, end, MinimumForRate, found.Count, funnel, responses,
            Groups(counted, item => SourceOf(item.Job)),
            Groups(counted, item => string.IsNullOrWhiteSpace(item.Job.RoleFamily) ? NotRecorded : item.Job.RoleFamily.Trim()),
            Groups(counted, item => CountryOf(item.Job)),
            Groups(counted, item => ResumeOf(item.Application, versions)),
            dismissalReasons, closingReasons, rejectedAfter,
            await skillDemand.SkillDemandAsync(cancellationToken, start, end),
            Reconcile(counted, allApplications, await auditLog.ListAsync(cancellationToken)),
            counted.Select(item => new AnalyticsJob(item.Job.Id, item.Application?.Id, item.Job.Title, item.Job.Company, item.Job.CreatedAt, item.Job.Status,
                item.Application?.Status, item.Application is null ? null : Stages[item.Furthest].Key)).ToList());
    }

    /// <summary>A job of the range with its application, and how far that application got.</summary>
    private sealed class Counted
    {
        public Counted(Job job, JobApplication? application)
        {
            Job = job;
            Application = application;
            var history = application?.History ?? [];
            Furthest = history.Select(move => Rank(move.To)).Append(application is null ? 0 : Rank(application.Status)).Max();
            var rejectedAt = history.ToList().FindIndex(move => move.To == ApplicationStatus.REJECTED);
            WasRejected = rejectedAt >= 0 || application?.Status == ApplicationStatus.REJECTED;
            FurthestBeforeRejection = rejectedAt >= 0 ? history.Take(rejectedAt).Select(move => Rank(move.To)).DefaultIfEmpty(0).Max() : Furthest;
        }

        public Job Job { get; }
        public JobApplication? Application { get; }
        public int Furthest { get; }
        public bool WasRejected { get; }
        public int FurthestBeforeRejection { get; }
    }

    /// <summary>The stage a status stands in; none, as the first stage, for a status that ends an application.</summary>
    private static int Rank(ApplicationStatus status) => Math.Max(0, Array.FindIndex(Stages, stage => stage.Statuses.Contains(status)));

    private static int StageIndex(string key) => Array.FindIndex(Stages, stage => stage.Key == key);

    private static Ratio Rate(int count, int of) =>
        new(count, of, of >= MinimumForRate ? (int)Math.Round(count * 100.0 / of, MidpointRounding.AwayFromZero) : null);

    private static List<Guid> Ids(IEnumerable<Counted> items) => items.Select(item => item.Job.Id).ToList();

    private static List<GroupFigures> Groups(IReadOnlyList<Counted> counted, Func<Counted, string> keyOf) => counted
        .GroupBy(keyOf, StringComparer.OrdinalIgnoreCase)
        .Select(group =>
        {
            var applied = group.Count(item => item.Furthest >= Applied);
            var responded = group.Count(item => item.Furthest >= Replied || (item.Furthest >= Applied && item.WasRejected));
            return new GroupFigures(group.Key, group.Count(), applied, Rate(responded, applied),
                Rate(group.Count(item => item.Furthest >= Interviewed), applied), group.Count(item => item.Furthest >= Offered), Ids(group));
        })
        .OrderByDescending(group => group.Found).ThenBy(group => group.Label, StringComparer.OrdinalIgnoreCase).ToList();

    private static List<ReasonCount> Reasons(IEnumerable<Counted> items, Func<Counted, OutcomeReason?> reasonOf, IReadOnlyList<ReasonChoice> choices) => items
        .GroupBy(item => reasonOf(item)?.Code)
        .Select(group => new ReasonCount(group.Key, group.Key is null ? "No reason given" : OutcomeReasons.LabelOf(choices, group.Key), group.Count(), Ids(group)))
        .OrderByDescending(reason => reason.Count).ThenBy(reason => reason.Code is null).ThenBy(reason => reason.Label, StringComparer.OrdinalIgnoreCase).ToList();

    private static string SourceOf(Job job) =>
        string.IsNullOrWhiteSpace(job.Source) ? NotRecorded
        : string.Equals(job.Source.Trim(), "MANUAL", StringComparison.OrdinalIgnoreCase) ? "Added by hand"
        : job.Source.Trim();

    /// <summary>The country the user set for the job, or else the first the posting names. A posting that names several counts under the first.</summary>
    private static string CountryOf(Job job) =>
        (job.CountryCode is { } code ? CountryCatalogue.Find(code)?.Name : null)
        ?? LocationNormalizer.Locate(job.Location, job.Description).Countries.FirstOrDefault()?.Name
        ?? "Not stated";

    /// <summary>The resume file the version the application goes ahead with was made from.</summary>
    private static string ResumeOf(JobApplication? application, IReadOnlyDictionary<Guid, ResumeVersion> versions) =>
        application?.ResumeVersionId is not { } id ? "No tailored resume"
        : versions.TryGetValue(id, out var version) && version.MasterPath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() is { } file ? file
        : NotRecorded;

    /// <summary>
    /// Pairs, for each application counted, the moves of its history with its <c>APPLICATION_TRANSITION</c> events: per
    /// status moved to, in time order. The first move of a history, its creation, is no move and has no such event.
    /// </summary>
    private static AuditReconciliation Reconcile(IReadOnlyList<Counted> counted, IReadOnlyList<JobApplication> allApplications, IReadOnlyList<AuditEvent> events)
    {
        var transitions = events.Where(e => e.Action == "APPLICATION_TRANSITION" && e.TargetType == nameof(JobApplication))
            .Select(e => (Event: e, ApplicationId: Guid.TryParse(e.TargetId, out var id) ? id : Guid.Empty)).ToList();
        var stored = allApplications.Select(application => application.Id).ToHashSet();
        var byApplication = transitions.GroupBy(t => t.ApplicationId).ToDictionary(group => group.Key, group => group.Select(t => t.Event).OrderBy(e => e.At).ToList());

        var movesWithout = new List<UnmatchedMove>();
        var eventsWithout = new List<UnmatchedEvent>();
        var (applicationCount, moveCount, eventCount) = (0, 0, 0);
        foreach (var application in counted.Select(item => item.Application).OfType<JobApplication>())
        {
            applicationCount++;
            var moves = application.History.Where(move => move.From is not null).ToList();
            var ofIt = byApplication.GetValueOrDefault(application.Id) ?? [];
            moveCount += moves.Count;
            eventCount += ofIt.Count;
            var unpaired = ofIt.ToList();
            foreach (var move in moves.OrderBy(move => move.At))
            {
                var paired = unpaired.FindIndex(e => string.Equals(e.Outcome, move.To.ToString(), StringComparison.OrdinalIgnoreCase));
                if (paired >= 0) unpaired.RemoveAt(paired);
                else movesWithout.Add(new UnmatchedMove(application.Id, application.JobId, move.From?.ToString(), move.To.ToString(), move.At));
            }

            eventsWithout.AddRange(unpaired.Select(e => new UnmatchedEvent(e.Id, application.Id, application.JobId, e.Outcome, e.At)));
        }

        return new AuditReconciliation(applicationCount, moveCount, eventCount,
            movesWithout.Count, movesWithout.OrderByDescending(move => move.At).Take(MaxListed).ToList(),
            eventsWithout.Count, eventsWithout.OrderByDescending(e => e.At).Take(MaxListed).ToList(),
            transitions.Count(t => !stored.Contains(t.ApplicationId)));
    }
}
