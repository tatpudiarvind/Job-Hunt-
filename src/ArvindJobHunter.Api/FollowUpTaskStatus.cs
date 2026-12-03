namespace ArvindJobHunter.Api;

/// <summary>
/// How the check for due follow-up reminders (<see cref="FollowUpProposalHostedService"/>) stands: whether it is on,
/// how often it runs, and how its last run ended. The setup check reads it.
/// </summary>
public sealed class FollowUpTaskStatus
{
    private readonly Lock gate = new();
    private (bool? Enabled, TimeSpan Every, DateTimeOffset? LastRunAt, string? LastError) state;

    /// <summary>Null until the task has started.</summary>
    public bool? Enabled { get { lock (gate) return state.Enabled; } }

    public TimeSpan Every { get { lock (gate) return state.Every; } }

    public DateTimeOffset? LastRunAt { get { lock (gate) return state.LastRunAt; } }

    /// <summary>Why the last run failed; null when it did not.</summary>
    public string? LastError { get { lock (gate) return state.LastError; } }

    public void Started(bool enabled, TimeSpan every)
    {
        lock (gate) state = (enabled, every, state.LastRunAt, state.LastError);
    }

    public void Ran(DateTimeOffset at, string? error)
    {
        lock (gate) state = (state.Enabled, state.Every, at, error);
    }
}
