using ArvindJobHunter.Application.Abstractions;

namespace ArvindJobHunter.Infrastructure.Persistence;

public sealed class JsonJobSearchPreferencesProvider(IJsonStore<JobSearchPreferences> store) : IJobSearchPreferencesProvider, ICacheInvalidatable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private JobSearchPreferences? cache;

    public void Invalidate() { gate.Wait(); try { cache = null; } finally { gate.Release(); } }

    public async Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken)
    {
        if (cache is not null) return cache;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (cache is not null) return cache;
            cache = Normalize(await store.LoadAsync(cancellationToken));
            return cache;
        }
        finally { gate.Release(); }
    }

    public async Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            cache = Normalize(preferences);
            await store.SaveAsync(cache, cancellationToken);
        }
        finally { gate.Release(); }
    }

    // The cleaning is the model's own, so that a file edited by hand and a request are cleaned by the same rules.
    private static JobSearchPreferences Normalize(JobSearchPreferences preferences) => preferences.Normalized();
}
