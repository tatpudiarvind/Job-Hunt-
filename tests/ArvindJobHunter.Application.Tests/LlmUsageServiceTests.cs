using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>The calls to the AI provider add up by month, model and prompt; a cost comes only from a price the user entered.</summary>
public sealed class LlmUsageServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly ResumeImportTestKit.MutableClock clock = new() { UtcNow = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero) };
    private readonly ResumeImportTestKit.InMemoryRepository<LlmUsage> usage = new(u => u.Id);
    private readonly SavingSettings settings = new();
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();

    private LlmUsageService Service() => new(usage, settings, NullLogger<LlmUsageService>.Instance, clock);
    private AuditService Audit => new(auditStore, NullLogger<AuditService>.Instance);

    private static LlmCall Call(LlmCallOutcome outcome, PromptId? prompt = null, int retries = 0, int? input = 1000, int? output = 200, string model = "gpt-4o-mini") =>
        new("OpenAI", model, prompt ?? PromptCatalog.JobAnalysis, outcome, retries, input, output);

    [Fact]
    public async Task TheCalls_AddUp_ByMonthModelAndPrompt_WithHowEachEnded_TheAttemptsMadeAgain_AndTheTokens()
    {
        var service = Service();
        await service.RecordAsync(Call(LlmCallOutcome.ANSWERED, retries: 1));
        await service.RecordAsync(Call(LlmCallOutcome.UNUSABLE));
        await service.RecordAsync(Call(LlmCallOutcome.FAILED, retries: 2, input: null, output: null));
        await service.RecordAsync(Call(LlmCallOutcome.ANSWERED, PromptCatalog.CoverLetter));
        clock.UtcNow = clock.UtcNow.AddDays(20);
        await service.RecordAsync(Call(LlmCallOutcome.ANSWERED));
        await service.RecordAsync(new LlmCall("OpenAI", "gpt-4o-mini", null, LlmCallOutcome.ANSWERED, 0, 10, 5));

        var report = await service.ReportAsync(None);

        Assert.Equal(["2026-12", "2026-11"], report.Months.Select(month => month.Month));
        var november = report.Months[1];
        Assert.Equal((4, 3000L, 600L), (november.Calls, november.PromptTokens, november.CompletionTokens));
        var analysis = november.Lines[0];
        Assert.Equal(("job-analysis@1", 3, 1, 1, 1, 3, 2000L, 400L), (analysis.Prompt, analysis.Calls, analysis.Answered, analysis.Unusable, analysis.Failed, analysis.Retries,
            analysis.PromptTokens, analysis.CompletionTokens));
        // Of two lines with as many calls, the one whose prompt comes first.
        Assert.Equal([LlmUsageService.UnnamedPrompt, "job-analysis@1"], report.Months[0].Lines.Select(line => line.Prompt));
    }

    [Fact]
    public async Task ACost_IsWorkedOutOnlyFromAPriceTheUserEntered_ByCurrency_AndTheLinesWithoutOneAreCounted()
    {
        var service = Service();
        await service.RecordAsync(Call(LlmCallOutcome.ANSWERED, input: 2_000_000, output: 500_000));
        await service.RecordAsync(Call(LlmCallOutcome.ANSWERED, model: "local-model"));
        Assert.Null((await service.ReportAsync(None)).Months[0].Lines[0].Cost);

        var report = await service.SavePricesAsync([new LlmPrice(" openai ", "GPT-4o-mini", 0.15m, 0.60m, "USD")], Guid.NewGuid(), Audit, None);

        var month = Assert.Single(report.Months);
        var priced = month.Lines.Single(line => line.Model == "gpt-4o-mini");
        Assert.Equal((0.6m, "USD"), (priced.Cost, priced.Currency));
        Assert.Null(month.Lines.Single(line => line.Model == "local-model").Cost);
        Assert.Equal([new LlmCost("USD", 0.6m)], month.Costs);
        Assert.Equal(1, month.UnpricedLines);
        Assert.Equal([new LlmPrice("openai", "GPT-4o-mini", 0.15m, 0.60m, "USD")], settings.Saved!.LlmPrices);
        Assert.Contains(auditStore.Events, e => e.Action == "LLM_PRICES_SAVED" && e.Details == "1 price(s)");
    }

    [Theory]
    [InlineData("", "gpt-4o-mini", 1, 1, "USD", "Each price names a provider and a model.")]
    [InlineData("OpenAI", "gpt-4o-mini", -1, 1, "USD", "A price per million tokens is from 0 to 100000.")]
    [InlineData("OpenAI", "gpt-4o-mini", 1, 100001, "USD", "A price per million tokens is from 0 to 100000.")]
    [InlineData("OpenAI", "gpt-4o-mini", 1, 1, " ", "Each price has a currency of at most 8 characters, such as USD.")]
    public async Task APriceThatCannotBeUsed_IsRefusedWithTheReason_AndNothingIsSaved(string provider, string model, int input, int output, string currency, string reason)
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Service().SavePricesAsync([new LlmPrice(provider, model, input, output, currency)], Guid.NewGuid(), Audit, None));

        Assert.StartsWith(reason, error.Message);
        Assert.Null(settings.Saved);
    }

    [Fact]
    public async Task TwoPricesForOneModel_AreRefused()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Service().SavePricesAsync(
            [new LlmPrice("OpenAI", "gpt-4o-mini", 1, 1, "USD"), new LlmPrice("openai", "GPT-4O-MINI", 2, 2, "EUR")], Guid.NewGuid(), Audit, None));

        Assert.StartsWith("openai GPT-4O-MINI has two prices.", error.Message);
    }

    [Fact]
    public async Task ACallThatCannotBeCounted_IsLeftOut_AndTheCallGoesOn()
    {
        var service = new LlmUsageService(new FailingRepository(), settings, NullLogger<LlmUsageService>.Instance, clock);

        await service.RecordAsync(Call(LlmCallOutcome.ANSWERED));
    }

    [Fact]
    public void TheKeyOfAMonthModelAndPrompt_IsTheSameOnEveryComputer_InAnyCase()
    {
        Assert.Equal(LlmUsage.KeyOf("2026-11", "OpenAI", "gpt-4o-mini", "job-analysis@1"), LlmUsage.KeyOf("2026-11", "openai", "GPT-4o-mini", "job-analysis@1"));
        Assert.NotEqual(LlmUsage.KeyOf("2026-11", "OpenAI", "gpt-4o-mini", "job-analysis@1"), LlmUsage.KeyOf("2026-12", "OpenAI", "gpt-4o-mini", "job-analysis@1"));
    }

    private sealed class SavingSettings : IRuntimeSettingsProvider
    {
        public RuntimeSettings? Saved { get; private set; }
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Saved ?? new RuntimeSettings());
        public Task SaveAsync(RuntimeSettings settings, CancellationToken cancellationToken) { Saved = settings; return Task.CompletedTask; }
    }

    private sealed class FailingRepository : IRepository<LlmUsage>
    {
        public Task<IReadOnlyList<LlmUsage>> ListAsync(CancellationToken cancellationToken) => throw new IOException("The disk is full.");
        public Task<LlmUsage?> GetAsync(Guid id, CancellationToken cancellationToken) => throw new IOException("The disk is full.");
        public Task UpsertAsync(LlmUsage item, CancellationToken cancellationToken) => throw new IOException("The disk is full.");
        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new IOException("The disk is full.");
    }
}
