using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ArvindJobHunter.Api.Tests;

/// <summary>The LinkedIn review through the API: text the user supplies in, scores and suggestions out, nothing sent to LinkedIn.</summary>
public sealed class ProfileReviewApiTests
{
    [Fact]
    public async Task AReviewOfPastedText_IsScoredAndStored_AndOnlyAStatementResting_OnVerifiedFactsCanBeAccepted()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        (await client.PutAsJsonAsync("/api/candidate-profile", new { name = "Asha Verma", currentRole = "Senior Backend Engineer", currentCompany = "Contoso" })).EnsureSuccessStatusCode();
        var csharp = await AddFactAsync(client, "C#", verify: true);
        var go = await AddFactAsync(client, "Go", verify: false);

        var created = await client.PostAsJsonAsync("/api/profile-reviews", new
        {
            headline = "Engineer",
            about = "I build services in C#.",
            skills = "C#, Docker",
            targetRoles = new[] { "Backend Engineer" }
        });

        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var review = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = review.GetProperty("id").GetGuid();
        Assert.Equal(("PASTED", 1), (review.GetProperty("origin").GetString(), review.GetProperty("rulesVersion").GetInt32()));
        Assert.Equal(["HEADLINE", "ABOUT", "EXPERIENCE", "SKILLS", "FEATURED"], review.GetProperty("scores").EnumerateArray().Select(s => s.GetProperty("section").GetString()!));
        var suggestions = review.GetProperty("suggestions").EnumerateArray().ToList();
        var headline = suggestions.Single(s => s.GetProperty("section").GetString() == "HEADLINE");
        Assert.Equal(("STATEMENT", "Senior Backend Engineer | C#", "Engineer"),
            (headline.GetProperty("kind").GetString(), headline.GetProperty("suggested").GetString(), headline.GetProperty("existing").GetString()));
        var support = Assert.Single(headline.GetProperty("supportingFacts").EnumerateArray());
        Assert.Equal((csharp, "C#", true), (support.GetProperty("id").GetGuid(), support.GetProperty("name").GetString(), support.GetProperty("stillVerified").GetBoolean()));
        Assert.DoesNotContain(suggestions.SelectMany(s => s.GetProperty("supportingFacts").EnumerateArray()), fact => fact.GetProperty("id").GetGuid() == go);
        var question = suggestions.First(s => s.GetProperty("kind").GetString() == "QUESTION").GetProperty("id").GetString();
        Assert.Equal(id, Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/profile-reviews")).EnumerateArray()).GetProperty("id").GetGuid());

        var headlineId = headline.GetProperty("id").GetString();
        var accepted = await client.PostAsJsonAsync($"/api/profile-reviews/{id}/suggestions/{headlineId}/decision", new { status = "ACCEPTED" });
        Assert.True(accepted.IsSuccessStatusCode, await accepted.Content.ReadAsStringAsync());
        Assert.Equal("ACCEPTED", (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("suggestions").EnumerateArray()
            .Single(s => s.GetProperty("id").GetString() == headlineId).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/profile-reviews/{id}/suggestions/{question}/decision", new { status = "ACCEPTED" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/profile-reviews/{id}/suggestions/{question}/decision", new { status = "MAYBE" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/profile-reviews/{id}/suggestions/r99/decision", new { status = "DISMISSED" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/profile-reviews/{Guid.NewGuid()}/suggestions/r1/decision", new { status = "DISMISSED" })).StatusCode);

        // Once the fact is withdrawn, the page is told so beside the suggestion, and the suggestion can no longer be accepted.
        (await client.PostAsync($"/api/candidate-profile/facts/{csharp}/invalidate", null)).EnsureSuccessStatusCode();
        var reread = await client.GetFromJsonAsync<JsonElement>($"/api/profile-reviews/{id}");
        var headlineNow = reread.GetProperty("suggestions").EnumerateArray().Single(s => s.GetProperty("id").GetString() == headlineId);
        Assert.False(Assert.Single(headlineNow.GetProperty("supportingFacts").EnumerateArray()).GetProperty("stillVerified").GetBoolean());
        (await client.PostAsJsonAsync($"/api/profile-reviews/{id}/suggestions/{headlineId}/decision", new { status = "PROPOSED" })).EnsureSuccessStatusCode();
        var refused = await client.PostAsJsonAsync($"/api/profile-reviews/{id}/suggestions/{headlineId}/decision", new { status = "ACCEPTED" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("no longer verified", await refused.Content.ReadAsStringAsync());

        var actions = (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray()
            .OrderBy(e => e.GetProperty("at").GetDateTimeOffset()).Select(e => e.GetProperty("action").GetString()!).ToList();
        Assert.Equal(["PROFILE_REVIEW_CREATED", "PROFILE_SUGGESTION_ACCEPTED", "PROFILE_SUGGESTION_REOPENED"],
            actions.Where(action => action.StartsWith("PROFILE_REVIEW") || action.StartsWith("PROFILE_SUGGESTION")));
        // The review verified nothing: the one verification is the test's own.
        Assert.Single(actions, action => action == "FACT_VERIFIED");

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/profile-reviews/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/profile-reviews/{id}")).StatusCode);
    }

    [Fact]
    public async Task LinkedInsExport_IsReadForTheUserToCheck_AndNothingIsStored()
    {
        using var factory = new ApiFactory();
        var client = await SignedInClientAsync(factory);
        var archive = Zip(
            ("Profile.csv", "First Name,Last Name,Birth Date,Headline,Summary,Websites\nAsha,Verma,1990-02-03,Senior Backend Engineer,I build services.,[PORTFOLIO:https://github.com/asha-verma]\n"),
            ("Skills.csv", "Name\nC#\nAzure\n"));

        var read = await UploadAsync(client, archive, "Basic_LinkedInDataExport_11-29-2026.zip");

        Assert.True(read.IsSuccessStatusCode, await read.Content.ReadAsStringAsync());
        var sections = await read.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Senior Backend Engineer", "I build services.", "C#\nAzure", "https://github.com/asha-verma"),
            (sections.GetProperty("headline").GetString(), sections.GetProperty("about").GetString(), sections.GetProperty("skills").GetString(), sections.GetProperty("featured").GetString()));
        Assert.Equal("Basic_LinkedInDataExport_11-29-2026.zip", sections.GetProperty("fileName").GetString());
        Assert.DoesNotContain("1990", sections.GetRawText());
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/profile-reviews")).EnumerateArray());
        Assert.False(File.Exists(Path.Combine(factory.DataDirectory, "profile-reviews.json")));

        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, archive, "export.txt")).StatusCode);
        var damaged = await UploadAsync(client, "not a zip"u8.ToArray(), "export.zip");
        Assert.Equal(HttpStatusCode.BadRequest, damaged.StatusCode);
        Assert.Contains("not a .zip archive", await damaged.Content.ReadAsStringAsync());

        // A review of what was read says where it came from.
        var review = await client.PostAsJsonAsync("/api/profile-reviews", new { headline = "Senior Backend Engineer", skills = "C#\nAzure", exportFileName = "Basic_LinkedInDataExport_11-29-2026.zip" });
        Assert.True(review.IsSuccessStatusCode, await review.Content.ReadAsStringAsync());
        var stored = await review.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("LINKEDIN_EXPORT", "Basic_LinkedInDataExport_11-29-2026.zip"), (stored.GetProperty("origin").GetString(), stored.GetProperty("originReference").GetString()));
    }

    [Fact]
    public async Task TheReview_NeedsASignedInUser_AndSomeText()
    {
        using var factory = new ApiFactory();
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/profile-reviews")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/profile-reviews", new { headline = "Engineer" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await UploadAsync(anonymous, Zip(("Skills.csv", "Name\nC#\n")), "export.zip")).StatusCode);

        var client = await SignedInClientAsync(factory);
        var empty = await client.PostAsJsonAsync("/api/profile-reviews", new { headline = " ", skills = "" });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Contains("Paste at least one section", await empty.Content.ReadAsStringAsync());
    }

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] archive, string fileName)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(archive);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(file, "file", fileName);
        return await client.PostAsync("/api/profile-reviews/linkedin-export", form);
    }

    private static async Task<Guid> AddFactAsync(HttpClient client, string name, bool verify)
    {
        var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name, value = name, sourceReference = "Test setup" });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        if (verify) (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
        return id;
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
}
