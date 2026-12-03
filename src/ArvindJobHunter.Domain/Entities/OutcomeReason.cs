namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// Why the user dismissed a job, or why an application closed, as the user said it: one of a short list of reasons
/// and, if the user wrote one, a note. It is never required and never worked out by the app.
/// </summary>
/// <param name="Code">The reason, one of <see cref="OutcomeReasons.Dismissal"/> or <see cref="OutcomeReasons.Closing"/>.</param>
/// <param name="Note">What the user wrote beside it, at most <see cref="MaxNoteLength"/> characters.</param>
/// <param name="At">When the user gave it.</param>
public sealed record OutcomeReason(string Code, string? Note, DateTimeOffset At)
{
    public const int MaxNoteLength = 500;
}

/// <summary>A reason the user can give, with the words it is shown in.</summary>
public sealed record ReasonChoice(string Code, string Label);

/// <summary>The reasons a user can give for dismissing a job and for an application that closed.</summary>
public static class OutcomeReasons
{
    public static readonly IReadOnlyList<ReasonChoice> Dismissal =
    [
        new("SKILLS", "Skills do not fit"),
        new("LEVEL", "Level does not fit"),
        new("LOCATION", "Location or work mode"),
        new("SPONSORSHIP", "No visa sponsorship"),
        new("PAY", "Pay"),
        new("COMPANY", "The company"),
        new("ROLE", "Not a role I want"),
        new("POSTING_CLOSED", "Posting closed or filled"),
        new("DUPLICATE", "Same as another job"),
        new("OTHER", "Other")
    ];

    public static readonly IReadOnlyList<ReasonChoice> Closing =
    [
        new("NO_RESPONSE", "No response"),
        new("NO_REASON_GIVEN", "Turned down, no reason given"),
        new("SKILLS", "Skills"),
        new("LEVEL", "Level"),
        new("LOCATION", "Location or work mode"),
        new("SPONSORSHIP", "Visa sponsorship"),
        new("PAY", "Pay"),
        new("ANOTHER_OFFER", "Took another offer"),
        new("ROLE", "The role"),
        new("COMPANY", "The company"),
        new("POSITION_FILLED", "Position filled or closed"),
        new("OTHER", "Other")
    ];

    /// <summary>The reason as the user gave it: the code in capitals, the note tidied, an empty note none.</summary>
    /// <exception cref="ArgumentException">The code is none of <paramref name="choices"/>, or the note is too long.</exception>
    public static OutcomeReason Given(IReadOnlyList<ReasonChoice> choices, string code, string? note, DateTimeOffset at)
    {
        var known = choices.FirstOrDefault(choice => string.Equals(choice.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"Unknown reason '{code}'. Use one of: {string.Join(", ", choices.Select(choice => choice.Code))}.", nameof(code));
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text?.Length > OutcomeReason.MaxNoteLength)
            throw new ArgumentException($"A note has at most {OutcomeReason.MaxNoteLength} characters.", nameof(note));
        return new OutcomeReason(known.Code, text, at);
    }

    /// <summary>The words a reason is shown in; the code itself for a reason the list no longer has.</summary>
    public static string LabelOf(IReadOnlyList<ReasonChoice> choices, string code) =>
        choices.FirstOrDefault(choice => string.Equals(choice.Code, code, StringComparison.OrdinalIgnoreCase))?.Label ?? code;
}
