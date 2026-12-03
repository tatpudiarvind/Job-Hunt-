using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// A fact can be reworded, and a reworded fact is unverified: it is used nowhere until the user verifies the new
/// wording. Two facts that say the same can be merged, which never makes a fact verified either.
/// </summary>
public sealed class CandidateFactEditApiTests
{
    [Fact]
    public async Task RewordingAVerifiedFact_MakesItUnverified_AndTakesItOutOfMatching()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await AddVerifiedSkillAsync(client, "C#");
        Assert.Equal(["C#"], await MatchedSkillsOfANewJobAsync(client));

        // Only the value changes. The name stays "C#", so the skill would still match the job if the fact were still trusted.
        var edited = await client.PutAsJsonAsync($"/api/candidate-profile/facts/{id}", new { name = " C# ", value = "C#, in production since 2015" });

        Assert.True(edited.IsSuccessStatusCode, await edited.Content.ReadAsStringAsync());
        var fact = await edited.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("C#", "C#, in production since 2015"), (fact.GetProperty("name").GetString(), fact.GetProperty("value").GetString()));
        Assert.False(fact.GetProperty("isVerified").GetBoolean());
        Assert.Equal(JsonValueKind.Null, fact.GetProperty("verifiedAt").ValueKind);
        Assert.Equal(id, fact.GetProperty("id").GetGuid());

        var stored = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).EnumerateArray());
        Assert.Equal("C#, in production since 2015", stored.GetProperty("value").GetString());
        Assert.False(stored.GetProperty("isVerified").GetBoolean());
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("verifiedFacts").GetInt32());
        Assert.Empty(await MatchedSkillsOfANewJobAsync(client));

        var audit = (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray().Single(e => e.GetProperty("action").GetString() == "FACT_EDITED");
        Assert.Equal(id.ToString(), audit.GetProperty("targetId").GetString());
        Assert.Equal("SKILL:C# -> C#; verification withdrawn", audit.GetProperty("details").GetString());

        // Verifying is still a separate step. It applies to the new wording, and the skill is matched again.
        (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("verifiedFacts").GetInt32());
        Assert.Equal(["C#"], await MatchedSkillsOfANewJobAsync(client));
    }

    [Fact]
    public async Task SavingTheSameWording_ChangesNothing_AndTheFactStaysVerified()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await AddVerifiedSkillAsync(client, "C#");

        var saved = await client.PutAsJsonAsync($"/api/candidate-profile/facts/{id}", new { name = "C#", value = "C#" });

        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        Assert.True((await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isVerified").GetBoolean());
        Assert.DoesNotContain((await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray(), e => e.GetProperty("action").GetString() == "FACT_EDITED");
    }

    [Fact]
    public async Task AnEdit_NeedsANameAndAValueOfReasonableLength_AnExistingFact_AndASignedInUser()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await AddVerifiedSkillAsync(client, "C#");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/candidate-profile/facts/{id}", new { name = " ", value = "C#" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/candidate-profile/facts/{id}", new { name = "C#", value = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/candidate-profile/facts/{id}", new { name = "C#", value = new string('x', 1001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/candidate-profile/facts/{Guid.NewGuid()}", new { name = "C#", value = "C#" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PutAsJsonAsync($"/api/candidate-profile/facts/{id}", new { name = "Go", value = "Go" })).StatusCode);

        // None of the refused requests changed the fact.
        var stored = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).EnumerateArray());
        Assert.Equal(("C#", "C#", true), (stored.GetProperty("name").GetString(), stored.GetProperty("value").GetString(), stored.GetProperty("isVerified").GetBoolean()));
    }

    [Fact]
    public async Task MergingTwoFacts_KeepsTheChosenOne_InItsOwnWordingAndVerification_AndNoMoreSimilarFactsAreListed()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        var kept = await AddSkillAsync(client, "REST APIs");
        var other = await AddVerifiedSkillAsync(client, "REST API");
        await AddSkillAsync(client, "Azure");
        await AddSkillAsync(client, "Azure DevOps");

        var pair = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts/similar")).EnumerateArray());
        Assert.Equal(new[] { kept, other }.Order(), new[] { pair.GetProperty("firstId").GetGuid(), pair.GetProperty("secondId").GetGuid() }.Order());

        var merged = await client.PostAsJsonAsync($"/api/candidate-profile/facts/{kept}/merge", new { mergeFactId = other });

        Assert.True(merged.IsSuccessStatusCode, await merged.Content.ReadAsStringAsync());
        var fact = await merged.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((kept, "REST APIs", false), (fact.GetProperty("id").GetGuid(), fact.GetProperty("name").GetString(), fact.GetProperty("isVerified").GetBoolean()));
        var names = (await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).EnumerateArray().Select(f => f.GetProperty("name").GetString()!).Order();
        Assert.Equal(["Azure", "Azure DevOps", "REST APIs"], names);
        // The verified fact was removed and the one kept was never verified: nothing is used until the user verifies it.
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("verifiedFacts").GetInt32());
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts/similar")).EnumerateArray());
        var audit = (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray().Single(e => e.GetProperty("action").GetString() == "FACT_MERGED");
        Assert.Equal(kept.ToString(), audit.GetProperty("targetId").GetString());
        Assert.Equal("SKILL:REST API; verified; typed in; source: Test setup -> merged into SKILL:REST APIs, which stays unverified; 0 source(s) added",
            audit.GetProperty("details").GetString());
    }

    [Fact]
    public async Task AMerge_NeedsTwoFactsOfOneTypeThatExist_AndASignedInUser()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        var skill = await AddVerifiedSkillAsync(client, "Azure");
        var certification = await AddSkillAsync(client, "Azure", "CERTIFICATION");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/candidate-profile/facts/{skill}/merge", new { mergeFactId = skill })).StatusCode);
        var otherType = await client.PostAsJsonAsync($"/api/candidate-profile/facts/{skill}/merge", new { mergeFactId = certification });
        Assert.Equal(HttpStatusCode.BadRequest, otherType.StatusCode);
        Assert.Contains("Only facts of one type can be merged", await otherType.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/candidate-profile/facts/{skill}/merge", new { mergeFactId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/candidate-profile/facts/{Guid.NewGuid()}/merge", new { mergeFactId = skill })).StatusCode);
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"/api/candidate-profile/facts/{skill}/merge", new { mergeFactId = certification })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/candidate-profile/facts/similar")).StatusCode);

        Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).GetArrayLength());
        Assert.DoesNotContain((await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray(), e => e.GetProperty("action").GetString() == "FACT_MERGED");
    }

    private static async Task<Guid> AddSkillAsync(HttpClient client, string name, string factType = "SKILL")
    {
        var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType, name, value = name, sourceReference = "Test setup" });
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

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

    private static async Task<Guid> AddVerifiedSkillAsync(HttpClient client, string name)
    {
        var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name, value = name, sourceReference = "Test setup" });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<List<string>> MatchedSkillsOfANewJobAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/jobs", new { title = "Backend Engineer", company = "Contoso GmbH", location = "Berlin, Germany", source = "MANUAL", description = "We need C# experience." });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var jobId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var analyzed = await client.PostAsync($"/api/jobs/{jobId}/analyze", null);
        Assert.True(analyzed.IsSuccessStatusCode, await analyzed.Content.ReadAsStringAsync());
        return (await analyzed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("job").GetProperty("match").GetProperty("matchedSkills").EnumerateArray().Select(s => s.GetString()!).ToList();
    }
}
