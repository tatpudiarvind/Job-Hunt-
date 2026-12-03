using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

public sealed class SponsorshipEvidenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();

    private static SponsorshipEvidence Read(SponsorshipStatus status) =>
        new(status, null, "MANUAL", Now.AddDays(-1), ClassifierVersion: 1);

    [Theory]
    [InlineData(SponsorshipStatus.EXPLICITLY_AVAILABLE, true, true, true)]
    [InlineData(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, false, true, true)]
    [InlineData(SponsorshipStatus.NOT_MENTIONED, false, true, true)]
    [InlineData(SponsorshipStatus.UNKNOWN, false, true, true)]
    [InlineData(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, false, false, true)]
    // The two names that earlier versions wrote. A keyword match is not an explicit offer, and a refusal stays a refusal.
    [InlineData(SponsorshipStatus.MENTIONED, false, true, true)]
    [InlineData(SponsorshipStatus.EXCLUDED, false, false, true)]
    public void EachSetting_LetsThroughWhatItsNameSays(SponsorshipStatus status, bool strict, bool relaxed, bool off)
    {
        Assert.Equal(strict, SponsorshipFilterMode.STRICT.Accepts(status));
        Assert.Equal(relaxed, SponsorshipFilterMode.RELAXED.Accepts(status));
        Assert.Equal(off, SponsorshipFilterMode.OFF.Accepts(status));
    }

    [Fact]
    public void TheSettingThatAppliesWhenNoneIsStored_IsRelaxed() =>
        Assert.Equal(SponsorshipFilterMode.RELAXED, default(SponsorshipFilterMode));

    [Theory]
    [InlineData(SponsorshipStatus.MENTIONED, false)]
    [InlineData(SponsorshipStatus.EXCLUDED, false)]
    [InlineData(SponsorshipStatus.UNKNOWN, true)]
    [InlineData(SponsorshipStatus.NOT_MENTIONED, true)]
    [InlineData(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, true)]
    [InlineData(SponsorshipStatus.EXPLICITLY_AVAILABLE, true)]
    [InlineData(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, true)]
    public void OnlyTheFiveStatusesOfThePlan_AreCurrent(SponsorshipStatus status, bool current) =>
        Assert.Equal(current, status.IsCurrent());

    [Fact]
    public void ACorrection_ReplacesTheStatus_AndKeepsWhatThePostingWasReadAs()
    {
        var read = Read(SponsorshipStatus.NOT_MENTIONED) with { Snippet = null };

        var corrected = read.CorrectedTo(SponsorshipStatus.EXPLICITLY_AVAILABLE, UserId, "  Confirmed by the recruiter.  ", Now);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, corrected.Status);
        Assert.Equal(new SponsorshipCorrection(SponsorshipStatus.NOT_MENTIONED, UserId, Now, "Confirmed by the recruiter."), corrected.Correction);
        Assert.Equal(read.CheckedAt, corrected.CheckedAt);
        Assert.Equal(read.ClassifierVersion, corrected.ClassifierVersion);
    }

    [Fact]
    public void ASecondCorrection_StillRemembersWhatThePostingWasReadAs_NotTheFirstCorrection()
    {
        var first = Read(SponsorshipStatus.NOT_MENTIONED).CorrectedTo(SponsorshipStatus.EXPLICITLY_AVAILABLE, UserId, null, Now);

        var second = first.CorrectedTo(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, UserId, null, Now.AddHours(1));

        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, second.Status);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, second.Correction!.ReadFromPosting);
        Assert.Equal(Now.AddHours(1), second.Correction.CorrectedAt);
        Assert.Null(second.Correction.Note);
    }

    [Theory]
    [InlineData(SponsorshipStatus.MENTIONED)]
    [InlineData(SponsorshipStatus.EXCLUDED)]
    public void AnEarlierStatusName_CannotBeChosen(SponsorshipStatus status) =>
        Assert.Throws<ArgumentException>(() => Read(SponsorshipStatus.NOT_MENTIONED).CorrectedTo(status, UserId, null, Now));

    [Fact]
    public void ANote_HasAtMostThreeHundredCharacters()
    {
        var read = Read(SponsorshipStatus.NOT_MENTIONED);

        Assert.Equal(300, read.CorrectedTo(SponsorshipStatus.UNKNOWN, UserId, new string('x', 300), Now).Correction!.Note!.Length);
        Assert.Throws<ArgumentException>(() => read.CorrectedTo(SponsorshipStatus.UNKNOWN, UserId, new string('x', 301), Now));
    }

    [Theory]
    [InlineData(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, true)]
    [InlineData(SponsorshipStatus.EXCLUDED, true)]
    [InlineData(SponsorshipStatus.EXPLICITLY_AVAILABLE, false)]
    [InlineData(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, false)]
    [InlineData(SponsorshipStatus.NOT_MENTIONED, false)]
    [InlineData(SponsorshipStatus.UNKNOWN, false)]
    [InlineData(SponsorshipStatus.MENTIONED, false)]
    public void OnlyARefusal_SaysThatSponsorshipIsNotAvailable(SponsorshipStatus status, bool refuses) =>
        Assert.Equal(refuses, Read(status).SaysNotAvailable());
}
