using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

public sealed class JobCountryTests
{
    [Fact]
    public void Create_DetectsCountryFromLocation() =>
        Assert.Equal("DE", Job.Create("Engineer", "Contoso", "Berlin, Germany", "MANUAL", null, "Build APIs").CountryCode);

    [Fact]
    public void ResolveCountryCode_FallsBackToDescription()
    {
        var job = Job.Create("Engineer", "Contoso", "Remote", "MANUAL", null, "This role is based in our Dublin office.");
        Assert.Null(job.CountryCode);
        Assert.Equal("IE", job.ResolveCountryCode());
    }

    [Fact]
    public void ResolveCountryCode_DoesNotTakeAHeadOfficeForTheCountryOfTheJob()
    {
        // Before Phase 2, step 2.3, any country named in the first 600 characters of the description was taken, so a
        // remote job of a company "headquartered in Munich" was prepared with German resume conventions.
        var job = Job.Create("Engineer", "Contoso", "Remote", "MANUAL", null, "Contoso is headquartered in Munich, Germany, and hires everywhere.");

        Assert.Null(job.CountryCode);
        Assert.Null(job.ResolveCountryCode());
        // A country the user sets is kept.
        Assert.Equal("DE", job.WithCountry("Germany").ResolveCountryCode());
    }

    [Fact]
    public void WithCountry_NormalizesAndClears()
    {
        var job = Job.Create("Engineer", "Contoso", "Remote", "MANUAL", null, "Build APIs");
        Assert.Equal("GB", job.WithCountry("UK").CountryCode);
        Assert.Null(job.WithCountry("UK").WithCountry(null).CountryCode);
    }
}
