using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// What the sources answered a short while ago. A search that is repeated within <see cref="Lifetime"/> (the next
/// postings of a run that was limited, a second click) is answered from here, so that the public job boards are not
/// asked again for what they have just said. The result of the run says so, and says when the source was read.
/// <para>
/// An answer is kept for the search it was given to: the same source and the same request. A complete answer and one
/// that is complete in part are kept; a source that failed is asked again. Nothing is written to disk.
/// </para>
/// </summary>
public sealed class JobSourceMemory(TimeProvider? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>How many answers are kept. The oldest goes first.</summary>
    public const int MaxEntries = 12;

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly Dictionary<string, (JobSourceResult Result, DateTimeOffset ReadAt)> entries = new(StringComparer.Ordinal);
    private readonly object gate = new();

    /// <summary>The name an answer is kept under: the source, and everything the request holds.</summary>
    public static string KeyFor(string source, JobDiscoveryRequest request) =>
        $"{source}\n{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))))}";

    /// <summary>The answer kept under that name and when the source gave it, or null when there is none that is recent enough.</summary>
    public (JobSourceResult Result, DateTimeOffset ReadAt)? Find(string key)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(key, out var entry)) return null;
            if (time.GetUtcNow() - entry.ReadAt < Lifetime) return entry;
            entries.Remove(key);
            return null;
        }
    }

    public void Remember(string key, JobSourceResult result, DateTimeOffset readAt)
    {
        if (result.State is not (JobSourceState.OK or JobSourceState.PARTIAL)) return;
        lock (gate)
        {
            var now = time.GetUtcNow();
            foreach (var stale in entries.Where(entry => now - entry.Value.ReadAt >= Lifetime).Select(entry => entry.Key).ToList()) entries.Remove(stale);
            entries[key] = (result, readAt);
            while (entries.Count > MaxEntries) entries.Remove(entries.MinBy(entry => entry.Value.ReadAt).Key);
        }
    }
}