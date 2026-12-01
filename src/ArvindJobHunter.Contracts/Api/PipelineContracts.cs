namespace ArvindJobHunter.Contracts.Api;

/// <summary>
/// The table of allowed moves between application statuses, the stages of the board and the statuses that the app
/// also sets by itself. The moves are those of the application's state machine; the board keeps no copy of them.
/// </summary>
public sealed record ApplicationTransitionsResponse(
    IReadOnlyDictionary<string, IReadOnlyList<string>> Moves,
    IReadOnlyList<ApplicationStageResponse> Stages,
    IReadOnlyDictionary<string, string> SetByTheApp);

public sealed record ApplicationStageResponse(string Key, string Label, IReadOnlyList<string> Statuses);

/// <summary>
/// The notes of an offer, as the user enters them. Nothing is converted, estimated or compared with a market.
/// </summary>
/// <param name="PayPeriod">YEAR, MONTH, DAY or HOUR.</param>
/// <param name="WorkMode">REMOTE, HYBRID or ONSITE.</param>
public sealed record OfferNoteRequest(
    decimal? BasePay,
    string? Currency,
    string? PayPeriod,
    string? Bonus,
    string? Equity,
    string? Location,
    string? WorkMode,
    DateOnly? StartDate,
    DateOnly? RespondBy,
    string? Benefits,
    string? Notes);

/// <summary>Builds the interview questions of a job again. With <see cref="WordWithAi"/> the outlines are worded by the AI provider.</summary>
public sealed record BuildInterviewPlanRequest(bool WordWithAi = false);

public sealed record InterviewQuestionNotesRequest(string? Notes);

/// <param name="Kind">What kind of interview: SCREENING, TECHNICAL, HR, ONSITE or OTHER.</param>
public sealed record InterviewRequest(string? Kind, DateTimeOffset? At, string? Notes);
