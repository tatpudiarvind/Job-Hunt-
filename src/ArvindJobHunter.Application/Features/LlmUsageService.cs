using System.Globalization;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>How a call to an AI provider ended.</summary>
public enum LlmCallOutcome
{
    /// <summary>Answered in the shape asked for.</summary>
    ANSWERED,
    /// <summary>Answered, but not in the shape asked for; nothing of the answer was used.</summary>
    UNUSABLE,
    /// <summary>No answer: an error, a refusal, a redirect, or no answer in time.</summary>
    FAILED
}

/// <summary>One call to an AI provider as its adapter saw it, with the attempts made again and the tokens the provider counted.</summary>
public sealed record LlmCall(string Provider, string Model, PromptId? Prompt, LlmCallOutcome Outcome, int Retries, int? PromptTokens, int? CompletionTokens);

/// <param name="Cost">From the price the user entered for the provider and model; null without one.</param>
public sealed record LlmUsageLine(string Provider, string Model, string Prompt, int Calls, int Answered, int Unusable, int Failed, int Retries,
    long PromptTokens, long CompletionTokens, decimal? Cost, string? Currency);

public sealed record LlmCost(string Currency, decimal Amount);

/// <param name="Costs">The cost of the lines with a price, by currency.</param>
/// <param name="UnpricedLines">The lines without a price, whose cost is not known.</param>
public sealed record LlmUsageMonth(string Month, int Calls, long PromptTokens, long CompletionTokens, IReadOnlyList<LlmCost> Costs, int UnpricedLines,
    IReadOnlyList<LlmUsageLine> Lines);

public sealed record LlmUsageReport(IReadOnlyList<LlmUsageMonth> Months, IReadOnlyList<LlmPrice> Prices);

/// <summary>
/// Counts the calls to the AI provider by month, provider, model and prompt, with the tokens the provider counted, in
/// llm-usage.json on this computer. A cost is worked out only from prices the user entered; the app has no price list.
/// Recording never fails a call: a record that cannot be written is logged and left out.
/// </summary>
public sealed class LlmUsageService(IRepository<LlmUsage> usage, IRuntimeSettingsProvider settings, ILogger<LlmUsageService> logger, TimeProvider? clock = null)
{
    /// <summary>The prompt of a call that named none.</summary>
    public const string UnnamedPrompt = "(not named)";

    public const decimal MaxPricePerMillion = 100_000m;
    public const int MaxCurrencyLength = 8;

    private readonly SemaphoreSlim gate = new(1, 1);
    private TimeProvider Time => clock ?? TimeProvider.System;

    public async Task RecordAsync(LlmCall call)
    {
        try
        {
            var now = Time.GetLocalNow();
            var month = now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var prompt = call.Prompt?.ToString() ?? UnnamedPrompt;
            var id = LlmUsage.KeyOf(month, call.Provider, call.Model, prompt);
            await gate.WaitAsync();
            try
            {
                // The record is written whatever became of the request that caused the call: the call was made.
                var current = await usage.GetAsync(id, CancellationToken.None) ?? new LlmUsage(id, month, call.Provider, call.Model, prompt, 0, 0, 0, 0, 0, 0, 0, now);
                await usage.UpsertAsync(current with
                {
                    Calls = current.Calls + 1,
                    Answered = current.Answered + (call.Outcome == LlmCallOutcome.ANSWERED ? 1 : 0),
                    Unusable = current.Unusable + (call.Outcome == LlmCallOutcome.UNUSABLE ? 1 : 0),
                    Failed = current.Failed + (call.Outcome == LlmCallOutcome.FAILED ? 1 : 0),
                    Retries = current.Retries + Math.Max(0, call.Retries),
                    PromptTokens = current.PromptTokens + Math.Max(0, call.PromptTokens ?? 0),
                    CompletionTokens = current.CompletionTokens + Math.Max(0, call.CompletionTokens ?? 0),
                    LastCallAt = now
                }, CancellationToken.None);
            }
            finally { gate.Release(); }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "A call to {Provider} ({Model}) for {Prompt} could not be counted in the AI usage", call.Provider, call.Model, call.Prompt?.ToString() ?? UnnamedPrompt);
        }
    }

    /// <summary>The usage by month, the latest first, with the cost of each line that has a price.</summary>
    public async Task<LlmUsageReport> ReportAsync(CancellationToken cancellationToken)
    {
        var prices = (await settings.GetAsync(cancellationToken)).LlmPrices ?? [];
        var months = (await usage.ListAsync(cancellationToken))
            .GroupBy(record => record.Month, StringComparer.Ordinal)
            .OrderByDescending(month => month.Key, StringComparer.Ordinal)
            .Select(month =>
            {
                var lines = month.Select(record =>
                {
                    var price = prices.FirstOrDefault(p => Same(p.Provider, record.Provider) && Same(p.Model, record.Model));
                    var cost = price is null ? (decimal?)null : Math.Round((record.PromptTokens * price.InputPerMillion + record.CompletionTokens * price.OutputPerMillion) / 1_000_000m, 4);
                    return new LlmUsageLine(record.Provider, record.Model, record.Prompt, record.Calls, record.Answered, record.Unusable, record.Failed, record.Retries,
                        record.PromptTokens, record.CompletionTokens, cost, price?.Currency);
                }).OrderByDescending(line => line.Calls).ThenBy(line => line.Prompt, StringComparer.Ordinal).ToList();
                var costs = lines.Where(line => line.Cost is not null).GroupBy(line => line.Currency!, StringComparer.OrdinalIgnoreCase)
                    .Select(group => new LlmCost(group.Key, group.Sum(line => line.Cost!.Value))).OrderBy(cost => cost.Currency, StringComparer.Ordinal).ToList();
                return new LlmUsageMonth(month.Key, lines.Sum(line => line.Calls), lines.Sum(line => line.PromptTokens), lines.Sum(line => line.CompletionTokens),
                    costs, lines.Count(line => line.Cost is null), lines);
            }).ToList();
        return new LlmUsageReport(months, prices);
    }

    /// <summary>Replaces the prices with these. One price for each provider and model.</summary>
    /// <exception cref="ArgumentException">A price names no provider or model, is negative or too large, has no currency, or is given twice.</exception>
    public async Task<LlmUsageReport> SavePricesAsync(IReadOnlyList<LlmPrice> prices, Guid userId, AuditService audit, CancellationToken cancellationToken)
    {
        var cleaned = new List<LlmPrice>();
        foreach (var price in prices ?? [])
        {
            var (provider, model, currency) = (price.Provider?.Trim() ?? "", price.Model?.Trim() ?? "", price.Currency?.Trim() ?? "");
            if (provider.Length == 0 || model.Length == 0) throw new ArgumentException("Each price names a provider and a model.", nameof(prices));
            if (price.InputPerMillion is < 0 or > MaxPricePerMillion || price.OutputPerMillion is < 0 or > MaxPricePerMillion)
                throw new ArgumentException($"A price per million tokens is from 0 to {MaxPricePerMillion.ToString(CultureInfo.InvariantCulture)}.", nameof(prices));
            if (currency.Length is 0 or > MaxCurrencyLength) throw new ArgumentException($"Each price has a currency of at most {MaxCurrencyLength} characters, such as USD.", nameof(prices));
            if (cleaned.Any(other => Same(other.Provider, provider) && Same(other.Model, model)))
                throw new ArgumentException($"{provider} {model} has two prices.", nameof(prices));
            cleaned.Add(new LlmPrice(provider, model, price.InputPerMillion, price.OutputPerMillion, currency));
        }

        var current = await settings.GetAsync(cancellationToken);
        await settings.SaveAsync(current with { LlmPrices = cleaned }, cancellationToken);
        logger.LogInformation("AI prices saved for {Count} model(s)", cleaned.Count);
        await audit.RecordAsync(userId, "LLM_PRICES_SAVED", "Settings", "llm-prices", "SUCCESS", $"{cleaned.Count} price(s)", cancellationToken);
        return await ReportAsync(cancellationToken);
    }

    private static bool Same(string? left, string? right) => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
