using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Infrastructure.Persistence;

namespace ArvindJobHunter.IntegrationTests;

public sealed class JsonRuntimeSettingsProviderTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-settings-{Guid.NewGuid():N}");

    private static readonly RuntimeSettings Configured = new()
    {
        Mode = ExecutionMode.DRY_RUN,
        LlmProvider = "OpenAI",
        LlmDisplayName = "Configured Gateway",
        LlmBaseUrl = "http://localhost:11434/v1/",
        LlmApiKey = "configured-key",
        LlmModel = "llama3.1:8b",
        MasterResumePath = @"C:\resumes\master.docx",
        QualificationThreshold = 75,
        ApprovalTtlHours = 12
    };

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Fact]
    public async Task WithoutASavedFile_TheConfiguredRuntimeValuesApply()
    {
        var provider = new JsonRuntimeSettingsProvider(new JsonFileStore<RuntimeSettings>(directory, "settings.json"), new MemorySecretStore(), Configured);

        var settings = await provider.GetAsync(CancellationToken.None);

        Assert.Equal(Configured, settings);
    }

    [Fact]
    public async Task ASavedFile_WinsForEditableFields_WhileThresholdAndTtlFollowConfiguration()
    {
        var store = new JsonFileStore<RuntimeSettings>(directory, "settings.json");
        await store.SaveAsync(new RuntimeSettings { Mode = ExecutionMode.LIVE, LlmProvider = "Demo", LlmDisplayName = "Demo", MasterResumePath = "", QualificationThreshold = 60, ApprovalTtlHours = 24 }, CancellationToken.None);
        var provider = new JsonRuntimeSettingsProvider(store, new MemorySecretStore(), Configured);

        var settings = await provider.GetAsync(CancellationToken.None);

        Assert.Equal(ExecutionMode.LIVE, settings.Mode);
        Assert.Equal("Demo", settings.LlmProvider);
        Assert.Equal("", settings.MasterResumePath);
        Assert.Equal(75, settings.QualificationThreshold);
        Assert.Equal(12, settings.ApprovalTtlHours);
        Assert.Equal("configured-key", settings.LlmApiKey);
    }

    [Fact]
    public async Task ALegacyPlainTextKey_IsMigratedIntoTheSecretStore_AndScrubbedFromTheFile()
    {
        var store = new JsonFileStore<RuntimeSettings>(directory, "settings.json");
        await store.SaveAsync(new RuntimeSettings { Mode = ExecutionMode.LIVE, LlmProvider = "Gemini", LlmDisplayName = "Gemini", LlmApiKey = "legacy-key" }, CancellationToken.None);
        var secrets = new MemorySecretStore();
        var provider = new JsonRuntimeSettingsProvider(store, secrets, Configured);

        var settings = await provider.GetAsync(CancellationToken.None);

        Assert.Equal("legacy-key", settings.LlmApiKey);
        Assert.Equal("legacy-key", await secrets.GetAsync("runtime.llmApiKey", CancellationToken.None));
        Assert.Equal("", (await store.LoadAsync(CancellationToken.None)).LlmApiKey);
    }

    [Fact]
    public async Task ASettingsFileOfAnEarlierBuild_HasNoPrices_AndPricesSavedNowAreReadBack()
    {
        // As the builds before Phase 6 wrote it: no llmPrices.
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "settings.json"),
            """{"schemaVersion":1,"lastUpdated":"2026-11-13T09:00:00+00:00","data":{"mode":"DRY_RUN","llmProvider":"OpenAI","llmDisplayName":"OpenAI","llmModel":"gpt-4o-mini"}}""");
        var store = new JsonFileStore<RuntimeSettings>(directory, "settings.json");
        var provider = new JsonRuntimeSettingsProvider(store, new MemorySecretStore(), Configured);

        var loaded = await provider.GetAsync(CancellationToken.None);
        Assert.Equal(ExecutionMode.DRY_RUN, loaded.Mode);
        Assert.Empty(loaded.LlmPrices);

        var price = new LlmPrice("OpenAI", "gpt-4o-mini", 0.15m, 0.6m, "USD");
        await provider.SaveAsync(loaded with { LlmPrices = [price] }, CancellationToken.None);

        var read = await new JsonRuntimeSettingsProvider(store, new MemorySecretStore(), Configured).GetAsync(CancellationToken.None);
        Assert.Equal(price, Assert.Single(read.LlmPrices));
    }

    [Fact]
    public async Task ExistsAsync_BecomesTrueAfterTheFirstSave()
    {
        var store = new JsonFileStore<RuntimeSettings>(directory, "settings.json");
        Assert.False(await store.ExistsAsync(CancellationToken.None));
        await store.SaveAsync(new RuntimeSettings(), CancellationToken.None);
        Assert.True(await store.ExistsAsync(CancellationToken.None));
    }

    [Fact]
    public void RuntimeSettings_ToString_NeverRevealsTheApiKey()
    {
        var text = Configured.ToString();

        Assert.DoesNotContain("configured-key", text);
        Assert.Contains("LlmApiKey = ***", text);
        Assert.Contains("Mode = DRY_RUN", text);
        Assert.Contains("LlmApiKey = <none>", (Configured with { LlmApiKey = "" }).ToString());
    }

    [Fact]
    public void Describe_SummarisesWithoutTheKey()
    {
        var summary = JsonRuntimeSettingsProvider.Describe(Configured);

        Assert.Contains("mode DRY_RUN", summary);
        Assert.Contains("API key set", summary);
        Assert.DoesNotContain("configured-key", summary);
    }

    private sealed class MemorySecretStore : ISecretStore
    {
        private readonly Dictionary<string, string?> values = [];
        public Task<string?> GetAsync(string name, CancellationToken cancellationToken) => Task.FromResult(values.GetValueOrDefault(name));
        public Task SaveAsync(string name, string? value, CancellationToken cancellationToken) { values[name] = value; return Task.CompletedTask; }
    }
}
