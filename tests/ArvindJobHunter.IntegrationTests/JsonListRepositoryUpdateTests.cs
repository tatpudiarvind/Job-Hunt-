using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Persistence;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>
/// Changing an item as it is stored now. A job is written by the user, by an analysis that waited for a model and
/// by a discovery run; each of them changes the stored item, so none overwrites what another saved meanwhile.
/// </summary>
public sealed class JsonListRepositoryUpdateTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-repo-update-{Guid.NewGuid():N}");
    private readonly Guid id = Guid.NewGuid();

    public JsonListRepositoryUpdateTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private string FilePath => Path.Combine(directory, "tallies.json");

    private JsonFileStore<List<Tally>> FileStore() => new(directory, "tallies.json");

    private async Task<JsonListRepository<Tally>> RepositoryAsync(IJsonStore<List<Tally>>? store = null)
    {
        var repository = new JsonListRepository<Tally>(store ?? FileStore(), t => t.Id);
        await repository.UpsertAsync(new Tally(id, 0, "as created"), CancellationToken.None);
        return repository;
    }

    [Fact]
    public async Task ChangesMadeAtTheSameTime_AreAllKept_AndNoneRunsWhileAnotherDoes()
    {
        var repository = await RepositoryAsync();
        var inside = 0;
        var overlapped = false;
        Tally AddOne(Tally stored)
        {
            if (Interlocked.Increment(ref inside) > 1) overlapped = true;
            // Long enough for another change to start, were it allowed to.
            Thread.Sleep(3);
            Interlocked.Decrement(ref inside);
            return stored with { Count = stored.Count + 1 };
        }

        await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => Task.Run(() => repository.UpdateAsync(id, AddOne, CancellationToken.None))));

        Assert.False(overlapped);
        Assert.Equal(24, (await repository.GetAsync(id, CancellationToken.None))!.Count);
        // And in the file, not only in memory.
        var reloaded = await new JsonListRepository<Tally>(FileStore(), t => t.Id).GetAsync(id, CancellationToken.None);
        Assert.Equal(24, reloaded!.Count);
    }

    [Fact]
    public async Task AChange_TouchesOnlyWhatItChanges_SoWhatAnotherSavedMeanwhileIsKept()
    {
        var repository = await RepositoryAsync();
        // Read some time ago, and worked on since.
        var readEarlier = await repository.GetAsync(id, CancellationToken.None);
        await repository.UpdateAsync(id, stored => stored with { Note = "saved meanwhile" }, CancellationToken.None);

        var updated = await repository.UpdateAsync(id, stored => stored with { Count = readEarlier!.Count + 5 }, CancellationToken.None);

        Assert.Equal(new Tally(id, 5, "saved meanwhile"), updated);
        Assert.Equal(updated, await repository.GetAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task AnItemThatIsNotThere_IsNotCreated_AndTheChangeIsNotRun()
    {
        var repository = await RepositoryAsync();
        var before = File.ReadAllBytes(FilePath);
        var ran = false;

        var result = await repository.UpdateAsync(Guid.NewGuid(), stored => { ran = true; return stored with { Count = 9 }; }, CancellationToken.None);

        Assert.Null(result);
        Assert.False(ran);
        Assert.Single(await repository.ListAsync(CancellationToken.None));
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Fact]
    public async Task AChangeThatReturnsTheItemItWasGiven_WritesNothing()
    {
        var store = new CountingStore(FileStore());
        var repository = await RepositoryAsync(store);
        var savesBefore = store.Saves;

        var result = await repository.UpdateAsync(id, stored => stored, CancellationToken.None);

        Assert.Equal(new Tally(id, 0, "as created"), result);
        Assert.Equal(savesBefore, store.Saves);
    }

    [Fact]
    public async Task WhenTheFileCannotBeWritten_TheItemStaysAsItWas_AndALaterChangeStillWorks()
    {
        var store = new CountingStore(FileStore());
        var repository = await RepositoryAsync(store);
        store.FailNextSave = true;

        await Assert.ThrowsAsync<IOException>(() => repository.UpdateAsync(id, stored => stored with { Count = 7 }, CancellationToken.None));

        // What is in memory does not run ahead of what is in the file.
        Assert.Equal(0, (await repository.GetAsync(id, CancellationToken.None))!.Count);
        var later = await repository.UpdateAsync(id, stored => stored with { Count = stored.Count + 1 }, CancellationToken.None);
        Assert.Equal(1, later!.Count);
        Assert.Equal(1, (await new JsonListRepository<Tally>(FileStore(), t => t.Id).GetAsync(id, CancellationToken.None))!.Count);
    }

    [Fact]
    public async Task AChange_MayNotGiveTheItemAnotherId()
    {
        var repository = await RepositoryAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateAsync(id, stored => stored with { Id = Guid.NewGuid() }, CancellationToken.None));

        Assert.Equal(new Tally(id, 0, "as created"), Assert.Single(await repository.ListAsync(CancellationToken.None)));
    }

    [Fact]
    public async Task ARepositoryWithoutAStepOfItsOwn_StillChangesTheStoredItem()
    {
        // What the interface does by default, for a store that only one caller writes to.
        IRepository<Tally> repository = new PlainRepository();
        await repository.UpsertAsync(new Tally(id, 2, "as created"), CancellationToken.None);

        var updated = await repository.UpdateAsync(id, stored => stored with { Count = stored.Count + 1 }, CancellationToken.None);
        var unchanged = await repository.UpdateAsync(id, stored => stored, CancellationToken.None);
        var missing = await repository.UpdateAsync(Guid.NewGuid(), stored => stored with { Count = 99 }, CancellationToken.None);

        Assert.Equal(3, updated!.Count);
        Assert.Same(updated, unchanged);
        Assert.Null(missing);
        // Written when it was created and for the one change. Not for the change that changed nothing.
        Assert.Equal(2, ((PlainRepository)repository).Upserts);
    }

    // ---- Step 2.6: what a discovery run found out about every stored job is written in one step

    [Fact]
    public async Task ChangingEveryItem_ChangesThoseTheChangeChanges_AndWritesTheFileOnce()
    {
        var store = new CountingStore(FileStore());
        var repository = await RepositoryAsync(store);
        var other = Guid.NewGuid();
        await repository.UpsertAsync(new Tally(other, 4, "another"), CancellationToken.None);
        var savesBefore = store.Saves;

        var changed = await repository.UpdateAllAsync(stored => stored.Count > 0 ? stored with { Count = stored.Count + 1 } : stored, CancellationToken.None);
        var none = await repository.UpdateAllAsync(stored => stored, CancellationToken.None);

        Assert.Equal((1, 0), (changed, none));
        Assert.Equal(savesBefore + 1, store.Saves);
        Assert.Equal([0, 5], (await new JsonListRepository<Tally>(FileStore(), t => t.Id).ListAsync(CancellationToken.None)).Select(t => t.Count).Order());
    }

    [Fact]
    public async Task WhenChangingEveryItemFails_NothingIsChanged_InMemoryOrInTheFile()
    {
        var store = new CountingStore(FileStore());
        var repository = await RepositoryAsync(store);
        var other = Guid.NewGuid();
        await repository.UpsertAsync(new Tally(other, 4, "another"), CancellationToken.None);
        var before = File.ReadAllBytes(FilePath);

        // The file cannot be written; a change gives an item another id; a change throws on the second item.
        store.FailNextSave = true;
        await Assert.ThrowsAsync<IOException>(() => repository.UpdateAllAsync(stored => stored with { Count = 9 }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateAllAsync(stored => stored.Id == other ? stored with { Id = Guid.NewGuid() } : stored with { Count = 9 }, CancellationToken.None));
        await Assert.ThrowsAsync<FormatException>(() => repository.UpdateAllAsync(stored => stored.Id == other ? throw new FormatException() : stored with { Count = 9 }, CancellationToken.None));

        Assert.Equal([0, 4], (await repository.ListAsync(CancellationToken.None)).Select(t => t.Count).Order());
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Fact]
    public async Task ARepositoryWithoutAStepOfItsOwn_StillChangesEveryItem()
    {
        IRepository<Tally> repository = new PlainRepository();
        await repository.UpsertAsync(new Tally(id, 2, "as created"), CancellationToken.None);
        await repository.UpsertAsync(new Tally(Guid.NewGuid(), 0, "another"), CancellationToken.None);

        var changed = await repository.UpdateAllAsync(stored => stored.Count > 0 ? stored with { Count = 7 } : stored, CancellationToken.None);

        Assert.Equal(1, changed);
        Assert.Equal(7, (await repository.GetAsync(id, CancellationToken.None))!.Count);
        // Written twice when they were created, and once for the one change.
        Assert.Equal(3, ((PlainRepository)repository).Upserts);
    }

    private sealed record Tally(Guid Id, int Count, string Note);

    private sealed class CountingStore(IJsonStore<List<Tally>> inner) : IJsonStore<List<Tally>>
    {
        public int Saves { get; private set; }
        public bool FailNextSave { get; set; }

        public Task<List<Tally>> LoadAsync(CancellationToken cancellationToken) => inner.LoadAsync(cancellationToken);
        public Task<bool> ExistsAsync(CancellationToken cancellationToken) => inner.ExistsAsync(cancellationToken);

        public Task SaveAsync(List<Tally> value, CancellationToken cancellationToken)
        {
            if (FailNextSave)
            {
                FailNextSave = false;
                throw new IOException("The disk is full.");
            }

            Saves++;
            return inner.SaveAsync(value, cancellationToken);
        }
    }

    private sealed class PlainRepository : IRepository<Tally>
    {
        private readonly Dictionary<Guid, Tally> items = [];
        public int Upserts { get; private set; }

        public Task<IReadOnlyList<Tally>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Tally>>(items.Values.ToList());
        public Task<Tally?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(items.GetValueOrDefault(id));
        public Task UpsertAsync(Tally item, CancellationToken cancellationToken) { items[item.Id] = item; Upserts++; return Task.CompletedTask; }
        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(items.Remove(id));
    }
}
