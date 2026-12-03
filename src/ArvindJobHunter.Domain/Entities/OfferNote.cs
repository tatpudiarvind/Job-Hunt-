using System.Text.RegularExpressions;

namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// The notes of an offer for one application, as the user enters them. Nothing in them is converted, estimated or
/// compared with a market: an amount is the user's figure, in the currency the user names, for the period the user
/// names. The application's id is the note's key; an application has one note at most.
/// </summary>
public sealed partial record OfferNote(
    Guid ApplicationId,
    Guid JobId,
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
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public const int MaxTextLength = 1000;
    public static readonly IReadOnlyList<string> PayPeriods = ["YEAR", "MONTH", "DAY", "HOUR"];
    public static readonly IReadOnlyList<string> WorkModes = ["REMOTE", "HYBRID", "ONSITE"];

    /// <summary>
    /// The note as the user entered it, tidied: texts trimmed, an empty text left out, the currency and the codes in
    /// capitals. Whether it may be saved is said by <see cref="Problems"/>.
    /// </summary>
    public static OfferNote Entered(Guid applicationId, Guid jobId, decimal? basePay, string? currency, string? payPeriod, string? bonus, string? equity,
        string? location, string? workMode, DateOnly? startDate, DateOnly? respondBy, string? benefits, string? notes, DateTimeOffset now) =>
        new(applicationId, jobId, basePay, Code(currency), Code(payPeriod), Text(bonus), Text(equity), Text(location), Code(workMode),
            startDate, respondBy, Text(benefits), Text(notes), now, now);

    /// <summary>What stops the note from being saved, by field; none when it may be saved.</summary>
    public IReadOnlyDictionary<string, string[]> Problems()
    {
        var problems = new Dictionary<string, string[]>();
        if (BasePay is < 0) problems["basePay"] = ["The base pay cannot be below zero."];
        if (Currency is not null && !CurrencyCode().IsMatch(Currency))
            problems["currency"] = ["The currency is a code of three letters, such as EUR, GBP or USD."];
        else if (BasePay is not null && Currency is null)
            problems["currency"] = ["Name the currency of the base pay, such as EUR, GBP or USD."];
        if (PayPeriod is not null && !PayPeriods.Contains(PayPeriod))
            problems["payPeriod"] = [$"The pay period is one of {string.Join(", ", PayPeriods)}."];
        else if (BasePay is not null && PayPeriod is null)
            problems["payPeriod"] = ["Say what period the base pay is for: a year, a month, a day or an hour."];
        if (WorkMode is not null && !WorkModes.Contains(WorkMode))
            problems["workMode"] = [$"The work mode is one of {string.Join(", ", WorkModes)}."];
        foreach (var (field, text) in Texts().Where(entry => entry.Text?.Length > MaxTextLength))
            problems[field] = [$"Keep this to {MaxTextLength:N0} characters; it has {text!.Length:N0}."];
        if (problems.Count == 0 && IsEmpty) problems[""] = ["Enter at least one detail of the offer."];
        return problems;
    }

    /// <summary>The names of the fields the user filled in, for an audit record that holds no amounts.</summary>
    public IReadOnlyList<string> FieldsEntered() =>
        new (bool Entered, string Name)[]
        {
            (BasePay is not null, "base pay"), (Currency is not null, "currency"), (PayPeriod is not null, "pay period"),
            (Bonus is not null, "bonus"), (Equity is not null, "equity"), (Location is not null, "location"), (WorkMode is not null, "work mode"),
            (StartDate is not null, "start date"), (RespondBy is not null, "respond by"), (Benefits is not null, "benefits"), (Notes is not null, "notes")
        }.Where(field => field.Entered).Select(field => field.Name).ToList();

    private bool IsEmpty => FieldsEntered().Count == 0;

    private IEnumerable<(string Field, string? Text)> Texts() =>
        [("bonus", Bonus), ("equity", Equity), ("location", Location), ("benefits", Benefits), ("notes", Notes)];

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Code(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyCode();
}
