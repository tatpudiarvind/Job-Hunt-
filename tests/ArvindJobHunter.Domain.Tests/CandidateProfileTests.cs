using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

public sealed class CandidateProfileTests
{
    private static readonly Guid Id = Guid.Parse("4f1f0ce8-b352-499d-86b4-1b6102cd873b");

    [Fact]
    public void ANewProfile_RecordsEachFieldItWasGiven_AsItsFirstRevision()
    {
        var profile = new CandidateProfile(Id, " Asha Verma ", "Staff Engineer", " ", ProfileChange.ResumeImport, "master-resume.docx");

        Assert.Equal((1, profile.CreatedAt), (profile.Revision, profile.UpdatedAt));
        Assert.NotNull(profile.CreatedAt);
        Assert.Equal([(CandidateProfile.NameField, (string?)null, (string?)"Asha Verma"), (CandidateProfile.CurrentRoleField, null, "Staff Engineer")],
            profile.History.Select(change => (change.Field, change.From, change.To)));
        Assert.All(profile.History, change => Assert.Equal((1, ProfileChange.ResumeImport, "master-resume.docx"), (change.Revision, change.Source, change.SourceReference)));
    }

    [Fact]
    public void Update_RecordsOnlyTheFieldsThatChanged_AsOneRevision_AndTheSameValuesChangeNothing()
    {
        var profile = new CandidateProfile(Id, "Asha Verma", "Staff Engineer", "Fabrikam");
        var created = profile.UpdatedAt;

        Assert.Empty(profile.Update(" Asha Verma", "Staff Engineer ", "Fabrikam"));
        Assert.Equal((1, created, 3), (profile.Revision, profile.UpdatedAt, profile.History.Count));

        var changed = profile.Update("Asha Verma", "Principal Engineer", null);

        Assert.Equal([CandidateProfile.CurrentRoleField, CandidateProfile.CurrentCompanyField], changed);
        Assert.Equal(2, profile.Revision);
        Assert.Equal([("Staff Engineer", (string?)"Principal Engineer"), ("Fabrikam", null)],
            profile.History.Where(change => change.Revision == 2).Select(change => ((string?)change.From, change.To)));
        Assert.All(profile.History.Where(change => change.Revision == 2), change => Assert.Equal(ProfileChange.Manual, change.Source));
        // Letter case is part of a value.
        Assert.Single(profile.Update("asha verma", "Principal Engineer", null));
    }

    [Fact]
    public void History_KeepsOnlyTheMostRecentChanges()
    {
        var profile = new CandidateProfile(Id, "Asha Verma", "Engineer 0", null);

        for (var i = 1; i <= CandidateProfile.MaxHistory + 5; i++) profile.Update("Asha Verma", $"Engineer {i}", null);

        Assert.Equal(CandidateProfile.MaxHistory, profile.History.Count);
        Assert.Equal(CandidateProfile.MaxHistory + 6, profile.Revision);
        Assert.Equal($"Engineer {CandidateProfile.MaxHistory + 5}", profile.History[^1].To);
        Assert.True(profile.History.Zip(profile.History.Skip(1)).All(pair => pair.First.Revision <= pair.Second.Revision));
    }

    [Fact]
    public void Restore_KeepsWhatWasStored_AndRecordsNothing_WhileAProfileOfAnEarlierVersionHasNoTimes()
    {
        var at = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var stored = new[] { new ProfileChange(at, 3, CandidateProfile.CurrentRoleField, "Engineer", "Staff Engineer", ProfileChange.Manual) };

        var restored = CandidateProfile.Restore(Id, "Asha Verma", "Staff Engineer", "Fabrikam", at.AddDays(-30), at, 3, stored);
        var earlier = CandidateProfile.Restore(Id, "Asha Verma", "Staff Engineer", "Fabrikam", null, null, 0, null);

        Assert.Equal((at.AddDays(-30), at, 3), (restored.CreatedAt!.Value, restored.UpdatedAt!.Value, restored.Revision));
        Assert.Equal(stored, restored.History);
        Assert.Equal(((DateTimeOffset?)null, (DateTimeOffset?)null, 0), (earlier.CreatedAt, earlier.UpdatedAt, earlier.Revision));
        Assert.Empty(earlier.History);

        // Its first change is the first that is recorded.
        earlier.Update("Asha Verma", "Principal Engineer", "Fabrikam");
        Assert.Equal((1, (DateTimeOffset?)null), (earlier.Revision, earlier.CreatedAt));
        Assert.Equal(("Staff Engineer", "Principal Engineer"), (Assert.Single(earlier.History).From, earlier.History[0].To));
    }

    [Theory]
    [InlineData("", "Engineer")]
    [InlineData("Asha", " ")]
    public void Update_NeedsANameAndARole(string name, string role)
    {
        var profile = new CandidateProfile(Id, "Asha Verma", "Staff Engineer", null);

        Assert.Throws<ArgumentException>(() => profile.Update(name, role, null));
        Assert.Equal(1, profile.Revision);
    }
}