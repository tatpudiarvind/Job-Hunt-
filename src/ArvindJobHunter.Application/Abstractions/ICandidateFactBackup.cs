namespace ArvindJobHunter.Application.Abstractions;

/// <summary>Keeps a copy of the stored candidate facts before a migration changes them.</summary>
public interface ICandidateFactBackup
{
    /// <summary>Returns where the copy was written, or null when no facts have been stored yet.</summary>
    Task<string?> CreateAsync(string label, CancellationToken cancellationToken);
}
