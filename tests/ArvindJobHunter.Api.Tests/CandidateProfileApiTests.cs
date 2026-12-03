using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArvindJobHunter.Api.Tests;

/// <summary>Each change of the profile is kept in its history and in the audit trail, with the values before and after.</summary>
public sealed class CandidateProfileApiTests
{
    [Fact]
    public async Task SavingTheProfile_RecordsARevisionWithTheValuesBeforeAndAfter_AndSavingTheSameValuesRecordsNothing()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);

        (await client.PutAsJsonAsync("/api/candidate-profile", new { name = "Jordan Avery", currentRole = "Backend Engineer", currentCompany = (string?)null })).EnsureSuccessStatusCode();
        var saved = await client.PutAsJsonAsync("/api/candidate-profile", new { name = "Jordan Avery", currentRole = "Senior Backend Engineer", currentCompany = "Contoso" });

        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var profile = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, profile.GetProperty("revision").GetInt32());
        Assert.Equal(JsonValueKind.String, profile.GetProperty("createdAt").ValueKind);
        var latest = profile.GetProperty("history").EnumerateArray().Where(change => change.GetProperty("revision").GetInt32() == 2).ToList();
        Assert.Equal([("CURRENT_ROLE", "Backend Engineer", "Senior Backend Engineer", "MANUAL"), ("CURRENT_COMPANY", null, "Contoso", "MANUAL")],
            latest.Select(change => (change.GetProperty("field").GetString()!, change.GetProperty("from").GetString(), change.GetProperty("to").GetString()!, change.GetProperty("source").GetString()!)));

        var updates = await ProfileUpdatesAsync(client);
        Assert.Equal(2, updates.Count);
        Assert.Equal("CURRENT_ROLE: \"Backend Engineer\" -> \"Senior Backend Engineer\"; CURRENT_COMPANY: (none) -> \"Contoso\"", updates[^1]);

        (await client.PutAsJsonAsync("/api/candidate-profile", new { name = "Jordan Avery", currentRole = "Senior Backend Engineer", currentCompany = "Contoso" })).EnsureSuccessStatusCode();
        Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile")).GetProperty("revision").GetInt32());
        Assert.Equal(2, (await ProfileUpdatesAsync(client)).Count);
    }

    private static async Task<List<string>> ProfileUpdatesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray()
            .Where(e => e.GetProperty("action").GetString() == "PROFILE_UPDATED")
            .OrderBy(e => e.GetProperty("at").GetDateTimeOffset())
            .Select(e => e.GetProperty("details").GetString()!)
            .ToList();

    private static async Task<HttpClient> SignedInClientAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        (await client.PostAsJsonAsync("/api/auth/setup", credentials)).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        return client;
    }
}