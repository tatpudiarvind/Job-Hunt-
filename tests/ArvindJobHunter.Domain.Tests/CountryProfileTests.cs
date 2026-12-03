using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

public sealed class CountryProfileTests
{
    [Theory]
    [InlineData("London, UK (Hybrid)", "GB")]
    [InlineData("Berlin, Germany", "DE")]
    [InlineData("München", "DE")]
    [InlineData("Dubai - UAE", "AE")]
    [InlineData("Remote - Singapore", "SG")]
    [InlineData("Toronto, ON", "CA")]
    [InlineData("Bengaluru, Karnataka", "IN")]
    [InlineData("Sydney NSW", "AU")]
    [InlineData("Dublin 2", "IE")]
    [InlineData("Amsterdam", "NL")]
    [InlineData("New York, NY", "US")]
    public void Detect_FindsCountryFromLocation(string location, string expected) =>
        Assert.Equal(expected, CountryProfiles.Detect(location));

    [Theory]
    [InlineData("Remote")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Duke Street")] // "uk" inside a word must not match
    public void Detect_ReturnsNullWhenUnknown(string? location) =>
        Assert.Null(CountryProfiles.Detect(location));

    [Theory]
    // Phase 2, step 2.3: where a job is, is read in one place. The profile is that of the first country the location
    // names that has one; a country without a profile gives none.
    [InlineData("Paris, France or London, UK", "GB")]
    [InlineData("Paris, France", null)]
    [InlineData("Cambridge, MA", "US")]
    [InlineData("Dublin, California, United States", "US")]
    [InlineData("Remote - Europe", null)]
    public void Detect_GivesTheFirstCountryOfTheLocationThatHasAProfile(string location, string? expected) =>
        Assert.Equal(expected, CountryProfiles.Detect(location));

    [Theory]
    [InlineData("Remote", "This role is based in our Dublin office.", "IE")]
    [InlineData("Remote", "This position is remote within Germany.", "DE")]
    // A country that is only named somewhere in the description is not the country of the job.
    [InlineData("Remote", "Celonis is headquartered in Munich, Germany.", null)]
    [InlineData("Remote", "We have offices in London and Singapore.", null)]
    // The location decides when it names a place.
    [InlineData("Austin, TX", "This role is based in Berlin.", "US")]
    public void Detect_ReadsTheDescription_OnlyForASentenceThatSaysWhereTheRoleIs(string location, string description, string? expected) =>
        Assert.Equal(expected, CountryProfiles.Detect(location, description));

    [Theory]
    [InlineData("France")]
    [InlineData("Europe")]
    [InlineData("Atlantis")]
    [InlineData("")]
    [InlineData(null)]
    public void Normalize_GivesNoCode_ForWhatHasNoProfile(string? value) =>
        Assert.Null(CountryProfiles.Normalize(value));

    [Fact]
    public void Get_UnknownCode_ReturnsDefault() =>
        Assert.Same(CountryProfiles.Default, CountryProfiles.Get("ZZ"));

    [Theory]
    [InlineData("UK", "GB")]
    [InlineData("gb", "GB")]
    [InlineData("Germany", "DE")]
    [InlineData("United Arab Emirates", "AE")]
    public void Normalize_HandlesAliasesAndNames(string value, string expected) =>
        Assert.Equal(expected, CountryProfiles.Normalize(value));

    [Fact]
    public void Profiles_HaveExpectedConventions()
    {
        Assert.True(CountryProfiles.Get("DE").PhotoExpected);
        Assert.False(CountryProfiles.Get("US").PhotoExpected);
        Assert.Equal("CV", CountryProfiles.Get("GB").DocumentName);
        Assert.Equal(SpellingVariant.UK, CountryProfiles.Get("AU").Spelling);
        Assert.Contains("Referees", CountryProfiles.Get("AU").RequiredSections);
        Assert.Equal(11, CountryProfiles.All.Count);
    }

    // Phase 4, step 4.5: a profile describes what is usual, and asks for nothing.
    [Fact]
    public void NoProfile_TellsTheUserToAddAPersonalDetail_OrToStateTheRightToWork_AndEachDetailIsOptional()
    {
        foreach (var profile in CountryProfiles.All.Append(CountryProfiles.Default))
        {
            Assert.DoesNotContain(profile.Notes, note => System.Text.RegularExpressions.Regex.IsMatch(note, @"^(Include|Add|State|Mention|Put|Attach)\b"));
            Assert.DoesNotContain("Personal Details", profile.RequiredSections);
            Assert.Equal(OptionalResumeDetail.Keys, profile.OptionalDetails!.Select(detail => detail.Key));
            Assert.All(profile.OptionalDetails!, detail => Assert.Matches(@"^(Common (in .+|where no country is known), and still your choice\.|Usually left out (in .+|where no country is known)\.)$", detail.Custom));
        }
    }

    [Fact]
    public void APersonalDetail_IsDescribedByWhatIsUsualInTheCountry()
    {
        var germany = CountryProfiles.Get("DE").OptionalDetails!.ToDictionary(detail => detail.Key);
        var states = CountryProfiles.Get("US").OptionalDetails!.ToDictionary(detail => detail.Key);

        Assert.Equal(("Photo", true, "Common in Germany, and still your choice."), (germany["photo"].Label, germany["photo"].Common, germany["photo"].Custom));
        Assert.Equal("Usually left out in Germany.", germany["maritalStatus"].Custom);
        Assert.Equal("Usually left out in the United States.", states["dateOfBirth"].Custom);
        Assert.True(CountryProfiles.Get("IN").OptionalDetails!.Single(detail => detail.Key == "maritalStatus").Common);
        Assert.Same(CountryProfiles.Get("DE"), CountryProfiles.Get("Germany"));
    }
}
