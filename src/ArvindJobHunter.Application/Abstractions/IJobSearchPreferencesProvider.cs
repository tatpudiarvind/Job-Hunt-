using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Abstractions;

public sealed record JobSearchPreferences
{
    public IReadOnlyList<string> PreferredCountries { get; init; } = [];
    public string? LinkedInProfileUrl { get; init; }
    public string? ResumeLinkedInProfileUrl { get; init; }
    public IReadOnlyList<string> PreferredRoles { get; init; } = [];
    public string? WorkMode { get; init; }
    public string? SalaryExpectation { get; init; }
    public string? WorkAuthorization { get; init; }

    /// <summary>How what a posting says about visa sponsorship counts in discovery and in the Jobs list. A file without it means relaxed.</summary>
    public SponsorshipFilterMode SponsorshipMode { get; init; } = SponsorshipFilterMode.RELAXED;

    public string? EffectiveLinkedInProfileUrl =>
        !string.IsNullOrWhiteSpace(LinkedInProfileUrl)
            ? LinkedInProfileUrl
            : string.IsNullOrWhiteSpace(ResumeLinkedInProfileUrl) ? null : ResumeLinkedInProfileUrl;
}

public interface IJobSearchPreferencesProvider
{
    Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken);
    Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken);
}
