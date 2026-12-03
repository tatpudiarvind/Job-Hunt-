using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Infrastructure.Persistence;

/// <summary>
/// <c>candidate.json</c>. Times, revision and history were added in Phase 3; a file written earlier has none of them
/// and loads as a profile with no recorded times and an empty history.
/// </summary>
public sealed class CandidateProfileDocument
{
    public Guid? Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string CurrentRole { get; init; } = string.Empty;
    public string? CurrentCompany { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public int Revision { get; init; }
    public List<ProfileChange>? History { get; init; }

    public static CandidateProfileDocument From(CandidateProfile profile) => new()
    {
        Id = profile.Id,
        Name = profile.Name,
        CurrentRole = profile.CurrentRole,
        CurrentCompany = profile.CurrentCompany,
        CreatedAt = profile.CreatedAt,
        UpdatedAt = profile.UpdatedAt,
        Revision = profile.Revision,
        History = profile.History.ToList()
    };

    public CandidateProfile ToDomain() =>
        CandidateProfile.Restore(Id!.Value, Name, CurrentRole, CurrentCompany, CreatedAt, UpdatedAt, Revision, History);
}