using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArvindJobHunter.Api.Tests;

/// <summary>The use of the AI provider, for the signed-in user only; prices are the user's, checked, and kept with the settings.</summary>
public sealed class LlmUsageApiTests
{
    [Fact]
    public async Task TheUsage_CountsNoAnswerOfTheOfflineProvider_AndAPriceIsCheckedAndKept()
    {
        using var factory = new ApiFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/llm-usage")).StatusCode);
        var client = await SignedInAsync(factory);
        var created = await client.PostAsJsonAsync("/api/jobs", new { title = "Backend Engineer", company = "Contoso GmbH", location = "Berlin, Germany", source = "MANUAL", description = "C# and Azure." });
        var jobId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();

        // The offline provider is no model and costs nothing: its answers are not counted.
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/llm-usage")).GetProperty("months").GetArrayLength());

        var refused = await client.PutAsJsonAsync("/api/llm-usage/prices", new { prices = new[] { new { provider = "OpenAI", model = "gpt-4o-mini", inputPerMillion = -1m, outputPerMillion = 1m, currency = "USD" } } });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("A price per million tokens is from 0 to 100000.", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("prices")[0].GetString());

        var saved = await client.PutAsJsonAsync("/api/llm-usage/prices", new { prices = new[] { new { provider = "OpenAI", model = "gpt-4o-mini", inputPerMillion = 0.15m, outputPerMillion = 0.6m, currency = "USD" } } });

        saved.EnsureSuccessStatusCode();
        var price = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/llm-usage")).GetProperty("prices").EnumerateArray());
        Assert.Equal(("OpenAI", "gpt-4o-mini", 0.15m, 0.6m, "USD"), (price.GetProperty("provider").GetString(), price.GetProperty("model").GetString(),
            price.GetProperty("inputPerMillion").GetDecimal(), price.GetProperty("outputPerMillion").GetDecimal(), price.GetProperty("currency").GetString()));
        Assert.Contains("0.15", await File.ReadAllTextAsync(Path.Combine(factory.DataDirectory, "settings.json")));
        var audit = await client.GetFromJsonAsync<JsonElement>("/api/audit-logs");
        Assert.Contains(audit.EnumerateArray(), entry => entry.GetProperty("action").GetString() == "LLM_PRICES_SAVED");
    }

    private static async Task<HttpClient> SignedInAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        (await client.PostAsJsonAsync("/api/auth/setup", credentials)).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        return client;
    }
}
