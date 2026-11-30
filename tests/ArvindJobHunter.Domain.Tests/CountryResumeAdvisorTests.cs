using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

public sealed class CountryResumeAdvisorTests
{
    private static readonly string[] Complete = ["Summary", "Engineer who builds APIs.", "Experience", "Contoso 2020-2024", "Skills", "C#", "Education", "BSc"];

    [Fact]
    public void Check_PassesCompleteUsResume() =>
        Assert.Empty(CountryResumeAdvisor.Check(Complete, CountryProfiles.Get("US")));

    [Fact]
    public void Check_FlagsMissingReferees_ForAustralia() =>
        Assert.Contains(CountryResumeAdvisor.Check(Complete, CountryProfiles.Get("AU")), i => i.Contains("Referees"));

    [Fact]
    public void Check_FlagsUsSpelling_ForUk()
    {
        var issues = CountryResumeAdvisor.Check([.. Complete, "Optimized the platform."], CountryProfiles.Get("GB"));
        Assert.Contains(issues, i => i.Contains("UK spelling"));
    }

    [Fact]
    public void Check_FlagsDateOfBirth_WhereNotExpected() =>
        Assert.Contains(CountryResumeAdvisor.Check([.. Complete, "Date of birth: 1 Jan 1990"], CountryProfiles.Get("GB")), i => i.Contains("date of birth"));

    [Fact]
    public void APersonalDetailTheResumeStates_IsNoted_WithWhatIsUsual_UnlessTheUserChoseIt()
    {
        string[] resume = [.. Complete, "Languages", "Date of birth: 1 Jan 1990", "Nationality: German", "Marital status: married"];
        var germany = CountryProfiles.Get("DE");

        Assert.Equal(
        [
            "Germany: the resume states your date of birth. It is optional: common in Germany, and still your choice.",
            "Germany: the resume states your nationality. It is optional: common in Germany, and still your choice.",
            "Germany: the resume states your marital status. It is optional: usually left out in Germany."
        ], CountryResumeAdvisor.Check(resume, germany));
        Assert.Empty(CountryResumeAdvisor.Check(resume, germany, ["dateOfBirth", "NATIONALITY", "maritalStatus"]));
        Assert.Equal(["United States: the resume states your date of birth. It is optional: usually left out in the United States."],
            CountryResumeAdvisor.Check([.. Complete, "Born on 1 Jan 1990"], CountryProfiles.Get("US")));
    }

    [Fact]
    public void NoNote_AsksForAPersonalDetail_OrTheRightToWork()
    {
        foreach (var profile in CountryProfiles.All.Append(CountryProfiles.Default))
        {
            Assert.DoesNotContain(CountryResumeAdvisor.Check(Complete, profile),
                issue => System.Text.RegularExpressions.Regex.IsMatch(issue, @"\b(add|include|state|mention)\b.*\b(photo|birth|nationality|marital|visa|permit|right to work|citizen)", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        }
    }

    [Fact]
    public void Check_FlagsTooManyPages()
    {
        var long_ = Complete.Concat(Enumerable.Repeat(new string('x', 1000), 10)).ToList();
        Assert.Contains(CountryResumeAdvisor.Check(long_, CountryProfiles.Get("US")), i => i.Contains("pages"));
    }

    [Theory]
    [InlineData("Optimized the Organization", SpellingVariant.UK, "Optimised the Organisation")]
    [InlineData("ANALYZED", SpellingVariant.UK, "ANALYSED")]
    [InlineData("Analysed behaviour", SpellingVariant.US, "Analyzed behavior")]
    [InlineData("Size optimizer", SpellingVariant.UK, "Size optimizer")]
    public void ToSpelling_ConvertsKeepingCase(string input, SpellingVariant target, string expected) =>
        Assert.Equal(expected, CountryResumeAdvisor.ToSpelling(input, target));
}
