using System.ComponentModel.DataAnnotations;

namespace ArvindJobHunter.Contracts.Api;

/// <summary>Payload for creating or updating the verified candidate profile.</summary>
public sealed record UpdateCandidateProfileRequest
{
    [Required, MaxLength(200)]
    public required string Name { get; init; }

    [Required, MaxLength(200)]
    public required string CurrentRole { get; init; }

    [MaxLength(200)]
    public string? CurrentCompany { get; init; }
}

/// <summary>
/// Verified candidate profile returned by the API. The times are null for a profile an earlier version wrote, which
/// recorded none. <c>Version</c> is kept for earlier clients and is always empty; <c>Revision</c> counts the changes,
/// and <c>History</c> lists them, oldest first.
/// </summary>
public sealed record CandidateProfileResponse(
    Guid Id,
    string Name,
    string CurrentRole,
    string? CurrentCompany,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt,
    string Version,
    int Revision = 0,
    IReadOnlyList<ProfileChangeResponse>? History = null);

/// <summary>One field change: <c>Source</c> is MANUAL (typed by the user) or RESUME_IMPORT (accepted from the document named).</summary>
public sealed record ProfileChangeResponse(
    DateTimeOffset At,
    int Revision,
    string Field,
    string? From,
    string? To,
    string Source,
    string? SourceReference);