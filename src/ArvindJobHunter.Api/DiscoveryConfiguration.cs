using System.Globalization;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Jobs;

namespace ArvindJobHunter.Api;

/// <summary>Reads what a job search starts from out of configuration.</summary>
public static class DiscoveryConfiguration
{
    /// <summary>
    /// The starting roles, countries and skill threshold (<c>Discovery:Defaults</c>). A section that is missing gives no
    /// role and no country: the application supplies none of its own.
    /// </summary>
    public static JobDiscoveryDefaults ReadDefaults(IConfiguration configuration)
    {
        var section = configuration.GetSection("Discovery:Defaults");
        return new JobDiscoveryDefaults
        {
            RoleFamilies = section.GetSection("RoleFamilies").GetChildren()
                .Select(family => new RoleFamily { Name = family["Name"] ?? "", Aliases = Values(family.GetSection("Aliases")) })
                .ToList(),
            Countries = Values(section.GetSection("Countries")),
            PriorityCountries = Values(section.GetSection("PriorityCountries")),
            MinimumSkillCoveragePercent = int.TryParse(section["MinimumSkillCoveragePercent"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent)
                ? percent
                : JobDiscoveryDefaults.StandardMinimumSkillCoveragePercent
        }.Normalized();
    }

    /// <summary>
    /// Which boards the job sources ask and the limits they keep (<c>Discovery:Greenhouse:Boards</c>,
    /// <c>Discovery:Lever:Accounts</c>, <c>Discovery:Arbeitnow:MaxPages</c>, <c>Discovery:Limits</c>). A board is written
    /// as its name at the provider, or as a name with the employer it belongs to. A list that is missing gives no
    /// board: the application names no employer of its own.
    /// </summary>
    public static JobSourceOptions ReadSources(IConfiguration configuration)
    {
        var discovery = configuration.GetSection("Discovery");
        var limits = discovery.GetSection("Limits");
        return new JobSourceOptions
        {
            GreenhouseBoards = Boards(discovery.GetSection("Greenhouse:Boards")),
            LeverAccounts = Boards(discovery.GetSection("Lever:Accounts")),
            ArbeitnowMaxPages = Whole(discovery["Arbeitnow:MaxPages"], JobSourceOptions.StandardArbeitnowMaxPages),
            MaxResponseBytes = Math.Clamp(Whole(limits["MaxResponseMegabytes"], (int)(JobSourceOptions.StandardMaxResponseBytes / (1024 * 1024))), 0, 1024) * 1024L * 1024L,
            MaxConcurrentRequests = Whole(limits["MaxConcurrentRequests"], JobSourceOptions.StandardMaxConcurrentRequests),
            RequestTimeoutSeconds = Whole(limits["RequestTimeoutSeconds"], JobSourceOptions.StandardRequestTimeoutSeconds)
        }.Normalized();
    }

    private static IReadOnlyList<CareerBoard> Boards(IConfigurationSection section) =>
        section.GetChildren().Select(board => new CareerBoard(board["Company"] ?? "", board["Token"] ?? board.Value ?? "")).ToList();

    private static int Whole(string? written, int otherwise) =>
        int.TryParse(written, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : otherwise;

    private static IReadOnlyList<string> Values(IConfigurationSection section) =>
        section.GetChildren().Select(child => child.Value ?? "").ToList();
}
