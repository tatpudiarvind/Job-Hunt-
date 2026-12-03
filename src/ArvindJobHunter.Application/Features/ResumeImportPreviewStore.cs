namespace ArvindJobHunter.Application.Features;

/// <summary>One proposed fact held between preview and confirmation, with the evidence it was located at.</summary>
public sealed record ResumeImportSessionItem(string Id, string FactType, string Name, string Value, int Paragraph, string? Section, string Excerpt);

/// <summary>What one preview proposed. Held in memory only: a preview changes no stored data.</summary>
public sealed record ResumeImportSession(
    Guid Id,
    string DocumentPath,
    string DocumentName,
    string DocumentHash,
    string Method,
    string? LlmProvider,
    string? LlmModel,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<ResumeImportSessionItem> Items,
    IReadOnlyDictionary<string, ExtractedResumeField> ProfileFields,
    ExtractedResumeField? LinkedInUrl,
    string? LlmPrompt = null);

/// <summary>
/// Keeps recent previews so a confirmation can only accept what the preview actually proposed, with the evidence the
/// server located. Nothing here is written to disk; previews expire and are lost when the application stops.
/// </summary>
public sealed class ResumeImportPreviewStore(TimeProvider? timeProvider = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);
    public const int Capacity = 8;

    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<Guid, ResumeImportSession> sessions = [];
    private readonly Lock gate = new();
    private readonly SemaphoreSlim confirming = new(1, 1);

    public DateTimeOffset Now => time.GetUtcNow();

    /// <summary>
    /// Lets one confirmation run at a time. A second request for the same preview then sees what the first one stored
    /// and adds nothing twice. Dispose the result to let the next confirmation in.
    /// </summary>
    public async Task<IDisposable> BeginConfirmationAsync(CancellationToken cancellationToken)
    {
        await confirming.WaitAsync(cancellationToken);
        return new Confirmation(confirming);
    }

    public void Add(ResumeImportSession session)
    {
        lock (gate)
        {
            RemoveExpired();
            sessions[session.Id] = session;
            foreach (var oldest in sessions.Values.OrderByDescending(s => s.CreatedAt).Skip(Capacity).Select(s => s.Id).ToList())
            {
                sessions.Remove(oldest);
            }
        }
    }

    /// <summary>The preview, or null when it is unknown or has expired.</summary>
    public ResumeImportSession? Find(Guid id)
    {
        lock (gate)
        {
            RemoveExpired();
            return sessions.GetValueOrDefault(id);
        }
    }

    private void RemoveExpired()
    {
        var now = Now;
        foreach (var expired in sessions.Values.Where(s => s.ExpiresAt <= now).Select(s => s.Id).ToList())
        {
            sessions.Remove(expired);
        }
    }

    private sealed class Confirmation(SemaphoreSlim gate) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0) gate.Release();
        }
    }
}
