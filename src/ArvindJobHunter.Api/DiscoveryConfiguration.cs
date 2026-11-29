using System.Globalization;
using ArvindJobHunter.Application.Abstractions;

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

    private static IReadOnlyList<string> Values(IConfigurationSection section) =>
        section.GetChildren().Select(child => child.Value ?? "").ToList();
}
