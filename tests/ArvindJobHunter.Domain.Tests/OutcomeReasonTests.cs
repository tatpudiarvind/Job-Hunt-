using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>A reason is what the user says from a short list, tidied, and nothing the app works out.</summary>
public sealed class OutcomeReasonTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AReason_IsOneOfTheList_InItsOwnSpelling_WithTheNoteTidied()
    {
        Assert.Equal(new OutcomeReason("PAY", "Below my range.", Now), OutcomeReasons.Given(OutcomeReasons.Dismissal, " pay ", "  Below my range.  ", Now));
        Assert.Null(OutcomeReasons.Given(OutcomeReasons.Closing, "NO_RESPONSE", "   ", Now).Note);
        Assert.Equal(OutcomeReason.MaxNoteLength, OutcomeReasons.Given(OutcomeReasons.Closing, "OTHER", new string('x', OutcomeReason.MaxNoteLength), Now).Note!.Length);
    }

    [Fact]
    public void AReasonOfTheOtherList_AnUnknownOne_OrANoteTooLong_IsRefused()
    {
        // A duplicate posting is a reason to dismiss a job, not one an application closes for.
        var unknown = Assert.Throws<ArgumentException>(() => OutcomeReasons.Given(OutcomeReasons.Closing, "DUPLICATE", null, Now));
        Assert.Equal("code", unknown.ParamName);
        Assert.Contains("NO_RESPONSE", unknown.Message);
        Assert.Equal("note", Assert.Throws<ArgumentException>(() => OutcomeReasons.Given(OutcomeReasons.Dismissal, "PAY", new string('x', OutcomeReason.MaxNoteLength + 1), Now)).ParamName);
    }

    [Fact]
    public void EachList_HasEachCodeOnce_AndALabelForIt()
    {
        foreach (var list in new[] { OutcomeReasons.Dismissal, OutcomeReasons.Closing })
        {
            Assert.Equal(list.Count, list.Select(choice => choice.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(list, choice => Assert.False(string.IsNullOrWhiteSpace(choice.Label)));
        }

        Assert.Equal("Took another offer", OutcomeReasons.LabelOf(OutcomeReasons.Closing, "ANOTHER_OFFER"));
        // A reason a later version no longer lists is shown as it was stored.
        Assert.Equal("RETIRED_REASON", OutcomeReasons.LabelOf(OutcomeReasons.Closing, "RETIRED_REASON"));
    }

    [Fact]
    public void DismissingAgain_ReplacesTheReason_AndWithoutOne_LeavesNone()
    {
        var job = Job.Create("Engineer", "Contoso", "Berlin", "MANUAL", null, "C# role");

        var dismissed = job.Dismiss(OutcomeReasons.Given(OutcomeReasons.Dismissal, "LEVEL", null, Now));
        Assert.Equal((JobStatus.DISMISSED, "LEVEL"), (dismissed.Status, dismissed.Dismissal!.Code));
        Assert.Null(dismissed.Dismiss().Dismissal);
    }
}
