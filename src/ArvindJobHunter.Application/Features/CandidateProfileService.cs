using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

public sealed class CandidateProfileService(ICandidateProfileRepository repository, AuditService audit, ILogger<CandidateProfileService> logger)
{
    public static readonly Guid LocalCandidateId = Domain.LocalUser.CandidateId;

    private const int MaxAuditDetail = 600;

    public Task<CandidateProfile?> GetCurrentAsync(CancellationToken cancellationToken) =>
        GetAsync(LocalCandidateId, cancellationToken);

    public Task<CandidateProfile?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        repository.GetAsync(id, cancellationToken);

    /// <summary>
    /// Saves the profile as the user typed it (<see cref="ProfileChange.Manual"/>) or accepted it from a document
    /// (<see cref="ProfileChange.ResumeImport"/>, with the document's name). Each change is kept in the profile's history
    /// and written to the audit trail with the values before and after. Values equal to the saved ones change nothing,
    /// and nothing is written.
    /// </summary>
    public async Task<CandidateProfile> UpdateAsync(
        Guid id,
        string name,
        string currentRole,
        string? currentCompany,
        Guid userId,
        CancellationToken cancellationToken,
        string source = ProfileChange.Manual,
        string? sourceReference = null)
    {
        var existing = await repository.GetAsync(id, cancellationToken);
        CandidateProfile profile;
        IReadOnlyList<string> changed;
        if (existing is null)
        {
            profile = new CandidateProfile(id, name, currentRole, currentCompany, source, sourceReference);
            changed = profile.History.Select(change => change.Field).ToList();
        }
        else
        {
            profile = existing;
            changed = profile.Update(name, currentRole, currentCompany, source, sourceReference);
            if (changed.Count == 0) return profile;
        }

        await repository.SaveAsync(profile, cancellationToken);
        logger.LogInformation("Candidate profile {CandidateId} {Operation} (revision {Revision}, {Source}): {Fields}",
            id, existing is null ? "created" : "updated", profile.Revision, source, string.Join(", ", changed));
        var fromImport = string.Equals(source, ProfileChange.ResumeImport, StringComparison.OrdinalIgnoreCase);
        var details = string.Join("; ", profile.History.Where(change => change.Revision == profile.Revision).Select(Describe))
            + (fromImport ? $"; accepted from {sourceReference ?? "a resume"}" : "");
        await audit.RecordAsync(userId, fromImport ? "PROFILE_UPDATED_FROM_IMPORT" : "PROFILE_UPDATED", "CandidateProfile", id.ToString(), "SUCCESS",
            details.Length <= MaxAuditDetail ? details : details[..(MaxAuditDetail - 1)] + "…", cancellationToken);
        return profile;
    }

    private static string Describe(ProfileChange change) =>
        $"{change.Field}: {(change.From is null ? "(none)" : $"\"{change.From}\"")} -> {(change.To is null ? "(none)" : $"\"{change.To}\"")}";
}