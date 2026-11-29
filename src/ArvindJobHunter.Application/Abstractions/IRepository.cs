namespace ArvindJobHunter.Application.Abstractions;

public interface IJsonStore<T>
    where T : class, new()
{
    Task<T> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(T value, CancellationToken cancellationToken);

    /// <summary>True once the document has been saved at least once (a missing file loads as <c>new T()</c>).</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken);
}

/// <summary>Cached, in-process repository for a list of identifiable aggregates persisted as one JSON file.</summary>
public interface IRepository<T>
    where T : class
{
    Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken);
    Task<T?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task UpsertAsync(T item, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the item as it is stored now, and saves it. Returns the changed item, or null when there is none with
    /// that id. A change that returns the item it was given saves nothing.
    /// <para>
    /// A caller that read an item some time ago, worked on it and writes all of it back overwrites whatever was saved
    /// meanwhile. Here the change is applied to the stored item, so only what the change touches is replaced. A store
    /// that several requests write to does the reading, the change and the saving as one step; the change must
    /// therefore be quick and must not use the repository itself.
    /// </para>
    /// </summary>
    async Task<T?> UpdateAsync(Guid id, Func<T, T> change, CancellationToken cancellationToken)
    {
        var current = await GetAsync(id, cancellationToken);
        if (current is null) return null;
        var updated = change(current);
        if (!ReferenceEquals(updated, current)) await UpsertAsync(updated, cancellationToken);
        return updated;
    }

    /// <summary>
    /// Changes every item as it is stored now, and returns how many were changed. A change that returns the item it
    /// was given changes nothing. A store that several requests write to does this as one step and saves once; the
    /// change must be quick, must not use the repository itself and must not give an item another id.
    /// </summary>
    async Task<int> UpdateAllAsync(Func<T, T> change, CancellationToken cancellationToken)
    {
        var changed = 0;
        foreach (var current in await ListAsync(cancellationToken))
        {
            var updated = change(current);
            if (ReferenceEquals(updated, current)) continue;
            await UpsertAsync(updated, cancellationToken);
            changed++;
        }

        return changed;
    }
}
