using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// Phase 2, step 2.2. The job search preferences are the user's own: role families with aliases, target and
/// priority countries, a set of work modes and the minimum skill match. The starting values of the configuration
/// apply to a setting only while the user has saved nothing for it, and the answer says which of the two is in use.
/// </summary>
public sealed class JobSearchPreferencesServiceTests
{
    private static readonly Guid User = Guid.Parse("7b0f6f0e-2a55-4c6b-9d59-0d6f1f4b9a10");

    private static readonly JobDiscoveryDefaults Starting = new()
    {
        RoleFamilies = [new RoleFamily { Name = "Software Engineer", Aliases = ["Software Developer"] }, new RoleFamily { Name = "Backend Engineer" }],
        Countries = ["United Kingdom", "Germany", "Netherlands"],
        PriorityCountries = ["Germany"],
        MinimumSkillCoveragePercent = 70
    };

    private sealed record Kit(JobSearchPreferencesService Service, ResumeImportTestKit.InMemoryPreferences Stored, ResumeImportTestKit.RecordingAuditStore Audit);

    private sealed class FixedSettings(RuntimeSettings settings) : IRuntimeSettingsProvider
    {
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(settings);
        public Task SaveAsync(RuntimeSettings settings, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static Kit Create(JobSearchPreferences? saved = null, JobDiscoveryDefaults? defaults = null, int? configuredFitScore = null, params string[] sources)
    {
        var stored = new ResumeImportTestKit.InMemoryPreferences(saved ?? new JobSearchPreferences());
        var audit = new ResumeImportTestKit.RecordingAuditStore();
        var settings = configuredFitScore is { } score ? new FixedSettings(new RuntimeSettings { QualificationThreshold = score }) : null;
        return new Kit(new JobSearchPreferencesService(stored, new AuditService(audit, NullLogger<AuditService>.Instance), defaults, settings, sources.Select(name => new NamedSource(name))), stored, audit);
    }

    /// <summary>A job source that is only its name: the preferences know the sources by name, and never ask one.</summary>
    private sealed class NamedSource(string name) : IJobDiscoverySource
    {
        public string Name => name;
        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("The preferences never ask a source.");
    }

    /// <summary>A request as the page of this version sends it: every setting named.</summary>
    private static UpdateJobSearchPreferencesRequest Request(
        IReadOnlyList<string>? countries = null,
        IReadOnlyList<RoleFamilyDto>? roleFamilies = null,
        IReadOnlyList<string>? priorityCountries = null,
        IReadOnlyList<string>? workModes = null,
        int? minimumSkillCoveragePercent = null,
        string? sponsorshipMode = null,
        string? linkedInProfileUrl = null) =>
        new(countries ?? [], linkedInProfileUrl, null, null, null, null, sponsorshipMode, roleFamilies ?? [], priorityCountries ?? [], workModes ?? [], minimumSkillCoveragePercent);

    /// <summary>A request as the page of an earlier version sent it: roles by name, one work mode, nothing else.</summary>
    private static UpdateJobSearchPreferencesRequest EarlierRequest(IReadOnlyList<string>? countries = null, IReadOnlyList<string>? roles = null, string? workMode = null) =>
        new(countries, null, roles, workMode, null, null);

    private static RoleFamilyDto Family(string name, params string[] aliases) => new(name, aliases);

    private static string[] Names(IReadOnlyList<RoleFamilyDto>? families) => (families ?? []).Select(family => family.Name!).ToArray();

    [Fact]
    public void WithoutConfiguration_ASearchStartsFromNoRoleAndNoCountry()
    {
        // The starting values are configuration. The rules of the application name no role and no country of their own.
        foreach (var defaults in new[] { JobDiscoveryDefaults.None, new JobDiscoveryDefaults(), new JobDiscoveryDefaults().Normalized() })
        {
            Assert.Empty(defaults.RoleFamilies);
            Assert.Empty(defaults.Countries);
            Assert.Empty(defaults.PriorityCountries);
            Assert.Equal(JobDiscoveryDefaults.StandardMinimumSkillCoveragePercent, defaults.MinimumSkillCoveragePercent);
        }

        var effective = EffectiveJobSearchPreferences.From(new JobSearchPreferences(), null);
        Assert.Empty(effective.RoleFamilies);
        Assert.Empty(effective.Countries);
        Assert.False(effective.RolesAreDefaults);
        Assert.False(effective.CountriesAreDefaults);
    }

    [Fact]
    public async Task WithNothingSaved_TheStartingValuesAreUsed_AndTheAnswerSaysThatTheyAreNotTheUsersOwn()
    {
        var kit = Create(defaults: Starting);

        var answer = await kit.Service.GetAsync(CancellationToken.None);

        // Nothing is written into what the user saved.
        Assert.Empty(answer.PreferredCountries);
        Assert.Empty(answer.PreferredRoles);
        Assert.Empty(answer.RoleFamilies!);
        Assert.Empty(answer.PriorityCountries!);
        Assert.Null(answer.MinimumSkillCoveragePercent);
        Assert.Equal(0, kit.Stored.Saves);
        // The starting values are named as such, and the search uses them.
        Assert.Equal(["Software Engineer", "Backend Engineer"], Names(answer.Defaults!.RoleFamilies));
        Assert.Equal(["Software Developer"], answer.Defaults.RoleFamilies[0].Aliases);
        Assert.Equal(["United Kingdom", "Germany", "Netherlands"], answer.Defaults.Countries);
        var effective = answer.Effective!;
        Assert.True(effective.RolesAreDefaults);
        Assert.True(effective.CountriesAreDefaults);
        Assert.True(effective.MinimumSkillCoverageIsDefault);
        Assert.Equal(["Software Engineer", "Backend Engineer"], Names(effective.RoleFamilies));
        Assert.Equal(["United Kingdom", "Germany", "Netherlands"], effective.Countries);
        Assert.Equal(["Germany"], effective.PriorityCountries);
        Assert.Equal(70, effective.MinimumSkillCoveragePercent);
    }

    [Fact]
    public async Task WhatTheUserSaves_ReplacesTheStartingValues_SettingBySetting()
    {
        var kit = Create(defaults: Starting);

        // Germany is also a starting country, and the starting priority.
        var result = await kit.Service.UpdateAsync(User, Request(countries: ["Germany", "Singapore"], roleFamilies: [Family("Data Engineer", "Analytics Engineer")]), CancellationToken.None);

        Assert.True(result.Saved);
        var effective = result.Preferences!.Effective!;
        Assert.False(effective.RolesAreDefaults);
        Assert.False(effective.CountriesAreDefaults);
        Assert.Equal(["Data Engineer"], Names(effective.RoleFamilies));
        Assert.Equal(["Germany", "Singapore"], effective.Countries);
        // The user chose countries and no priority among them. The starting priority belongs to the starting countries,
        // so Germany is not a priority merely because the configuration starts with it as one.
        Assert.Empty(effective.PriorityCountries);
        // The minimum was not named, so the starting value still applies, and the answer says so.
        Assert.True(effective.MinimumSkillCoverageIsDefault);
        Assert.Equal(70, effective.MinimumSkillCoveragePercent);
        // The starting values are still shown, as what they are.
        Assert.Equal(["Software Engineer", "Backend Engineer"], Names(result.Preferences.Defaults!.RoleFamilies));
    }

    [Fact]
    public async Task WithoutStartingValues_AndWithNothingSaved_NoRoleAndNoCountryIsMadeUp()
    {
        var kit = Create();

        var answer = await kit.Service.GetAsync(CancellationToken.None);
        var effective = await kit.Service.GetEffectiveAsync(CancellationToken.None);

        Assert.Empty(answer.Defaults!.RoleFamilies);
        Assert.Empty(answer.Defaults.Countries);
        Assert.Empty(effective.RoleFamilies);
        Assert.Empty(effective.Countries);
        Assert.Empty(effective.PriorityCountries);
        // Nothing stands in for the user's choice, so nothing is called a starting value.
        Assert.False(effective.RolesAreDefaults);
        Assert.False(effective.CountriesAreDefaults);
        Assert.Equal(JobDiscoveryDefaults.StandardMinimumSkillCoveragePercent, effective.MinimumSkillCoveragePercent);
    }

    [Fact]
    public async Task ARoleFamily_KeepsItsAliases_AndIsCleaned()
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(roleFamilies:
        [
            Family("  .NET Developer ", " C# Developer ", "c# developer", ".net developer", " ", "ASP.NET Core"),
            Family(" ", " "),
            Family(".net developer", "Dotnet Developer"),
            Family("Backend Engineer")
        ]), CancellationToken.None);

        Assert.True(result.Saved);
        var families = result.Preferences!.RoleFamilies!;
        Assert.Equal([".NET Developer", "Backend Engineer"], Names(families));
        // Trimmed, without repeats, without the name itself; the second entry of the same name adds its alias.
        Assert.Equal(["C# Developer", "ASP.NET Core", "Dotnet Developer"], families[0].Aliases);
        Assert.Empty(families[1].Aliases!);
        // The names, as earlier versions returned them, follow from the families.
        Assert.Equal([".NET Developer", "Backend Engineer"], result.Preferences.PreferredRoles);
        Assert.Equal([".NET Developer", "Backend Engineer"], kit.Stored.Value.PreferredRoles);
        Assert.Equal(["C# Developer", "ASP.NET Core", "Dotnet Developer"], kit.Stored.Value.RoleFamilies[0].Aliases);
    }

    [Fact]
    public async Task SavingWhatWasLoaded_KeepsTwoRolesAsTwoRoles_HoweverOftenItIsSaved()
    {
        // R11: the Settings page loaded the roles joined by commas and split them at line breaks when saving, so two
        // roles became one role named "A, B" on the second save.
        var kit = Create();
        await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family("Backend Engineer", "Backend Developer"), Family("Platform Engineer")]), CancellationToken.None);

        for (var round = 0; round < 3; round++)
        {
            var loaded = await kit.Service.GetAsync(CancellationToken.None);
            var saved = await kit.Service.UpdateAsync(User, Request(roleFamilies: loaded.RoleFamilies), CancellationToken.None);
            Assert.True(saved.Saved);
        }

        var families = (await kit.Service.GetAsync(CancellationToken.None)).RoleFamilies!;
        Assert.Equal(["Backend Engineer", "Platform Engineer"], Names(families));
        Assert.Equal(["Backend Developer"], families[0].Aliases);
    }

    [Fact]
    public async Task ARequestOfAnEarlierVersion_ThatNamesRolesOnly_KeepsTheAliasesOfTheRolesThatStay()
    {
        var kit = Create(new JobSearchPreferences
        {
            RoleFamilies = [new RoleFamily { Name = "Backend Engineer", Aliases = ["Backend Developer"] }, new RoleFamily { Name = "Data Engineer", Aliases = ["Analytics Engineer"] }],
            PriorityCountries = ["Germany"],
            PreferredCountries = ["Germany", "Ireland"],
            MinimumSkillCoveragePercent = 40,
            SponsorshipMode = SponsorshipFilterMode.STRICT
        });

        var result = await kit.Service.UpdateAsync(User, EarlierRequest(countries: ["Germany", "Ireland"], roles: ["backend engineer", "Platform Engineer"], workMode: "Hybrid"), CancellationToken.None);

        Assert.True(result.Saved);
        var saved = kit.Stored.Value;
        Assert.Equal(["Backend Engineer", "Platform Engineer"], saved.RoleFamilies.Select(family => family.Name));
        Assert.Equal(["Backend Developer"], saved.RoleFamilies[0].Aliases);
        Assert.Empty(saved.RoleFamilies[1].Aliases);
        // The settings that the earlier request does not know stay as they were.
        Assert.Equal(["Germany"], saved.PriorityCountries);
        Assert.Equal(40, saved.MinimumSkillCoveragePercent);
        Assert.Equal(SponsorshipFilterMode.STRICT, saved.SponsorshipMode);
        // Its one work mode is the set of one.
        Assert.Equal(["Hybrid"], saved.WorkModes);
        Assert.Equal("Hybrid", saved.WorkMode);
    }

    [Fact]
    public async Task ClearingTheRoles_ClearsThem_AndTheNamesOfEarlierVersionsDoNotBringThemBack()
    {
        var kit = Create(new JobSearchPreferences { PreferredRoles = ["Backend Engineer"] }, Starting);
        Assert.Equal(["Backend Engineer"], Names((await kit.Service.GetAsync(CancellationToken.None)).RoleFamilies));

        var result = await kit.Service.UpdateAsync(User, Request(roleFamilies: []), CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Empty(kit.Stored.Value.RoleFamilies);
        Assert.Empty(kit.Stored.Value.PreferredRoles);
        Assert.Empty((await kit.Service.GetAsync(CancellationToken.None)).RoleFamilies!);
        // With no role of the user's own, the starting roles are in use again, and the answer says so.
        Assert.True(result.Preferences!.Effective!.RolesAreDefaults);
    }

    [Fact]
    public async Task AliasesWithoutARoleName_AreRefused_AndNothingIsSaved()
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family("Backend Engineer"), Family("  ", "C# Developer")]), CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["A role needs a name. Aliases without a role name cannot be saved."], result.Errors["roleFamilies"]);
        Assert.Equal(0, kit.Stored.Saves);
        Assert.Empty(kit.Audit.Events);
    }

    [Fact]
    public async Task RolesAndAliases_HaveLimits_AndARequestBeyondThemSavesNothing()
    {
        var kit = Create();
        var tooMany = Enumerable.Range(1, JobSearchPreferences.MaxRoleFamilies + 1).Select(number => Family($"Role {number}")).ToList();
        var longName = new string('n', RoleFamily.MaxNameLength + 1);
        var longAlias = new string('a', RoleFamily.MaxAliasLength + 1);
        var crowded = Enumerable.Range(1, RoleFamily.MaxAliases + 1).Select(number => $"Alias {number}").ToArray();

        var many = await kit.Service.UpdateAsync(User, Request(roleFamilies: tooMany), CancellationToken.None);
        var name = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family(longName)]), CancellationToken.None);
        var alias = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family("Engineer", longAlias)]), CancellationToken.None);
        var aliases = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family("Engineer", crowded)]), CancellationToken.None);
        var atTheLimit = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family(longName[..RoleFamily.MaxNameLength], [.. crowded.Take(RoleFamily.MaxAliases)])]), CancellationToken.None);

        Assert.Contains($"Save at most {JobSearchPreferences.MaxRoleFamilies} roles.", many.Errors["roleFamilies"]);
        Assert.Contains(name.Errors["roleFamilies"], message => message.StartsWith($"A role name has at most {RoleFamily.MaxNameLength} characters"));
        Assert.Contains(alias.Errors["roleFamilies"], message => message.StartsWith($"An alias has at most {RoleFamily.MaxAliasLength} characters"));
        Assert.Contains(aliases.Errors["roleFamilies"], message => message.StartsWith($"A role has at most {RoleFamily.MaxAliases} aliases"));
        Assert.True(atTheLimit.Saved);
        Assert.Equal(1, kit.Stored.Saves);
    }

    [Fact]
    public async Task APriorityCountry_MustBeOneOfTheCountriesSearched()
    {
        var kit = Create(defaults: Starting);

        var stranger = await kit.Service.UpdateAsync(User, Request(countries: ["Germany", "Ireland"], priorityCountries: ["Ireland", "Singapore"]), CancellationToken.None);
        var amongTheUsers = await kit.Service.UpdateAsync(User, Request(countries: ["Germany", "Ireland"], priorityCountries: ["ireland"]), CancellationToken.None);

        Assert.False(stranger.Saved);
        Assert.Equal(["A priority country must be one of your target countries. Not among them: Singapore."], stranger.Errors["priorityCountries"]);
        Assert.True(amongTheUsers.Saved);
        // Written as the country itself is written.
        Assert.Equal(["Ireland"], kit.Stored.Value.PriorityCountries);
        Assert.Equal(["Ireland"], amongTheUsers.Preferences!.Effective!.PriorityCountries);
    }

    [Fact]
    public async Task WhileNoCountryIsChosen_APriorityIsOneAmongTheStartingCountries()
    {
        var kit = Create(defaults: Starting);

        var among = await kit.Service.UpdateAsync(User, Request(priorityCountries: ["Netherlands"]), CancellationToken.None);
        var stranger = await kit.Service.UpdateAsync(User, Request(priorityCountries: ["Singapore"]), CancellationToken.None);

        Assert.True(among.Saved);
        var effective = among.Preferences!.Effective!;
        Assert.True(effective.CountriesAreDefaults);
        // The user's priority stands in the place of the starting priority (Germany).
        Assert.Equal(["Netherlands"], effective.PriorityCountries);
        Assert.False(stranger.Saved);
        Assert.Contains("Singapore", stranger.Errors["priorityCountries"][0]);
    }

    [Fact]
    public async Task APriorityInAFileThatIsNotATargetCountry_IsNotUsed()
    {
        // No page saves this. A file edited by hand can hold it.
        var kit = Create(new JobSearchPreferences { PreferredCountries = ["Germany"], PriorityCountries = ["Ireland", "Germany"] });

        var effective = await kit.Service.GetEffectiveAsync(CancellationToken.None);

        Assert.Equal(["Germany"], effective.PriorityCountries);
    }

    [Fact]
    public async Task WhenATargetCountryGoes_ItsPriorityGoesWithIt()
    {
        var kit = Create(new JobSearchPreferences { PreferredCountries = ["Germany", "Netherlands"], PriorityCountries = ["Germany", "Netherlands"] });

        // A request that does not name the priorities, as an earlier page sends it.
        var result = await kit.Service.UpdateAsync(User, EarlierRequest(countries: ["Netherlands", "Ireland"]), CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Equal(["Netherlands"], kit.Stored.Value.PriorityCountries);
    }

    [Fact]
    public async Task WorkModes_AreASet_WrittenTheSameWayHoweverTheyWereSent()
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(workModes: ["on-site", "REMOTE", "remote"]), CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Equal(["Remote", "Onsite"], kit.Stored.Value.WorkModes);
        Assert.Equal(["Remote", "Onsite"], result.Preferences!.WorkModes);
        Assert.Equal(["Remote", "Onsite"], result.Preferences.Effective!.WorkModes);
        // Earlier versions knew one work mode. Two modes are not one.
        Assert.Null(result.Preferences.WorkMode);
    }

    [Fact]
    public async Task AWordThatIsNoWorkMode_IsRefused()
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(workModes: ["Remote", "Anywhere"]), CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["A work mode is Remote, Hybrid or Onsite. Not one of them: Anywhere."], result.Errors["workModes"]);
        Assert.Equal(0, kit.Stored.Saves);
    }

    [Fact]
    public async Task ClearingTheWorkModes_ClearsThem_AndTheOneModeOfEarlierVersionsDoesNotBringOneBack()
    {
        var kit = Create(new JobSearchPreferences { WorkMode = "Remote" });
        Assert.Equal(["Remote"], (await kit.Service.GetAsync(CancellationToken.None)).WorkModes);

        var result = await kit.Service.UpdateAsync(User, Request(workModes: []), CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Empty(kit.Stored.Value.WorkModes);
        Assert.Null(kit.Stored.Value.WorkMode);
        Assert.Empty((await kit.Service.GetAsync(CancellationToken.None)).WorkModes!);
    }

    [Theory]
    [InlineData("Remote", new[] { "Remote" }, "Remote")]
    [InlineData("on-site", new[] { "Onsite" }, "Onsite")]
    // "Flexible" names no mode: it is kept as it was written and no mode is chosen.
    [InlineData("Flexible", new string[0], "Flexible")]
    public async Task TheOneWorkModeOfAnEarlierRequest_IsReadAsTheSetItStandsFor(string? workMode, string[] modes, string? kept)
    {
        var kit = Create(new JobSearchPreferences { WorkModes = ["Hybrid", "Onsite"] });

        var result = await kit.Service.UpdateAsync(User, EarlierRequest(workMode: workMode), CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Equal(modes, kit.Stored.Value.WorkModes);
        Assert.Equal(kept, kit.Stored.Value.WorkMode);
    }

    [Fact]
    public async Task AnEarlierRequestThatSendsBackNoWorkMode_KeepsTwoSavedModes_AndClearsASingleOne()
    {
        // Second review, issue 11: with two modes saved, a page of an earlier version is told that there is no single
        // mode. When it saved that back, both modes were wiped, although its user had changed nothing.
        var two = Create(new JobSearchPreferences { WorkModes = ["Hybrid", "Onsite"] });
        Assert.Null((await two.Service.GetAsync(CancellationToken.None)).WorkMode);
        var one = Create(new JobSearchPreferences { WorkModes = ["Remote"] });
        Assert.Equal("Remote", (await one.Service.GetAsync(CancellationToken.None)).WorkMode);

        var kept = await two.Service.UpdateAsync(User, EarlierRequest(workMode: null), CancellationToken.None);
        var cleared = await one.Service.UpdateAsync(User, EarlierRequest(workMode: " "), CancellationToken.None);

        Assert.True(kept.Saved);
        Assert.Equal(["Hybrid", "Onsite"], two.Stored.Value.WorkModes);
        // One mode is what such a page shows, so an empty field there is its user's own doing.
        Assert.True(cleared.Saved);
        Assert.Empty(one.Stored.Value.WorkModes);
    }

    [Fact]
    public async Task AnEarlierRequestWithAWordThatIsNoWorkMode_IsRefusedAsBefore()
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, EarlierRequest(workMode: "Anywhere"), CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["Work mode must be Remote, Hybrid, Onsite, or Flexible."], result.Errors["workMode"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(100)]
    public async Task TheMinimumSkillMatch_IsTheUsersOnceSaved_AndStaysWhenARequestLeavesItOut(int percent)
    {
        var kit = Create(defaults: Starting);

        var saved = await kit.Service.UpdateAsync(User, Request(minimumSkillCoveragePercent: percent), CancellationToken.None);
        var later = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]), CancellationToken.None);

        Assert.Equal(percent, saved.Preferences!.MinimumSkillCoveragePercent);
        Assert.Equal(percent, saved.Preferences.Effective!.MinimumSkillCoveragePercent);
        Assert.False(saved.Preferences.Effective.MinimumSkillCoverageIsDefault);
        Assert.Equal(percent, later.Preferences!.Effective!.MinimumSkillCoveragePercent);
        Assert.Equal(percent, kit.Stored.Value.MinimumSkillCoveragePercent);
    }

    [Fact]
    public async Task TheSavedMinimum_CanBeTakenAway_SoThatTheStartingValueAppliesAgain()
    {
        // Second review, issue 8: a request without a minimum keeps the saved one, so there was no way back.
        var kit = Create(new JobSearchPreferences { MinimumSkillCoveragePercent = 45 }, Starting);

        var result = await kit.Service.UpdateAsync(User, Request() with { ResetMinimumSkillCoveragePercent = true }, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Null(kit.Stored.Value.MinimumSkillCoveragePercent);
        Assert.Null(result.Preferences!.MinimumSkillCoveragePercent);
        Assert.True(result.Preferences.Effective!.MinimumSkillCoverageIsDefault);
        Assert.Equal(Starting.MinimumSkillCoveragePercent, result.Preferences.Effective.MinimumSkillCoveragePercent);
        Assert.Contains("MinimumSkillMatch=(starting value)", Assert.Single(kit.Audit.Events).Details);
    }

    [Fact]
    public async Task ARequestThatGivesAMinimum_AndTakesItAway_IsRefused()
    {
        var kit = Create(new JobSearchPreferences { MinimumSkillCoveragePercent = 45 });

        var result = await kit.Service.UpdateAsync(User, Request(minimumSkillCoveragePercent: 70) with { ResetMinimumSkillCoveragePercent = true }, CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["Give a minimum skill match or go back to the starting value, not both."], result.Errors["minimumSkillCoveragePercent"]);
        Assert.Equal(45, kit.Stored.Value.MinimumSkillCoveragePercent);
    }

    [Fact]
    public async Task ASaveThatNamesNoMinimum_LeavesNoneSaved_SoTheStartingValueIsNotCopiedIntoTheUsersData()
    {
        var kit = Create(defaults: Starting);

        var result = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family("Backend Engineer")]), CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Null(kit.Stored.Value.MinimumSkillCoveragePercent);
        Assert.True(result.Preferences!.Effective!.MinimumSkillCoverageIsDefault);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task AMinimumSkillMatchOutsideZeroToAHundred_IsRefused(int percent)
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(minimumSkillCoveragePercent: percent), CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["The minimum skill match is a whole number from 0 to 100."], result.Errors["minimumSkillCoveragePercent"]);
        Assert.Equal(0, kit.Stored.Saves);
    }

    [Fact]
    public async Task TooManyCountries_OrACountryNameThatIsTooLong_IsRefused()
    {
        var kit = Create();
        var tooMany = Enumerable.Range(1, JobSearchPreferences.MaxCountries + 1).Select(number => $"Country {number}").ToList();

        var many = await kit.Service.UpdateAsync(User, Request(countries: tooMany), CancellationToken.None);
        var longName = await kit.Service.UpdateAsync(User, Request(countries: [new string('c', JobSearchPreferences.MaxCountryLength + 1)]), CancellationToken.None);

        Assert.Equal([$"Choose at most {JobSearchPreferences.MaxCountries} countries."], many.Errors["preferredCountries"]);
        Assert.StartsWith($"A country name has at most {JobSearchPreferences.MaxCountryLength} characters", longName.Errors["preferredCountries"][0]);
        Assert.Equal(0, kit.Stored.Saves);
    }

    [Theory]
    [InlineData("linkedin.com/in/jordan", "LinkedIn profile URL must be an absolute URL.")]
    [InlineData("https://example.com/in/jordan", "LinkedIn profile URL must point to LinkedIn.")]
    public async Task ALinkedInAddressThatIsNotOne_IsRefused(string url, string message)
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(linkedInProfileUrl: url), CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal([message], result.Errors["linkedInProfileUrl"]);
    }

    [Fact]
    public async Task EveryProblemOfARequest_IsReportedAtOnce()
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"], priorityCountries: ["Ireland"], workModes: ["Anywhere"], minimumSkillCoveragePercent: 500, sponsorshipMode: "LENIENT"), CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["minimumSkillCoveragePercent", "priorityCountries", "sponsorshipMode", "workModes"], result.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(0, kit.Stored.Saves);
    }

    [Fact]
    public async Task ASave_IsAudited_WithCountsAndSettings_AndWithoutWhatTheUserWrote()
    {
        var kit = Create();

        await kit.Service.UpdateAsync(User, new UpdateJobSearchPreferencesRequest(
            ["Germany", "Ireland"], "https://www.linkedin.com/in/jordan-avery/", null, null, "EUR 85,000", "Needs a Skilled Worker visa", "STRICT",
            [Family("Backend Engineer", "Backend Developer", "API Engineer"), Family("Platform Engineer")], ["Germany"], ["Remote", "Hybrid"], 45), CancellationToken.None);

        var entry = Assert.Single(kit.Audit.Events);
        Assert.Equal("JOB_SEARCH_PREFERENCES_UPDATED", entry.Action);
        Assert.Equal(User, entry.UserId);
        // Step 2.3 added the last two entries: how many places the user listed, and what was decided about remote roles without a place.
        // Step 2.4 added MinimumFit: the fit score from which a job is marked as qualified.
        // Step 2.5 added SourcesOff: the sources the user switched off.
        Assert.Equal("Countries=2; Priority=1; Roles=2; Aliases=2; WorkModes=Remote+Hybrid; Sponsorship=STRICT; MinimumSkillMatch=45%; MinimumFit=(starting value); LinkedIn=set; Places=0; RemoteWithoutArea=(not decided); SourcesOff=(none)", entry.Details);
        foreach (var written in new[] { "Backend", "Platform", "API Engineer", "85,000", "Skilled Worker", "jordan-avery" })
            Assert.DoesNotContain(written, entry.Details);
    }

    // ---- Phase 4, step 4.5: the personal details a resume carries are the user's choice

    [Fact]
    public async Task ThePersonalDetailsOfAResume_AreNoneUntilChosen_KeptWhenARequestLeavesThemOut_AndOnlyTheOnesThereAre()
    {
        var kit = Create();

        var fresh = await kit.Service.GetAsync(CancellationToken.None);
        var chosen = await kit.Service.UpdateAsync(User, Request() with { ResumePersonalDetails = [" NATIONALITY ", "photo", "photo"] }, CancellationToken.None);
        var leftOut = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]), CancellationToken.None);
        var refused = await kit.Service.UpdateAsync(User, Request() with { ResumePersonalDetails = ["photo", "religion"] }, CancellationToken.None);
        var emptied = await kit.Service.UpdateAsync(User, Request() with { ResumePersonalDetails = [] }, CancellationToken.None);

        Assert.Empty(fresh.ResumePersonalDetails!);
        // Written as their keys are, in their order.
        Assert.Equal(["photo", "nationality"], chosen.Preferences!.ResumePersonalDetails);
        Assert.Equal(["photo", "nationality"], leftOut.Preferences!.ResumePersonalDetails);
        Assert.False(refused.Saved);
        Assert.Equal("Not a personal detail of a resume: religion. They are: photo, dateOfBirth, nationality, maritalStatus.", Assert.Single(refused.Errors["resumePersonalDetails"]));
        Assert.Empty(emptied.Preferences!.ResumePersonalDetails!);
        Assert.Empty(kit.Stored.Value.ResumePersonalDetails);
    }

    // ---- Step 2.5: the sources the user switched off

    [Fact]
    public async Task ThePreferences_NameTheSourcesThereAre_AndWhichOfThemAreSwitchedOff()
    {
        var kit = Create(sources: ["Greenhouse", "Lever", "Arbeitnow", "greenhouse"]);

        var fresh = await kit.Service.GetAsync(CancellationToken.None);
        var saved = await kit.Service.UpdateAsync(User, Request() with { DisabledSources = [" lever ", "ARBEITNOW", "Lever"] }, CancellationToken.None);

        // Each source once, in the order they are asked.
        Assert.Equal(["Greenhouse", "Lever", "Arbeitnow"], fresh.KnownSources);
        Assert.Empty(fresh.DisabledSources!);
        Assert.True(saved.Saved);
        // Written as the source is named, each once.
        Assert.Equal(["Lever", "Arbeitnow"], saved.Preferences!.DisabledSources);
        Assert.Equal(["Lever", "Arbeitnow"], kit.Stored.Value.DisabledSources);
        Assert.EndsWith("; SourcesOff=Lever+Arbeitnow", Assert.Single(kit.Audit.Events).Details);
    }

    [Fact]
    public async Task TheSwitches_StayWhenARequestLeavesThemOut_AndGoWhenItSendsAnEmptyList()
    {
        var kit = Create(new JobSearchPreferences { DisabledSources = ["Lever"] }, sources: ["Greenhouse", "Lever"]);

        var leftOut = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]), CancellationToken.None);
        var emptied = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { DisabledSources = [] }, CancellationToken.None);

        Assert.Equal(["Lever"], leftOut.Preferences!.DisabledSources);
        Assert.Empty(emptied.Preferences!.DisabledSources!);
        Assert.Empty(kit.Stored.Value.DisabledSources);
        Assert.EndsWith("; SourcesOff=(none)", kit.Audit.Events[^1].Details);
    }

    [Fact]
    public async Task ANameThatIsNoSourceOfTheApp_IsRefused_AndNothingIsSaved()
    {
        var kit = Create(sources: ["Greenhouse", "Lever"]);
        var withoutSources = Create();

        var refused = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { DisabledSources = ["Lever", "LinkedIn"] }, CancellationToken.None);
        var none = await withoutSources.Service.UpdateAsync(User, Request() with { DisabledSources = ["Lever"] }, CancellationToken.None);

        Assert.False(refused.Saved);
        Assert.Equal("Not a job source of this app: LinkedIn. The sources are: Greenhouse, Lever.", Assert.Single(refused.Errors["disabledSources"]));
        Assert.Empty(kit.Stored.Value.PreferredCountries);
        Assert.Empty(kit.Stored.Value.DisabledSources);
        Assert.Empty(kit.Audit.Events);
        Assert.Equal("Not a job source of this app: Lever. It has none that could be switched off.", Assert.Single(none.Errors["disabledSources"]));
    }

    [Fact]
    public async Task ASourceThatWasSwitchedOff_AndIsNoLongerOneOfTheApps_IsStillListedAsSwitchedOff_AndCanBeTakenOut()
    {
        // A source can go with a later version. The switch that was saved for it does no harm, and the user can clear it.
        var kit = Create(new JobSearchPreferences { DisabledSources = ["Monster"] }, sources: ["Greenhouse"]);

        var shown = await kit.Service.GetAsync(CancellationToken.None);
        var kept = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]), CancellationToken.None);
        var cleared = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { DisabledSources = [] }, CancellationToken.None);

        Assert.Equal(["Monster"], shown.DisabledSources);
        Assert.Equal(["Greenhouse"], shown.KnownSources);
        Assert.True(kept.Saved);
        Assert.Equal(["Monster"], kept.Preferences!.DisabledSources);
        Assert.Empty(cleared.Preferences!.DisabledSources!);
    }

    // ---- Step 2.4: the fit score from which a job is marked as qualified

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(100)]
    public async Task TheMinimumFitScore_IsTheUsersOnceSaved_AndStaysWhenARequestLeavesItOut(int score)
    {
        var kit = Create(configuredFitScore: 72);

        var saved = await kit.Service.UpdateAsync(User, Request() with { MinimumFitScore = score }, CancellationToken.None);
        var later = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]), CancellationToken.None);

        Assert.Equal(score, saved.Preferences!.MinimumFitScore);
        Assert.Equal(score, saved.Preferences.Effective!.MinimumFitScore);
        Assert.False(saved.Preferences.Effective.MinimumFitScoreIsDefault);
        Assert.Equal(72, saved.Preferences.Defaults!.MinimumFitScore);
        Assert.Equal(score, later.Preferences!.Effective!.MinimumFitScore);
        Assert.Equal(score, kit.Stored.Value.MinimumFitScore);
        Assert.Contains($"MinimumFit={score};", kit.Audit.Events[0].Details);
    }

    [Fact]
    public async Task WithNoMinimumFitScoreSaved_TheOneOfTheConfigurationApplies_AndIsNotCopiedIntoTheUsersData()
    {
        var kit = Create(configuredFitScore: 72);

        var untouched = await kit.Service.GetAsync(CancellationToken.None);
        var result = await kit.Service.UpdateAsync(User, Request(roleFamilies: [Family("Backend Engineer")]), CancellationToken.None);

        Assert.Null(untouched.MinimumFitScore);
        Assert.Equal(72, untouched.Effective!.MinimumFitScore);
        Assert.True(untouched.Effective.MinimumFitScoreIsDefault);
        Assert.Equal(72, untouched.Defaults!.MinimumFitScore);
        Assert.True(result.Saved);
        Assert.Null(kit.Stored.Value.MinimumFitScore);
        Assert.True(result.Preferences!.Effective!.MinimumFitScoreIsDefault);
    }

    [Theory]
    [InlineData(null, 60)]
    [InlineData(150, 100)]
    [InlineData(-5, 0)]
    public async Task TheStartingFitScore_IsSixtyWithoutAConfiguration_AndNeverOutsideZeroToAHundred(int? configured, int expected)
    {
        var answer = await Create(configuredFitScore: configured).Service.GetAsync(CancellationToken.None);

        Assert.Equal(expected, answer.Defaults!.MinimumFitScore);
        Assert.Equal(expected, answer.Effective!.MinimumFitScore);
    }

    [Fact]
    public async Task TheSavedMinimumFitScore_CanBeTakenAway_SoThatTheStartingValueAppliesAgain()
    {
        var kit = Create(new JobSearchPreferences { MinimumFitScore = 45, MinimumSkillCoveragePercent = 30 }, configuredFitScore: 72);

        var result = await kit.Service.UpdateAsync(User, Request() with { ResetMinimumFitScore = true }, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Null(kit.Stored.Value.MinimumFitScore);
        Assert.Null(result.Preferences!.MinimumFitScore);
        Assert.True(result.Preferences.Effective!.MinimumFitScoreIsDefault);
        Assert.Equal(72, result.Preferences.Effective.MinimumFitScore);
        // The other minimum is another setting, and stays.
        Assert.Equal(30, kit.Stored.Value.MinimumSkillCoveragePercent);
        Assert.Contains("MinimumFit=(starting value)", Assert.Single(kit.Audit.Events).Details);
    }

    [Fact]
    public async Task ARequestThatGivesAMinimumFitScore_AndTakesItAway_IsRefused()
    {
        var kit = Create(new JobSearchPreferences { MinimumFitScore = 45 });

        var result = await kit.Service.UpdateAsync(User, Request() with { MinimumFitScore = 70, ResetMinimumFitScore = true }, CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["Give a minimum fit score or go back to the starting value, not both."], result.Errors["minimumFitScore"]);
        Assert.Equal(45, kit.Stored.Value.MinimumFitScore);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task AMinimumFitScoreOutsideZeroToAHundred_IsRefused(int score)
    {
        var kit = Create();

        var result = await kit.Service.UpdateAsync(User, Request() with { MinimumFitScore = score }, CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Equal(["The minimum fit score is a whole number from 0 to 100."], result.Errors["minimumFitScore"]);
        Assert.Equal(0, kit.Stored.Saves);
    }

    [Fact]
    public void AMinimumFitScoreInAFile_ThatIsOutsideZeroToAHundred_IsReadAsTheNearestThatIsNot()
    {
        Assert.Equal(100, new JobSearchPreferences { MinimumFitScore = 250 }.Normalized().MinimumFitScore);
        Assert.Equal(0, new JobSearchPreferences { MinimumFitScore = -3 }.Normalized().MinimumFitScore);
        Assert.Null(new JobSearchPreferences().Normalized().MinimumFitScore);
    }

    // ---- Step 2.3: remote roles that name no place, and places the user lists by name

    [Fact]
    public async Task RemoteRolesWithoutAPlace_Count_UntilTheUserSaysOtherwise_AndTheAnswerSaysWhichItIs()
    {
        var kit = Create();

        var untouched = await kit.Service.GetAsync(CancellationToken.None);
        var leftOut = (await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { IncludeRemoteWithoutArea = false }, CancellationToken.None)).Preferences!;
        // A request that does not know the setting leaves it as it is.
        var kept = (await kit.Service.UpdateAsync(User, EarlierRequest(countries: ["Germany"]), CancellationToken.None)).Preferences!;
        var counted = (await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { IncludeRemoteWithoutArea = true }, CancellationToken.None)).Preferences!;

        // Nothing is written for the user: the saved value is empty until they decide, and what a search uses is said beside it.
        Assert.Null(untouched.IncludeRemoteWithoutArea);
        Assert.True(untouched.Effective!.IncludeRemoteWithoutArea);
        Assert.False(leftOut.IncludeRemoteWithoutArea);
        Assert.False(leftOut.Effective!.IncludeRemoteWithoutArea);
        Assert.False(kept.IncludeRemoteWithoutArea);
        Assert.True(counted.IncludeRemoteWithoutArea);
        Assert.Contains("RemoteWithoutArea=left out", kit.Audit.Events[0].Details);
        Assert.Contains("RemoteWithoutArea=counted", kit.Audit.Events[2].Details);
    }

    [Fact]
    public async Task PlacesTheUserLists_AreSavedCleaned_KeptByARequestThatDoesNotKnowThem_AndNeverWrittenToTheAuditTrail()
    {
        var kit = Create();

        var saved = (await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { LocationKeywords = [" Rhein-Main ", "Leiden", "leiden", ""] }, CancellationToken.None)).Preferences!;
        var kept = (await kit.Service.UpdateAsync(User, EarlierRequest(countries: ["Germany"]), CancellationToken.None)).Preferences!;
        var cleared = (await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { LocationKeywords = [] }, CancellationToken.None)).Preferences!;

        Assert.Equal(["Rhein-Main", "Leiden"], saved.LocationKeywords);
        Assert.Equal(["Rhein-Main", "Leiden"], saved.Effective!.LocationKeywords);
        Assert.Equal(["Rhein-Main", "Leiden"], kept.LocationKeywords);
        Assert.Empty(cleared.LocationKeywords!);
        Assert.Contains("Places=2", kit.Audit.Events[0].Details);
        Assert.All(kit.Audit.Events, entry => Assert.DoesNotContain("Leiden", entry.Details));
    }

    [Fact]
    public async Task TooManyPlaces_OrOneThatIsTooLong_AreRefused_AndNothingIsSaved()
    {
        var kit = Create();
        var many = Enumerable.Range(1, JobSearchPreferences.MaxLocationKeywords + 1).Select(i => $"Place {i}").ToList();

        var tooMany = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { LocationKeywords = many }, CancellationToken.None);
        var tooLong = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { LocationKeywords = [new string('x', JobSearchPreferences.MaxLocationKeywordLength + 1)] }, CancellationToken.None);
        var atTheLimit = await kit.Service.UpdateAsync(User, Request(countries: ["Germany"]) with { LocationKeywords = many.Take(JobSearchPreferences.MaxLocationKeywords).Append(new string('x', JobSearchPreferences.MaxLocationKeywordLength)).Skip(1).ToList() }, CancellationToken.None);

        Assert.False(tooMany.Saved);
        Assert.Equal($"Save at most {JobSearchPreferences.MaxLocationKeywords} places.", Assert.Single(tooMany.Errors["locationKeywords"]));
        Assert.False(tooLong.Saved);
        Assert.StartsWith($"A place has at most {JobSearchPreferences.MaxLocationKeywordLength} characters", Assert.Single(tooLong.Errors["locationKeywords"]));
        Assert.True(atTheLimit.Saved);
        Assert.Equal(JobSearchPreferences.MaxLocationKeywords, atTheLimit.Preferences!.LocationKeywords!.Count);
        Assert.Single(kit.Audit.Events);
    }

    [Fact]
    public async Task TheAnswer_NamesTheCountriesTheAppKnows_AndSaysWhichOfTheUsersItFindsByNameOnly()
    {
        var kit = Create();

        var answer = (await kit.Service.UpdateAsync(User, Request(countries: ["Germany", "Japan", "Other European Countries", "DACH", "deutschland"]), CancellationToken.None)).Preferences!;

        // The form offers these. They are the catalogue's, not a list of the page's own.
        Assert.Equal(CountryCatalogue.Names, answer.KnownCountries);
        Assert.Contains("Germany", answer.KnownCountries!);
        Assert.Contains("Other European Countries", answer.KnownCountries!);
        // A country, a wider area and another name of a country are known. "Japan" is not: no city of it is, so it is
        // found only where a location has the word, and the answer says so instead of leaving the user to find out.
        Assert.Equal(["Japan"], answer.Effective!.CountriesMatchedByNameOnly);
        // What the user wrote is kept as written.
        Assert.Equal(["Germany", "Japan", "Other European Countries", "DACH", "deutschland"], answer.PreferredCountries);
    }

    [Fact]
    public void AFileOfAnEarlierVersion_IsReadAsWhatItMeant()
    {
        // Roles by name, one work mode, no priority, no minimum: what the Settings page saved before this step.
        var earlier = new JobSearchPreferences
        {
            PreferredCountries = [" Germany ", "germany", "Netherlands"],
            PreferredRoles = [" Backend Engineer ", "backend engineer", "Platform Engineer"],
            WorkMode = " Hybrid ",
            SponsorshipMode = (SponsorshipFilterMode)42
        };

        var read = earlier.Normalized();

        Assert.Equal(["Germany", "Netherlands"], read.PreferredCountries);
        Assert.Equal(["Backend Engineer", "Platform Engineer"], read.RoleFamilies.Select(family => family.Name));
        Assert.All(read.RoleFamilies, family => Assert.Empty(family.Aliases));
        Assert.Equal(["Backend Engineer", "Platform Engineer"], read.PreferredRoles);
        Assert.Equal(["Hybrid"], read.WorkModes);
        Assert.Equal("Hybrid", read.WorkMode);
        Assert.Empty(read.PriorityCountries);
        Assert.Null(read.MinimumSkillCoveragePercent);
        Assert.Equal(SponsorshipFilterMode.RELAXED, read.SponsorshipMode);
        // Cleaning twice changes nothing more.
        Assert.Equivalent(read, read.Normalized(), strict: true);
    }

    [Fact]
    public void StartingValuesThatContradictThemselves_AreCleanedTheSameWay()
    {
        var read = new JobDiscoveryDefaults
        {
            RoleFamilies = [new RoleFamily { Name = " Engineer ", Aliases = [" Developer ", "developer"] }, new RoleFamily { Name = " " }],
            Countries = [" Germany ", "Germany", "Ireland"],
            PriorityCountries = ["Ireland", "Singapore"],
            MinimumSkillCoveragePercent = 250
        }.Normalized();

        Assert.Equal("Engineer", Assert.Single(read.RoleFamilies).Name);
        Assert.Equal(["Developer"], read.RoleFamilies[0].Aliases);
        Assert.Equal(["Germany", "Ireland"], read.Countries);
        // A priority that is not a starting country is a priority among nothing.
        Assert.Equal(["Ireland"], read.PriorityCountries);
        Assert.Equal(100, read.MinimumSkillCoveragePercent);
    }
}
