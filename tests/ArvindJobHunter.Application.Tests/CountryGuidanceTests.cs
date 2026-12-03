using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>The country conventions in use: the built-in table, with what configuration changes.</summary>
public sealed class CountryGuidanceTests
{
    [Fact]
    public void WithoutConfiguration_TheBuiltInTableIsUsed()
    {
        Assert.Same(CountryProfiles.Get("DE"), CountryGuidance.BuiltIn.Get("DE"));
        Assert.Same(CountryProfiles.Default, CountryGuidance.BuiltIn.Get("ZZ"));
        Assert.Empty(CountryGuidance.BuiltIn.Configured);
    }

    [Fact]
    public void Configuration_ChangesWhatItNames_AndKeepsTheRest()
    {
        var guidance = new CountryGuidance(new Dictionary<string, CountryGuidanceEntry>
        {
            ["de"] = new(MaxPages: 3, Notes: ["Two pages are fine.", " "], CommonDetails: new Dictionary<string, bool> { ["PHOTO"] = false, ["maritalStatus"] = true }),
            ["US"] = new(Sections: ["Experience", "Skills"], Spelling: "uk", DateFormat: "MM/yyyy", DocumentName: " CV ")
        });

        var germany = guidance.Get("Germany");
        var states = guidance.Get("US");

        Assert.Equal((3, "Lebenslauf", false), (germany.MaxPages, germany.DocumentName, germany.PhotoExpected));
        Assert.Equal(["Two pages are fine."], germany.Notes);
        Assert.Equal(CountryProfiles.Get("DE").RequiredSections, germany.RequiredSections);
        var details = germany.OptionalDetails!.ToDictionary(detail => detail.Key);
        Assert.Equal("Usually left out in Germany.", details["photo"].Custom);
        Assert.Equal("Common in Germany, and still your choice.", details["maritalStatus"].Custom);
        Assert.True(details["dateOfBirth"].Common);
        Assert.Equal(["Experience", "Skills"], states.RequiredSections);
        Assert.Equal((SpellingVariant.UK, "MM/yyyy", "CV"), (states.Spelling, states.DateFormat, states.DocumentName));
        Assert.Equal(["DE", "US"], guidance.Configured.Select(code => code.ToUpperInvariant()).Order());
        Assert.Same(CountryProfiles.Get("GB"), guidance.Get("GB"));
    }

    [Fact]
    public void AValueThatCannotBeUsed_KeepsTheBuiltInOne()
    {
        var builtIn = CountryProfiles.Get("DE");
        var guidance = new CountryGuidance(new Dictionary<string, CountryGuidanceEntry>
        {
            ["DE"] = new(DocumentName: " ", MaxPages: 0, Spelling: "Klingon", DateFormat: "dd.MM.yy", Sections: [], Notes: ["  "])
        });

        var germany = guidance.Get("DE");

        Assert.Equal((builtIn.DocumentName, builtIn.MaxPages, builtIn.Spelling, builtIn.DateFormat), (germany.DocumentName, germany.MaxPages, germany.Spelling, germany.DateFormat));
        Assert.Equal(builtIn.RequiredSections, germany.RequiredSections);
        Assert.Equal(builtIn.Notes, germany.Notes);
        Assert.Equal(builtIn.OptionalDetails, germany.OptionalDetails);
        Assert.Equal(SpellingVariant.UK, new CountryGuidance(new Dictionary<string, CountryGuidanceEntry> { ["DE"] = new(Spelling: "7") }).Get("DE").Spelling);
    }

    [Fact]
    public void ACountry_IsNamedAsAnywhereElseInTheApp_AndWhatIsNoCountryWithConventionsChangesNothing()
    {
        var guidance = new CountryGuidance(new Dictionary<string, CountryGuidanceEntry>
        {
            ["UK"] = new(MaxPages: 3),
            ["Deutschland"] = new(MaxPages: 4),
            ["FR"] = new(MaxPages: 5),
            ["Atlantis"] = new(MaxPages: 6)
        });

        Assert.Equal((3, 4), (guidance.Get("GB").MaxPages, guidance.Get("Germany").MaxPages));
        Assert.Equal(["DE", "GB"], guidance.Configured.Order(StringComparer.Ordinal));
        Assert.Equal(["FR", "Atlantis"], guidance.Unknown);
        Assert.Same(CountryProfiles.Default, guidance.Get("FR"));
        Assert.Empty(CountryGuidance.BuiltIn.Unknown);
    }
}
