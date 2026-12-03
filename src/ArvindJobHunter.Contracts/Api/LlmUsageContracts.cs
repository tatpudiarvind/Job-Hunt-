namespace ArvindJobHunter.Contracts.Api;

/// <summary>What the user pays a provider for a model, per million tokens sent (input) and received (output).</summary>
public sealed record LlmPriceRequest(string? Provider, string? Model, decimal InputPerMillion, decimal OutputPerMillion, string? Currency);

/// <summary>The prices to keep; they replace the ones saved before.</summary>
public sealed record LlmPricesRequest(IReadOnlyList<LlmPriceRequest>? Prices);
