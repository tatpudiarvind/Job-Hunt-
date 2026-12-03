using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;

namespace ArvindJobHunter.Api.Endpoints;

public static class LlmUsageEndpoints
{
    public static IEndpointRouteBuilder MapLlmUsageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/llm-usage").WithTags("AI usage").RequireAuthorization();

        // The calls to the AI provider by month, model and prompt, with the tokens the provider counted. A cost only
        // where the user entered a price.
        group.MapGet("", (LlmUsageService usage, CancellationToken ct) => usage.ReportAsync(ct));

        group.MapPut("/prices", async Task<IResult> (LlmPricesRequest request, ClaimsPrincipal user, LlmUsageService usage, AuditService audit, CancellationToken ct) =>
        {
            var prices = (request.Prices ?? []).Select(price => new LlmPrice(price.Provider ?? "", price.Model ?? "", price.InputPerMillion, price.OutputPerMillion, price.Currency ?? "")).ToList();
            try
            {
                return Results.Ok(await usage.SavePricesAsync(prices, user.UserId(), audit, ct));
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["prices"] = [ex.Message.Split(" (Parameter")[0]] });
            }
        });

        return endpoints;
    }
}
