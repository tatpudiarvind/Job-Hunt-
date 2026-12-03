using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Configuration;

namespace ArvindJobHunter.Api.Tests;

/// <summary>The country conventions read from configuration (CountryGuidance:Countries).</summary>
public sealed class CountryGuidanceConfigurationTests
{
    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void ASection_ChangesTheCountryItNames()
    {
        var guidance = CountryGuidanceConfiguration.Read(Configuration(new()
        {
            ["CountryGuidance:Countries:DE:MaxPages"] = "3",
            ["CountryGuidance:Countries:DE:Notes:0"] = "Two pages are fine.",
            ["CountryGuidance:Countries:DE:Sections:0"] = "Experience",
            ["CountryGuidance:Countries:DE:CommonDetails:photo"] = "false",
            ["CountryGuidance:Countries:DE:CommonDetails:nationality"] = "maybe"
        }));

        var germany = guidance.Get("DE");

        Assert.Equal(3, germany.MaxPages);
        Assert.Equal(["Two pages are fine."], germany.Notes);
        Assert.Equal(["Experience"], germany.RequiredSections);
        Assert.False(germany.PhotoExpected);
        // A value that is no true or false changes nothing.
        Assert.True(germany.IncludeNationality);
    }

    [Fact]
    public void WithoutASection_NothingChanges() =>
        Assert.Same(CountryProfiles.Get("DE"), CountryGuidanceConfiguration.Read(Configuration(new())).Get("DE"));
}
