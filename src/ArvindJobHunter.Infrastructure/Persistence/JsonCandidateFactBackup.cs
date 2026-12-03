using System.Globalization;
using ArvindJobHunter.Application.Abstractions;

namespace ArvindJobHunter.Infrastructure.Persistence;

/// <summary>Copies the candidate facts file into the data directory's backups folder before a migration rewrites it.</summary>
public sealed class JsonCandidateFactBackup(string dataDirectory) : ICandidateFactBackup
{
    public const string FactsFileName = "candidate-facts.json";

    public Task<string?> CreateAsync(string label, CancellationToken cancellationToken)
    {
        // When the store found the facts file unreadable it set it aside and loaded its own last good copy (.bak).
        // That copy is then what the facts are, and the next save would overwrite it, so it is the one to keep.
        var current = Path.Combine(dataDirectory, FactsFileName);
        var source = File.Exists(current) ? current : File.Exists(current + ".bak") ? current + ".bak" : null;
        if (source is null) return Task.FromResult<string?>(null);

        var safeLabel = string.Concat(label.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-'));
        var directory = Path.Combine(dataDirectory, "backups", $"{safeLabel}-{DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}");
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, FactsFileName);
        File.Copy(source, target, overwrite: false);
        return Task.FromResult<string?>(target);
    }
}
