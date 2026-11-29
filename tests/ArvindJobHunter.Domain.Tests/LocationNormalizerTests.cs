using System.Globalization;
using System.Text;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>
/// Phase 2, step 2.3: one place reads where a posting says the role is. It returns the countries, the city, the
/// wider area and whether the role is remote, and it guesses nothing.
/// </summary>
public sealed class LocationNormalizerTests
{
    private static string Codes(NormalizedLocation where) => string.Join(",", where.Countries.Select(country => country.Code));

    [Theory]
    [InlineData("London, UK (Hybrid)", "GB", "London")]
    [InlineData("Berlin, Germany", "DE", "Berlin")]
    [InlineData("München", "DE", "München")]
    [InlineData("Kraków, Poland", "PL", "Kraków")]
    [InlineData("Dubai - UAE", "AE", "Dubai")]
    [InlineData("Singapore", "SG", null)]
    [InlineData("The Hague, Netherlands", "NL", "The Hague")]
    [InlineData("Den Haag", "NL", "Den Haag")]
    [InlineData("Dublin 2", "IE", "Dublin")]
    [InlineData("Berlin Office", "DE", "Berlin")]
    [InlineData("Sydney NSW", "AU", "Sydney")]
    [InlineData("Bengaluru, Karnataka", "IN", "Bengaluru")]
    // Several places: each country once, in the order the posting names them.
    [InlineData("Hybrid - London / Berlin", "GB,DE", "London")]
    [InlineData("London, Berlin, Germany", "GB,DE", "London")]
    [InlineData("Berlin, Munich, Hamburg", "DE", "Berlin")]
    [InlineData("Paris or Amsterdam", "FR,NL", "Paris")]
    // A city belongs to the country that follows it at once, not to one named in another part or after other words.
    [InlineData("London or Germany", "GB,DE", "London")]
    [InlineData("London / Germany", "GB,DE", "London")]
    [InlineData("Dublin | United States", "IE,US", "Dublin")]
    [InlineData("London based, Ireland preferred", "GB,IE", "London")]
    // A longer name is not read as the shorter one inside it.
    [InlineData("Northern Ireland", "GB", null)]
    [InlineData("Republic of Ireland", "IE", null)]
    [InlineData("New York", "US", "New York")]
    public void ALocation_GivesItsCountries_AndTheCityAsThePostingWroteIt(string location, string codes, string? city)
    {
        var where = LocationNormalizer.Normalize(location);

        Assert.Equal(codes, Codes(where));
        Assert.Equal(city, where.Countries[0].City);
        Assert.Equal(LocationSource.Location, where.Source);
    }

    [Theory]
    // On its own, the country the name is best known in.
    [InlineData("Cambridge", "GB")]
    [InlineData("Paris", "FR")]
    [InlineData("Athens", "GR")]
    [InlineData("Dublin", "IE")]
    // Followed by a country or a state, that country.
    [InlineData("Cambridge, MA", "US")]
    [InlineData("Paris, TX", "US")]
    [InlineData("Athens, GA", "US")]
    [InlineData("Birmingham, AL", "US")]
    [InlineData("Dublin, California, United States", "US")]
    [InlineData("London, Ontario, Canada", "CA")]
    [InlineData("Perth, Scotland", "GB")]
    public void ACityThatSeveralCountriesHave_BelongsToTheCountryOrStateThatFollowsIt(string location, string code)
    {
        Assert.Equal(code, Codes(LocationNormalizer.Normalize(location)));
    }

    [Theory]
    [InlineData("Austin, TX", "US")]
    [InlineData("Austin, TX (Remote)", "US")]
    [InlineData("Somewhere, WA 98101", "US")]
    [InlineData("Toronto, ON", "CA")]
    [InlineData("Zwolle, NL", "NL")]
    [InlineData("Tartu, EE", "EE")]
    [InlineData("DE-Berlin", "DE")]
    [InlineData("US-CA-San Francisco", "US")]
    // A code that is a state and a country: the city before it decides.
    [InlineData("Berlin, DE", "DE")]
    [InlineData("Bangalore, IN", "IN")]
    [InlineData("Fishers, IN", "US")]
    [InlineData("San Francisco, CA", "US")]
    [InlineData("Vancouver, CA", "CA")]
    [InlineData("Valletta, MT", "MT")]
    [InlineData("Wilmington, DE, USA", "US")]
    public void ATwoLetterCode_IsReadWithTheCityBeforeIt(string location, string code)
    {
        Assert.Equal(code, Codes(LocationNormalizer.Normalize(location)));
    }

    [Theory]
    // Delaware or Germany, Montana or Malta: without a city that is known, the code decides nothing.
    [InlineData("Wilmington, DE")]
    [InlineData("Billings, MT")]
    // Words that look like a country and are none.
    [InlineData("Duke Street")]
    [InlineData("New Yorkshire Pudding Ltd")]
    [InlineData("Join us")]
    [InlineData("Il a eu un poste")]
    [InlineData("IT Department")]
    [InlineData("Based in the office")]
    [InlineData("Hybrid")]
    [InlineData("Multiple locations")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void WhatNamesNoCountry_GivesNone_AndNothingIsGuessed(string? location)
    {
        var where = LocationNormalizer.Normalize(location);

        Assert.Empty(where.Countries);
        Assert.Empty(where.Areas);
        Assert.False(where.NamesAPlace);
        Assert.False(where.Remote);
    }

    [Theory]
    [InlineData("Remote", "", "", false, "Remote, area not stated")]
    [InlineData("Fully remote", "", "", false, "Remote, area not stated")]
    [InlineData("Work from home", "", "", false, "Remote, area not stated")]
    [InlineData("Remote - Europe", "", "Europe", false, "Remote, Europe")]
    [InlineData("Remote (EMEA)", "", "EMEA", false, "Remote, EMEA")]
    [InlineData("Remote, EU", "", "EU", false, "Remote, EU")]
    [InlineData("Remote - DACH", "", "DACH", false, "Remote, DACH")]
    [InlineData("Remote (UK)", "GB", "", false, "Remote, United Kingdom")]
    [InlineData("Germany (Remote)", "DE", "", false, "Remote, Germany")]
    [InlineData("Berlin (Remote)", "DE", "", false, "Remote, Berlin, Germany")]
    [InlineData("Anywhere", "", "", true, "Remote, anywhere")]
    [InlineData("Worldwide (Remote)", "", "", true, "Remote, anywhere")]
    [InlineData("Remote, anywhere in Europe", "", "Europe", false, "Remote, Europe")]
    public void ARemoteRole_SaysForWhichArea_OrThatNoneIsStated(string location, string codes, string areas, bool worldwide, string described)
    {
        var where = LocationNormalizer.Normalize(location);

        Assert.True(where.Remote);
        Assert.Equal(codes, Codes(where));
        Assert.Equal(areas, string.Join(",", where.Areas));
        Assert.Equal(worldwide, where.Worldwide);
        Assert.Equal(described, where.Describe());
        // Remote without a place is not a role in every country.
        Assert.Equal(codes.Length == 0 && areas.Length == 0 && !worldwide, where.RemoteAreaNotStated);
    }

    [Fact]
    public void TheWordsThatDecided_AreKept_AsThePostingWroteThem()
    {
        Assert.Equal("Cardiff, London, UK, Remote", LocationNormalizer.Normalize("Cardiff,  London or Remote (UK)").DecidedOn);
        Assert.Equal("Zürich", LocationNormalizer.Normalize("Zürich").DecidedOn);
        Assert.Null(LocationNormalizer.Normalize("Duke Street").DecidedOn);
        Assert.Equal("No place named", LocationNormalizer.Normalize("Hybrid").Describe());
    }

    [Fact]
    public void WhenTheLocationNamesAPlace_TheDescriptionIsNotRead()
    {
        var where = LocationNormalizer.Locate("Austin, United States", "This role is based in Berlin. Location: Germany.");

        Assert.Equal("US", Codes(where));
        Assert.Equal(LocationSource.Location, where.Source);
    }

    [Theory]
    [InlineData("Remote", "This role is based in our Dublin office.", "IE", "", "role is based in our Dublin office")]
    [InlineData("", "C# and Azure. Location: Berlin, Germany (hybrid). We build things.", "DE", "", "Location: Berlin, Germany (hybrid)")]
    [InlineData("Remote", "Remote within Europe. Visa sponsorship available.", "", "Europe", "Remote within Europe")]
    [InlineData("Remote", "You can work remotely from anywhere in the EU.", "", "EU", "remotely from anywhere in the EU")]
    [InlineData("Hybrid", "Candidates must be based in the UK.", "GB", "", "Candidates must be based in the UK")]
    [InlineData("Remote", "This is a fully remote role (Germany or Austria).", "DE,AT", "", "remote role (Germany or Austria")]
    // A sentence that is not one of these says nothing that is read: the app does not guess from a country that is merely named.
    [InlineData("Remote", "Our engineers in Germany and Austria work closely together.", "", "", null)]
    [InlineData("Remote", "Remote (Germany or Austria). C# and Azure.", "DE,AT", "", "Remote (Germany or Austria")]
    // The place ends where the sentence goes on about something else.
    [InlineData("Remote", "You will be based in Amsterdam and work with teams across Europe.", "NL", "", "You will be based in Amsterdam and work with teams across Europe")]
    [InlineData("Remote", "The position is located in Germany and the Netherlands.", "DE,NL", "", "position is located in Germany and the Netherlands")]
    public void WhenTheLocationNamesNoPlace_ASentenceThatSaysWhereTheRoleIs_IsRead(string location, string description, string codes, string areas, string? decidedOn)
    {
        var where = LocationNormalizer.Locate(location, description);

        Assert.Equal(codes, Codes(where));
        Assert.Equal(areas, string.Join(",", where.Areas));
        if (decidedOn is null)
        {
            Assert.False(where.NamesAPlace);
            return;
        }

        Assert.Equal(LocationSource.Description, where.Source);
        Assert.Equal(decidedOn, where.DecidedOn);
    }

    [Theory]
    // A head office, other offices, travel, customers and a place that is ruled out do not place the role.
    [InlineData("Remote", "Celonis is headquartered in Munich, Germany. Visa sponsorship available.")]
    [InlineData("Remote", "Our head office is in London and we are hiring everywhere.")]
    [InlineData("", "We have offices in London, Berlin and Paris.")]
    [InlineData("Hybrid", "We are a remote-first team with hubs in Berlin and London.")]
    [InlineData("Remote", "Fully remote, with occasional travel to our Berlin office.")]
    [InlineData("Remote", "Our customers are located in 40 countries, among them Germany.")]
    [InlineData("Remote", "Applicants located in the US will not be considered.")]
    [InlineData("Remote", "Remote, but not in the United States.")]
    [InlineData("Remote", "We were founded in Amsterdam in 2015.")]
    [InlineData("Remote", "Experience with Berlin-based startups is a plus.")]
    public void WhatTheDescriptionSaysAboutTheCompany_DoesNotPlaceTheRole(string location, string description)
    {
        var where = LocationNormalizer.Locate(location, description);

        Assert.Empty(where.Countries);
        Assert.Empty(where.Areas);
        Assert.NotEqual(LocationSource.Description, where.Source);
        Assert.Equal(location == "Remote", where.RemoteAreaNotStated);
    }

    [Fact]
    public void ARemoteLocation_StaysRemote_WhenTheDescriptionSaysWhere()
    {
        var where = LocationNormalizer.Locate("Remote", "This role is based in our Dublin office.");

        Assert.True(where.Remote);
        Assert.False(where.RemoteAreaNotStated);
        Assert.Equal("Remote, Dublin, Ireland", where.Describe());
    }

    // ---- Is the posting where the user looks?

    private static LocationMatch Match(string location, string[] targets, bool includeRemoteWithoutArea = true, string[]? keywords = null, string? description = null) =>
        LocationNormalizer.Match(LocationNormalizer.Locate(location, description), targets, includeRemoteWithoutArea, keywords);

    [Fact]
    public void WithoutATargetCountry_EveryPostingIsInScope()
    {
        var match = Match("Austin, United States", []);

        Assert.True(match.InScope);
        Assert.Equal(LocationMatchKind.NoTargets, match.Kind);
    }

    [Theory]
    [InlineData("Berlin, Germany", "Germany", "In Berlin, Germany")]
    [InlineData("Germany", "Germany", "In Germany")]
    [InlineData("München", "Deutschland", "In München, Germany")]
    [InlineData("London", "UK", "In London, United Kingdom")]
    [InlineData("Remote (UK)", "United Kingdom", "In United Kingdom")]
    [InlineData("Dubai", "United Arab Emirates", "In Dubai, United Arab Emirates")]
    public void APostingInATargetCountry_IsInScope_AndSaysWhere(string location, string target, string reason)
    {
        var match = Match(location, ["Singapore", target]);

        Assert.True(match.InScope);
        Assert.Equal(LocationMatchKind.Country, match.Kind);
        Assert.Equal(target, match.Target);
        Assert.Equal(reason, match.Reason);
    }

    [Theory]
    [InlineData("Austin, United States", LocationMatchKind.Elsewhere, "Austin, United States")]
    [InlineData("Remote - US", LocationMatchKind.Elsewhere, "Remote, United States")]
    [InlineData("Hybrid", LocationMatchKind.NoPlace, "No place named")]
    [InlineData("", LocationMatchKind.NoPlace, "No place named")]
    public void APostingElsewhere_OrOneThatNamesNoPlace_IsNotInScope(string location, LocationMatchKind kind, string reason)
    {
        var match = Match(location, ["Germany", "United Kingdom"]);

        Assert.False(match.InScope);
        Assert.Equal(kind, match.Kind);
        Assert.Equal(reason, match.Reason);
    }

    [Theory]
    // A wider area counts when a target country lies in it.
    [InlineData("Remote - Europe", "Germany", true, "Remote, Europe")]
    [InlineData("Remote (EMEA)", "United Arab Emirates", true, "Remote, EMEA")]
    [InlineData("Remote - DACH", "Austria", true, "Remote, DACH")]
    [InlineData("Remote, EU", "Ireland", true, "Remote, EU")]
    [InlineData("Europe", "Germany", true, "In Europe, with no country named")]
    // And not when none does: Switzerland and the United Kingdom are not in the EU, Sweden is not in DACH.
    [InlineData("Remote - Europe", "Singapore", false, "Remote, Europe")]
    [InlineData("Remote - DACH", "Sweden", false, "Remote, DACH")]
    [InlineData("Remote, EU", "Switzerland", false, "Remote, EU")]
    [InlineData("Remote, EU", "United Kingdom", false, "Remote, EU")]
    [InlineData("Remote - APAC", "Germany", false, "Remote, APAC")]
    public void ARoleInAWiderArea_IsInScope_WhenATargetCountryLiesInIt(string location, string target, bool inScope, string reason)
    {
        var match = Match(location, [target]);

        Assert.Equal(inScope, match.InScope);
        Assert.Equal(inScope ? LocationMatchKind.Area : LocationMatchKind.Elsewhere, match.Kind);
        Assert.Equal(reason, match.Reason);
        Assert.Equal(inScope ? target : null, match.Target);
    }

    [Theory]
    // "Other European Countries" is the name earlier versions offered. It means what it says: any country in Europe,
    // and any posting that names an area Europe has a share in.
    [InlineData("Other European Countries", "Paris, France", true, LocationMatchKind.Country, "In France, which is in Europe")]
    [InlineData("Other European Countries", "Remote - EMEA", true, LocationMatchKind.Area, "Remote, EMEA")]
    [InlineData("Other European Countries", "Remote - Europe", true, LocationMatchKind.Area, "Remote, Europe")]
    [InlineData("Other European Countries", "Singapore", false, LocationMatchKind.Elsewhere, "Singapore")]
    [InlineData("Europe", "Tallinn, Estonia", true, LocationMatchKind.Country, "In Estonia, which is in Europe")]
    [InlineData("DACH", "Vienna", true, LocationMatchKind.Country, "In Austria, which is in DACH")]
    [InlineData("DACH", "Remote - Europe", true, LocationMatchKind.Area, "Remote, Europe")]
    [InlineData("Nordics", "Remote - DACH", false, LocationMatchKind.Elsewhere, "Remote, DACH")]
    public void AWiderAreaAsATarget_CoversItsCountries_AndTheAreasItSharesACountryWith(string target, string location, bool inScope, LocationMatchKind kind, string reason)
    {
        var match = Match(location, [target]);

        Assert.Equal(inScope, match.InScope);
        Assert.Equal(kind, match.Kind);
        Assert.Equal(reason, match.Reason);
    }

    [Fact]
    public void ARemoteRoleWithoutAnArea_IsInScopeOnlyWhenTheUserCountsSuchRoles_AndIsNeverCalledACountry()
    {
        var counted = Match("Remote", ["Germany"], includeRemoteWithoutArea: true);
        var leftOut = Match("Remote", ["Germany"], includeRemoteWithoutArea: false);

        Assert.True(counted.InScope);
        Assert.False(leftOut.InScope);
        Assert.All(new[] { counted, leftOut }, match =>
        {
            Assert.Equal(LocationMatchKind.RemoteAreaNotStated, match.Kind);
            Assert.Null(match.Target);
            Assert.Equal("Remote, area not stated", match.Reason);
        });
    }

    [Fact]
    public void ARoleThatCanBeDoneFromAnywhere_IsInScope()
    {
        var match = Match("Remote, worldwide", ["Germany"], includeRemoteWithoutArea: false);

        Assert.True(match.InScope);
        Assert.Equal(LocationMatchKind.Worldwide, match.Kind);
    }

    [Fact]
    public void ACountryTheCatalogueDoesNotKnow_IsFoundByItsNameOnly()
    {
        var named = Match("Tokyo, Japan", ["Japan"]);
        var cityOnly = Match("Tokyo", ["Japan"]);
        var insideAWord = Match("Japanese-speaking team, Remote - US", ["Japan"]);

        Assert.True(named.InScope);
        Assert.Equal(LocationMatchKind.Country, named.Kind);
        Assert.Equal("Names Japan", named.Reason);
        // No city of it is known, so the city alone is not enough, and the app does not pretend otherwise.
        Assert.False(cityOnly.InScope);
        Assert.False(insideAWord.InScope);
    }

    [Fact]
    public void APlaceTheUserListed_PutsAPostingInScope_ThatNoTargetCountryCovers()
    {
        var match = Match("Tokyo", ["Germany"], keywords: ["Osaka", " tokyo "]);
        var without = Match("Tokyo", ["Germany"]);

        Assert.True(match.InScope);
        Assert.Equal(LocationMatchKind.Keyword, match.Kind);
        Assert.Equal("tokyo", match.Target);
        Assert.Equal("Names a place you listed (tokyo)", match.Reason);
        Assert.False(without.InScope);
    }

    [Fact]
    public void TheFirstOfTheUsersTargetsThatMatches_IsTheOneReported()
    {
        Assert.Equal("Germany", Match("London / Berlin", ["Germany", "United Kingdom"]).Target);
        Assert.Equal("United Kingdom", Match("London / Berlin", ["United Kingdom", "Germany"]).Target);
    }

    [Fact]
    public void ASentenceOfTheDescription_PutsARemotePostingInScope_AndAHeadOfficeDoesNot()
    {
        var stated = Match("Remote", ["Germany"], includeRemoteWithoutArea: false, description: "This position is remote within Germany.");
        var headOffice = Match("Remote", ["Germany"], includeRemoteWithoutArea: false, description: "Celonis is headquartered in Munich, Germany.");

        Assert.True(stated.InScope);
        Assert.Equal(LocationMatchKind.Country, stated.Kind);
        Assert.False(headOffice.InScope);
        Assert.Equal(LocationMatchKind.RemoteAreaNotStated, headOffice.Kind);
    }

    // ---- The catalogue

    [Fact]
    public void EveryNameOfTheCatalogue_IsReadAsItsOwnCountry()
    {
        // A city listed under two countries, or a name that is also a name of another country, would be read as the
        // first of them. This fails when the catalogue is changed in such a way.
        Assert.Equal(CountryCatalogue.Countries.Count, CountryCatalogue.Countries.Select(country => country.Code).Distinct().Count());
        foreach (var country in CountryCatalogue.Countries)
        {
            Assert.Equal(country.Code, Codes(LocationNormalizer.Normalize(country.Name)));
            Assert.Same(country, CountryCatalogue.Find(country.Name));
            Assert.Same(country, CountryCatalogue.Find(country.Code.ToLowerInvariant()));
            foreach (var alias in country.Aliases)
            {
                Assert.True(country.Code == Codes(LocationNormalizer.Normalize(alias)), $"{alias} is read as {Codes(LocationNormalizer.Normalize(alias))}, not as {country.Code}.");
                Assert.Same(country, CountryCatalogue.Find(alias));
            }

            foreach (var city in country.Cities)
                Assert.True(country.Code == Codes(LocationNormalizer.Normalize(city)), $"{city} is read as {Codes(LocationNormalizer.Normalize(city))}, not as {country.Code}.");
        }
    }

    [Fact]
    public void EveryCountryThatEarlierVersionsOffered_IsStillKnownByThatName()
    {
        // A saved list of target countries holds these names.
        string[] earlier =
        [
            "United Kingdom", "Germany", "Netherlands", "Ireland", "France", "Belgium", "Luxembourg", "Switzerland", "Sweden", "Norway", "Denmark", "Finland", "Iceland",
            "Austria", "Spain", "Portugal", "Italy", "Malta", "Greece", "Cyprus", "Poland", "Czech Republic", "Slovakia", "Hungary", "Romania", "Bulgaria", "Croatia",
            "Slovenia", "Serbia", "Estonia", "Latvia", "Lithuania", "Singapore", "United Arab Emirates"
        ];

        Assert.All(earlier, name => Assert.Equal(name, CountryCatalogue.Find(name)?.Name));
        Assert.All(earlier, name => Assert.Contains(name, CountryCatalogue.Names));
        Assert.Contains(CountryCatalogue.OtherEuropeanCountries, CountryCatalogue.Names);
        Assert.Equal(CountryCatalogue.Europe, CountryCatalogue.FindArea("Other European Countries"));
        Assert.Null(CountryCatalogue.Find("Other European Countries"));
    }

    [Theory]
    [InlineData("uk", "GB")]
    [InlineData("U.K.", "GB")]
    [InlineData("gb", "GB")]
    [InlineData("Deutschland", "DE")]
    [InlineData("u.s.", "US")]
    [InlineData("USA", "US")]
    [InlineData("  Czechia ", "CZ")]
    [InlineData("España", "ES")]
    [InlineData("Espana", "ES")]
    public void ACountry_IsFoundByItsCodeItsNameAndItsOtherNames(string value, string code)
    {
        Assert.Equal(code, CountryCatalogue.Find(value)?.Code);
    }

    [Theory]
    // The catalogue has these places with their accents only. They are found without them, in capitals, and with the
    // cedilla that Romanian text often has in place of the comma below. The verification of Phase 2 found that
    // "Espana" was not Spain where .NET runs without the language support of the system: the accents were taken away
    // by string.Normalize, which does nothing there.
    [InlineData("Eire", "IE")]
    [InlineData("Liege", "BE")]
    [InlineData("Malmo", "SE")]
    [InlineData("Linkoping", "SE")]
    [InlineData("Kobenhavn", "DK")]
    [InlineData("Arhus", "DK")]
    [InlineData("Osterreich", "AT")]
    [InlineData("Malaga", "ES")]
    [InlineData("Bucuresti", "RO")]
    [InlineData("ŁÓDŹ", "PL")]
    [InlineData("Bucureşti", "RO")]
    [InlineData("Iaşi", "RO")]
    public void APlace_IsFoundWithOrWithoutItsAccents(string location, string code)
    {
        Assert.Equal(code, Codes(LocationNormalizer.Normalize(location)));
    }

    [Fact]
    public void TheLettersReadWithoutTheirAccents_AreTheOnesUnicodeDecomposes_AndEachKeepsItsPlace()
    {
        // Letters with a stroke, a bar or a middle dot, and the dotless i, have no decomposition. They are read as the plain letter.
        const string noDecomposition = "ÐðØøĐđĦħıĿŀŁłŦŧ";
        // Where this computer can decompose a letter, the table gives the letter it decomposes into. In
        // globalization-invariant mode it cannot, and the table is what reads the text: that is what it is for.
        var decomposes = "\u00E9".Normalize(NormalizationForm.FormD) == "e\u0301";
        for (var ch = '\u00C0'; ch <= '\u024F'; ch++)
        {
            var folded = LocationText.Fold(ch.ToString());
            Assert.Equal(1, folded.Length);
            if (!decomposes || noDecomposition.Contains(ch)) continue;
            var parts = ch.ToString().Normalize(NormalizationForm.FormD);
            var accented = parts.Length > 1 && char.IsAsciiLetter(parts[0]) && parts[1..].All(mark => CharUnicodeInfo.GetUnicodeCategory(mark) == UnicodeCategory.NonSpacingMark);
            Assert.True((accented ? parts[0] : ch) == folded[0], $"U+{(int)ch:X4} {ch} is read as {folded}.");
        }

        Assert.Equal("DdOoDdHhiLlLlTt", LocationText.Fold(noDecomposition));
        // A letter that stands for two keeps its place: a text keeps its length.
        Assert.Equal("ßæÆœŒþÞ", LocationText.Fold("ßæÆœŒþÞ"));
        Assert.Equal("Lodz, Bucuresti, Iasi, Plzen, Malmo", LocationText.Fold("Łódź, București, Iaşi, Plzeň, Malmö"));
    }

    [Theory]
    [InlineData("Japan")]
    [InlineData("Munich")]
    [InlineData("Europe")]
    [InlineData("")]
    [InlineData(null)]
    public void WhatIsNotACountryOfTheCatalogue_IsNotFoundAsOne(string? value)
    {
        Assert.Null(CountryCatalogue.Find(value));
    }

    [Fact]
    public void ManyLocations_AreReadQuickly_FromTheFirstOne()
    {
        // One expression for every name of the catalogue took two seconds to prepare, which the first reading paid for.
        var watch = System.Diagnostics.Stopwatch.StartNew();

        for (var i = 0; i < 5_000; i++)
            Assert.Equal("GB,DE", Codes(LocationNormalizer.Normalize("Senior Engineer, Platform - London, United Kingdom or Remote (UK) / Berlin, Germany")));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
    }
}
