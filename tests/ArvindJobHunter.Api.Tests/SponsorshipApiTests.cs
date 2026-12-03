using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// Phase 2, step 2.1, through the running API: the Jobs list returns every job with what it says about sponsorship,
/// the user can replace that status, and discovery follows the user's sponsorship setting.
/// </summary>
public sealed class SponsorshipApiTests
{
    [Fact]
    public async Task AJobAddedByHand_IsListed_WhateverItSaysAboutSponsorship()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);

        var silent = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working in Berlin.");
        var refusing = await CreateJobAsync(client, "Platform Engineer", "Refuses Ltd", "Kubernetes and Terraform. We do not provide visa sponsorship.");
        var abroad = await CreateJobAsync(client, "Engineer", "Elsewhere Inc", "Go and PostgreSQL. Visa sponsorship is available.", "Austin, United States");

        var listed = await ListAsync(client, "/api/jobs");
        var withAll = await ListAsync(client, "/api/jobs?all=true");

        // Before Phase 2 this list showed a job only when it was in a target country and had a sponsorship keyword,
        // so the first two jobs would not have been in it, and neither would the third.
        Assert.Equal(3, listed.Count);
        Assert.Equal(listed.Select(Id).Order(), withAll.Select(Id).Order());
        Assert.Equal("NOT_MENTIONED", Sponsorship(listed, silent).GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, Sponsorship(listed, silent).GetProperty("snippet").ValueKind);
        Assert.Equal("EXPLICITLY_NOT_AVAILABLE", Sponsorship(listed, refusing).GetProperty("status").GetString());
        Assert.Equal("We do not provide visa sponsorship.", Sponsorship(listed, refusing).GetProperty("snippet").GetString());
        Assert.Equal("EXPLICITLY_AVAILABLE", Sponsorship(listed, abroad).GetProperty("status").GetString());
        Assert.Equal("https://careers.example.com/elsewhere-inc", Sponsorship(listed, abroad).GetProperty("sourceUrl").GetString());
        Assert.All(listed, job => Assert.True(job.GetProperty("sponsorship").GetProperty("classifierVersion").GetInt32() >= 1));
    }

    [Fact]
    public async Task AStatusTheUserChose_IsKeptThroughAnAnalysis_Audited_AndCanBeTakenBack()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working in Berlin.");

        var corrected = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "explicitly_available", note = "The recruiter confirmed it by email." });
        corrected.EnsureSuccessStatusCode();
        var afterCorrection = (await corrected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sponsorship");
        (await client.PostAsync($"/api/jobs/{id}/analyze", null)).EnsureSuccessStatusCode();
        var afterAnalysis = (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}")).GetProperty("sponsorship");

        Assert.Equal("EXPLICITLY_AVAILABLE", afterCorrection.GetProperty("status").GetString());
        Assert.Equal("NOT_MENTIONED", afterCorrection.GetProperty("correction").GetProperty("readFromPosting").GetString());
        Assert.Equal("The recruiter confirmed it by email.", afterCorrection.GetProperty("correction").GetProperty("note").GetString());
        Assert.Equal("EXPLICITLY_AVAILABLE", afterAnalysis.GetProperty("status").GetString());
        Assert.Equal("NOT_MENTIONED", afterAnalysis.GetProperty("correction").GetProperty("readFromPosting").GetString());

        var audit = await ListAsync(client, "/api/audit-logs");
        var entry = Assert.Single(audit, e => e.GetProperty("action").GetString() == "SPONSORSHIP_CORRECTED");
        Assert.Equal(id.ToString(), entry.GetProperty("targetId").GetString());
        Assert.Equal("NOT_MENTIONED -> EXPLICITLY_AVAILABLE; the posting reads NOT_MENTIONED; note recorded", entry.GetProperty("details").GetString());

        // Without a status, the posting's own words count again.
        var takenBack = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { });
        takenBack.EnsureSuccessStatusCode();
        var afterTakingBack = (await takenBack.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sponsorship");
        Assert.Equal("NOT_MENTIONED", afterTakingBack.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, afterTakingBack.GetProperty("correction").ValueKind);
        var removed = Assert.Single(await ListAsync(client, "/api/audit-logs"), e => e.GetProperty("action").GetString() == "SPONSORSHIP_CORRECTION_REMOVED");
        Assert.Equal("EXPLICITLY_AVAILABLE -> NOT_MENTIONED, as the posting reads", removed.GetProperty("details").GetString());
    }

    [Theory]
    [InlineData("SPONSORED")]
    [InlineData("MENTIONED")]
    [InlineData("EXCLUDED")]
    [InlineData("3")]
    public async Task AStatusThatCannotBeChosen_IsRefused_WithTheNamesThatCan(string status)
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure.");

        var response = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var reason = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("status")[0].GetString();
        Assert.Contains($"Unknown status '{status}'", reason);
        Assert.Contains("EXPLICITLY_AVAILABLE, POSSIBLE_OR_CONSIDERED, EXPLICITLY_NOT_AVAILABLE, NOT_MENTIONED or UNKNOWN", reason);
        Assert.Equal("NOT_MENTIONED", (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}")).GetProperty("sponsorship").GetProperty("status").GetString());
        Assert.DoesNotContain(await ListAsync(client, "/api/audit-logs"), e => e.GetProperty("action").GetString() == "SPONSORSHIP_CORRECTED");
    }

    [Fact]
    public async Task ANoteThatIsTooLong_AndAJobThatDoesNotExist_AreRefused()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure.");

        var tooLong = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "UNKNOWN", note = new string('x', 301) });
        var missing = await client.PutAsJsonAsync($"/api/jobs/{Guid.NewGuid()}/sponsorship", new { status = "UNKNOWN" });
        var anonymous = await factory.CreateClient().PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "UNKNOWN" });

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Contains("at most 300 characters", (await tooLong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("note")[0].GetString());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AStatusThatIsEmpty_IsRefused_AndDoesNotTakeBackWhatTheUserChose(string status)
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure.");
        (await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "POSSIBLE_OR_CONSIDERED" })).EnsureSuccessStatusCode();

        // Only a request without a status goes back to the posting. A page that sends an empty one has a mistake in it.
        var response = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Unknown status", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("status")[0].GetString());
        var kept = (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}")).GetProperty("sponsorship");
        Assert.Equal("POSSIBLE_OR_CONSIDERED", kept.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Object, kept.GetProperty("correction").ValueKind);
        Assert.DoesNotContain(await ListAsync(client, "/api/audit-logs"), e => e.GetProperty("action").GetString() == "SPONSORSHIP_CORRECTION_REMOVED");
    }

    [Fact]
    public async Task ANoteWithoutAStatus_IsRefused_BecauseItWouldBeDropped()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure.");
        (await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "POSSIBLE_OR_CONSIDERED", note = "From their careers page." })).EnsureSuccessStatusCode();

        var response = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { note = "The recruiter confirmed it." });
        // A note of blanks is no note.
        var blank = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "POSSIBLE_OR_CONSIDERED", note = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("A note belongs to a status of your own. Send a status with it, or leave the note out.",
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("note")[0].GetString());
        Assert.Equal(HttpStatusCode.OK, blank.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await blank.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sponsorship").GetProperty("correction").GetProperty("note").ValueKind);
    }

    [Fact]
    public async Task GoingBackToThePosting_WhenNothingWasChosen_ChangesNothing_AndIsNotRecorded()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Offers GmbH", "C# and Azure. Visa sponsorship is available.");
        var before = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");

        var response = await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { });

        response.EnsureSuccessStatusCode();
        var after = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("EXPLICITLY_AVAILABLE", after.GetProperty("sponsorship").GetProperty("status").GetString());
        // Not saved again: the time of the last change is the time it was created.
        Assert.Equal(before.GetProperty("updatedAt").GetString(), after.GetProperty("updatedAt").GetString());
        Assert.Equal(before.GetProperty("sponsorship").GetProperty("checkedAt").GetString(), after.GetProperty("sponsorship").GetProperty("checkedAt").GetString());
        Assert.DoesNotContain(await ListAsync(client, "/api/audit-logs"), e => e.GetProperty("action").GetString()!.StartsWith("SPONSORSHIP_"));
    }

    [Fact]
    public async Task WhatTheUserSavesWhileAJobIsBeingAnalysed_IsKept_BesideTheAnalysis()
    {
        var model = new InterruptedModel();
        using var factory = new SponsorshipApiFactory(model);
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.", "Somewhere pleasant");
        // The model is still answering when the user sets a status of their own, records a contact and sets the country.
        model.Meanwhile = async () =>
        {
            (await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "EXPLICITLY_AVAILABLE", note = "The recruiter confirmed it by email." })).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync($"/api/jobs/{id}/recruiter-contact", new { status = "USER_PROVIDED", name = "Sam Reed", email = "sam.reed@example.com", source = "The company's careers page" })).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync($"/api/jobs/{id}/country", new { countryCode = "NL" })).EnsureSuccessStatusCode();
        };

        var analysed = await client.PostAsync($"/api/jobs/{id}/analyze", null);

        Assert.True(analysed.IsSuccessStatusCode, await analysed.Content.ReadAsStringAsync());
        Assert.True(model.Interrupted);
        // The analysis began with the job as it was before. Written back as it was read, it would undo all three.
        var returned = (await analysed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("job");
        var stored = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");
        foreach (var job in new[] { returned, stored })
        {
            Assert.Equal("EXPLICITLY_AVAILABLE", job.GetProperty("sponsorship").GetProperty("status").GetString());
            Assert.Equal("The recruiter confirmed it by email.", job.GetProperty("sponsorship").GetProperty("correction").GetProperty("note").GetString());
            Assert.Equal("sam.reed@example.com", job.GetProperty("recruiter").GetProperty("email").GetString());
            Assert.Equal("NL", job.GetProperty("countryCode").GetString());
            Assert.Equal(["C#"], job.GetProperty("analysis").GetProperty("requiredSkills").EnumerateArray().Select(skill => skill.GetString()));
            Assert.Equal(JsonValueKind.Object, job.GetProperty("match").ValueKind);
            // Step 2.4: the fit is worked out from the job as it is stored when the analysis has come back, so the
            // status the user set meanwhile is the one that counts in it.
            var sponsorship = Assert.Single(job.GetProperty("match").GetProperty("fit").GetProperty("components").EnumerateArray(), part => part.GetProperty("key").GetString() == "SPONSORSHIP");
            Assert.Equal(10, sponsorship.GetProperty("points").GetInt32());
            Assert.Equal("By your own status, visa sponsorship is available.", sponsorship.GetProperty("detail").GetString());
        }
    }

    [Fact]
    public async Task AJobDismissedWhileItIsBeingAnalysed_StaysDismissed_AndAJobAnalysedOnPurposeIsNot()
    {
        var model = new InterruptedModel();
        using var factory = new SponsorshipApiFactory(model);
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.");
        model.Meanwhile = async () => (await client.PostAsync($"/api/jobs/{id}/dismiss", null)).EnsureSuccessStatusCode();

        var analysed = await client.PostAsync($"/api/jobs/{id}/analyze", null);

        Assert.True(analysed.IsSuccessStatusCode, await analysed.Content.ReadAsStringAsync());
        var stored = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");
        Assert.Equal("DISMISSED", stored.GetProperty("status").GetString());
        // What was found out about it is kept all the same.
        Assert.Equal(JsonValueKind.Object, stored.GetProperty("analysis").ValueKind);

        // Analysing a dismissed job is the user's way of taking it up again, as before.
        (await client.PostAsync($"/api/jobs/{id}/analyze", null)).EnsureSuccessStatusCode();
        Assert.NotEqual("DISMISSED", (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task AJobDeletedWhileItIsBeingAnalysed_IsNotBroughtBack()
    {
        var model = new InterruptedModel();
        using var factory = new SponsorshipApiFactory(model);
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.");
        model.Meanwhile = async () => (await client.DeleteAsync($"/api/jobs/{id}")).EnsureSuccessStatusCode();

        var analysed = await client.PostAsync($"/api/jobs/{id}/analyze", null);

        Assert.Equal(HttpStatusCode.NotFound, analysed.StatusCode);
        var problem = await analysed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Job not found", problem.GetProperty("title").GetString());
        Assert.Equal("The job was deleted while this run was working on it, so nothing more was saved for it.", problem.GetProperty("detail").GetString());
        Assert.Empty(await ListAsync(client, "/api/jobs?all=true"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{id}")).StatusCode);
        Assert.DoesNotContain(await ListAsync(client, "/api/applications"), application => application.GetProperty("jobId").GetGuid() == id);
        // The run is on record as one that failed, with the reason.
        var run = Assert.Single(await ListAsync(client, "/api/agent-runs"));
        Assert.Equal(problem.GetProperty("runId").GetGuid(), run.GetProperty("id").GetGuid());
        Assert.Equal("FAILED", run.GetProperty("status").GetString());
        Assert.Contains("deleted while this run was working on it", run.GetProperty("error").GetString());
    }

    [Fact]
    public async Task AJobDeletedWhileItsScoreIsBeingWorkedOut_IsNotBroughtBack()
    {
        // No model is asked for a score. The job is deleted after it was read for the score and before the score is
        // written onto it: while the search preferences are read.
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.");
        (await client.PostAsync($"/api/jobs/{id}/analyze", null)).EnsureSuccessStatusCode();
        factory.WhenPreferencesAreRead = async () => (await client.DeleteAsync($"/api/jobs/{id}")).EnsureSuccessStatusCode();

        var scored = await client.PostAsync($"/api/jobs/{id}/score", null);

        Assert.Null(factory.WhenPreferencesAreRead);
        Assert.Equal(HttpStatusCode.NotFound, scored.StatusCode);
        Assert.Equal("The job was deleted while this run was working on it, so nothing more was saved for it.", (await scored.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
        Assert.Empty(await ListAsync(client, "/api/jobs?all=true"));
    }

    [Fact]
    public async Task AJobDeletedWhileItsApplicationIsBeingPrepared_GetsNoApplicationAndNoLetter()
    {
        // Second review, issue 9: the job was looked for only where the analysis is written. Deleted during the later
        // answers of the model, it still got a cover letter and an application made anew, which the Applications page
        // then showed with nothing behind it.
        var model = new InterruptedModel { During = "CoverLetter" };
        using var factory = new SponsorshipApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, "C#");
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.");
        model.Meanwhile = async () => (await client.DeleteAsync($"/api/jobs/{id}")).EnsureSuccessStatusCode();

        var prepared = await client.PostAsync($"/api/jobs/{id}/prepare", null);

        Assert.True(model.Interrupted);
        Assert.Equal(HttpStatusCode.NotFound, prepared.StatusCode);
        var problem = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Job not found", problem.GetProperty("title").GetString());
        Assert.Equal("The job was deleted while this run was working on it, so nothing more was saved for it.", problem.GetProperty("detail").GetString());
        Assert.Empty(await ListAsync(client, "/api/jobs?all=true"));
        Assert.DoesNotContain(await ListAsync(client, "/api/applications"), application => application.GetProperty("jobId").GetGuid() == id);
        Assert.DoesNotContain(await ListAsync(client, "/api/emails"), email => email.GetProperty("jobId").GetGuid() == id);
        Assert.DoesNotContain(await ListAsync(client, "/api/approvals"), approval => approval.ToString().Contains(id.ToString(), StringComparison.OrdinalIgnoreCase));
        var run = (await ListAsync(client, "/api/agent-runs")).Single(run => run.GetProperty("id").GetGuid() == problem.GetProperty("runId").GetGuid());
        Assert.Equal("FAILED", run.GetProperty("status").GetString());
    }

    [Fact]
    public async Task AJobDeletedWhileARecruiterEmailIsBeingWritten_GetsNoDraft()
    {
        var model = new InterruptedModel { During = "RecruiterEmail" };
        using var factory = new SponsorshipApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, "C#");
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.");
        model.Meanwhile = async () => (await client.DeleteAsync($"/api/jobs/{id}")).EnsureSuccessStatusCode();

        var drafted = await client.PostAsJsonAsync($"/api/jobs/{id}/recruiter-email", new { recipient = "recruiter@silent.example" });

        Assert.True(model.Interrupted);
        Assert.Equal(HttpStatusCode.NotFound, drafted.StatusCode);
        Assert.Equal("Job not found", (await drafted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.DoesNotContain(await ListAsync(client, "/api/emails"), email => email.GetProperty("jobId").GetGuid() == id);
        Assert.DoesNotContain(await ListAsync(client, "/api/applications"), application => application.GetProperty("jobId").GetGuid() == id);
    }

    [Fact]
    public async Task AJobThatStays_IsPreparedAsBefore_WithItsLetterAndItsApplication()
    {
        // The same run, with nothing happening to the job meanwhile: the checks stand in nobody's way.
        var model = new InterruptedModel { During = "CoverLetter" };
        using var factory = new SponsorshipApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, "C#");
        var id = await CreateJobAsync(client, "Backend Engineer", "Silent GmbH", "C# and Azure. Hybrid working.");

        var prepared = await client.PostAsync($"/api/jobs/{id}/prepare", null);

        Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
        Assert.Contains(await ListAsync(client, "/api/emails"), email => email.GetProperty("jobId").GetGuid() == id && email.GetProperty("kind").GetString() == "COVER_LETTER");
        Assert.Contains(await ListAsync(client, "/api/applications"), application => application.GetProperty("jobId").GetGuid() == id);
    }

    [Fact]
    public async Task Discovery_FollowsTheSponsorshipSetting_AndSaysWhatItLeftOut()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, "C#", ".NET", "Azure");

        // A new install: relaxed. Everything except the posting that refuses.
        var settings = await client.GetFromJsonAsync<JsonElement>("/api/settings/job-search-preferences");
        var relaxed = await DiscoverAsync(client);
        Assert.Equal("RELAXED", settings.GetProperty("sponsorshipMode").GetString());
        Assert.Equal("RELAXED", relaxed.GetProperty("sponsorshipMode").GetString());
        Assert.Equal(["Hedges GmbH", "Offers GmbH", "Silent GmbH"], Companies(relaxed));
        Assert.Contains(Notes(relaxed), n => n.StartsWith("1 posting(s)") && n.Contains("say that visa sponsorship is not available"));

        // Strict: only the explicit offer. The jobs imported before stay in the list.
        (await client.PutAsJsonAsync("/api/settings/job-search-preferences", new { preferredCountries = new[] { "Germany" }, sponsorshipMode = "strict" })).EnsureSuccessStatusCode();
        var strict = await DiscoverAsync(client);
        Assert.Equal("STRICT", strict.GetProperty("sponsorshipMode").GetString());
        Assert.Equal(["Offers GmbH"], Companies(strict));
        Assert.Equal(0, strict.GetProperty("imported").GetInt32());
        Assert.Contains(Notes(strict), n => n.StartsWith("3 posting(s)") && n.Contains("strict"));
        Assert.Equal(3, (await ListAsync(client, "/api/jobs")).Count);

        // A client that does not send the setting leaves it as it is.
        var kept = await client.PutAsJsonAsync("/api/settings/job-search-preferences", new { preferredCountries = new[] { "Germany" } });
        Assert.Equal("STRICT", (await kept.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sponsorshipMode").GetString());

        // Off: the refusal is imported as well, and is listed as what it is.
        (await client.PutAsJsonAsync("/api/settings/job-search-preferences", new { preferredCountries = new[] { "Germany" }, sponsorshipMode = "OFF" })).EnsureSuccessStatusCode();
        var off = await DiscoverAsync(client);
        Assert.Equal(["Hedges GmbH", "Offers GmbH", "Refuses GmbH", "Silent GmbH"], Companies(off));
        Assert.Equal(1, off.GetProperty("imported").GetInt32());
        Assert.DoesNotContain(Notes(off), n => n.Contains("sponsorship is"));
        var statuses = (await ListAsync(client, "/api/jobs")).ToDictionary(j => j.GetProperty("company").GetString()!, j => j.GetProperty("sponsorship").GetProperty("status").GetString());
        Assert.Equal("EXPLICITLY_AVAILABLE", statuses["Offers GmbH"]);
        Assert.Equal("POSSIBLE_OR_CONSIDERED", statuses["Hedges GmbH"]);
        Assert.Equal("NOT_MENTIONED", statuses["Silent GmbH"]);
        Assert.Equal("EXPLICITLY_NOT_AVAILABLE", statuses["Refuses GmbH"]);

        var audit = await ListAsync(client, "/api/audit-logs");
        Assert.Contains(audit, e => e.GetProperty("action").GetString() == "JOB_SEARCH_PREFERENCES_UPDATED" && e.GetProperty("details").GetString()!.Contains("Sponsorship=STRICT"));
        Assert.Contains(audit, e => e.GetProperty("action").GetString() == "JOB_DISCOVERY_COMPLETED" && e.GetProperty("details").GetString()!.Contains("Sponsorship=OFF"));
    }

    [Fact]
    public async Task ASponsorshipSettingThatDoesNotExist_IsRefused_AndTheSavedOneStays()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);

        var response = await client.PutAsJsonAsync("/api/settings/job-search-preferences", new { preferredCountries = new[] { "Germany" }, sponsorshipMode = "LENIENT" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Sponsorship setting must be STRICT, RELAXED or OFF.", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("sponsorshipMode")[0].GetString());
        var saved = await client.GetFromJsonAsync<JsonElement>("/api/settings/job-search-preferences");
        Assert.Equal("RELAXED", saved.GetProperty("sponsorshipMode").GetString());
        Assert.Equal(0, saved.GetProperty("preferredCountries").GetArrayLength());
    }

    [Fact]
    public async Task SkillDemand_CountsThePostingsInScope_AndSaysWhichSettingDecided()
    {
        using var factory = new SponsorshipApiFactory();
        var client = await SignedInClientAsync(factory);
        await CreateJobAsync(client, "Backend Engineer", "Offers GmbH", "C#, Azure and Kubernetes. Visa sponsorship is available.");
        await CreateJobAsync(client, "Backend Engineer", "Refuses GmbH", "C#, Azure and Kafka. We do not provide visa sponsorship.");

        var relaxed = await client.GetFromJsonAsync<JsonElement>("/api/jobs/skill-demand");
        (await client.PutAsJsonAsync("/api/settings/job-search-preferences", new { sponsorshipMode = "OFF" })).EnsureSuccessStatusCode();
        var off = await client.GetFromJsonAsync<JsonElement>("/api/jobs/skill-demand");

        Assert.Equal(1, relaxed.GetProperty("postings").GetInt32());
        Assert.Equal("RELAXED", relaxed.GetProperty("sponsorshipMode").GetString());
        Assert.Equal(2, off.GetProperty("postings").GetInt32());
        Assert.Equal("OFF", off.GetProperty("sponsorshipMode").GetString());
    }

    private static Guid Id(JsonElement job) => job.GetProperty("id").GetGuid();

    private static JsonElement Sponsorship(IEnumerable<JsonElement> jobs, Guid id) => jobs.Single(j => Id(j) == id).GetProperty("sponsorship");

    private static string[] Companies(JsonElement discovery) =>
        discovery.GetProperty("jobs").EnumerateArray().Select(j => j.GetProperty("company").GetString()!).Order(StringComparer.Ordinal).ToArray();

    private static List<string> Notes(JsonElement discovery) =>
        discovery.GetProperty("notes").EnumerateArray().Select(n => n.GetString()!).ToList();

    private static async Task<JsonElement> DiscoverAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 20 });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).EnumerateArray().ToList();

    private static async Task<Guid> CreateJobAsync(HttpClient client, string title, string company, string description, string location = "Berlin, Germany")
    {
        var response = await client.PostAsJsonAsync("/api/jobs", new
        {
            title, company, location, source = "Manual",
            url = $"https://careers.example.com/{company.ToLowerInvariant().Replace(' ', '-')}",
            description
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task VerifySkillsAsync(HttpClient client, params string[] skills)
    {
        foreach (var skill in skills)
        {
            var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = skill, value = skill, sourceReference = "Test setup" });
            created.EnsureSuccessStatusCode();
            var fact = await created.Content.ReadFromJsonAsync<JsonElement>();
            (await client.PostAsync($"/api/candidate-profile/facts/{fact.GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();
        }
    }

    private static async Task<HttpClient> SignedInClientAsync(WebApplicationFactory<Program> factory)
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

    private sealed class SponsorshipApiFactory : WebApplicationFactory<Program>
    {
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-sponsorship-api-tests-{Guid.NewGuid():N}");
        private readonly ILlmProviderResolver? model;

        /// <summary>Happens once, the next time the search preferences are read, before they are read.</summary>
        public Func<Task>? WhenPreferencesAreRead { get; set; }

        /// <param name="model">Stands in for a configured language model; the offline Demo provider is used otherwise.</param>
        public SponsorshipApiFactory(ILlmProviderResolver? model = null)
        {
            this.model = model;
            Environment.SetEnvironmentVariable("Storage__DataDirectory", dataDirectory);
            Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IJobDiscoverySource>();
                services.AddSingleton<IJobDiscoverySource>(new FakeSource(
                [
                    Posting("offer", "Offers GmbH", "Visa sponsorship is available."),
                    Posting("hedged", "Hedges GmbH", "Sponsorship may be available for the right candidate."),
                    Posting("silent", "Silent GmbH", "Hybrid working."),
                    Posting("refusal", "Refuses GmbH", "We do not provide visa sponsorship.")
                ]));
                var preferences = services.Last(service => service.ServiceType == typeof(IJobSearchPreferencesProvider));
                services.Remove(preferences);
                services.AddSingleton<IJobSearchPreferencesProvider>(sp => new HookedPreferences((IJobSearchPreferencesProvider)preferences.ImplementationFactory!(sp), this));
                if (model is null) return;
                services.RemoveAll<ILlmProviderResolver>();
                services.AddSingleton(model);
            });
        }

        private static DiscoveredJobPosting Posting(string id, string company, string sentence) =>
            new(id, "Backend Engineer", company, "Berlin, Germany", "Fake", $"https://example.com/jobs/{id}", $"C#, .NET and Azure. {sentence}", []);

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("Storage__DataDirectory", null);
            Environment.SetEnvironmentVariable("Runtime__Mode", null);
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", null);
            if (Directory.Exists(dataDirectory)) { try { Directory.Delete(dataDirectory, true); } catch { } }
        }
    }

    /// <summary>
    /// A configured language model that takes its time: while it is answering a request, something else happens to
    /// the job, as it does when the user works on in another tab. The request is the first one, or the first one for
    /// the kind of answer named in <c>During</c>.
    /// </summary>
    private sealed class InterruptedModel : ILlmProvider, ILlmProviderResolver
    {
        public Func<Task>? Meanwhile { get; set; }
        public string? During { get; init; }
        public bool Interrupted { get; private set; }
        public string Name => "OpenAI";
        public bool IsConfigured => true;

        public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            if (Meanwhile is { } happens && (During is null || During == request.JsonSchemaName))
            {
                Meanwhile = null;
                await happens();
                Interrupted = true;
            }

            return new LlmResponse(request.JsonSchemaName switch
            {
                "JobAnalysis" => """{"requiredSkills":["C#"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
                "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
                "CoverLetter" or "RecruiterEmail" => """{"subject":"Backend Engineer","body":"I work with C#."}""",
                _ => "{}"
            }, "OpenAI", "test-model");
        }

        public Task<ILlmProvider> ResolveAsync(CancellationToken cancellationToken) => Task.FromResult<ILlmProvider>(this);
    }

    /// <summary>The search preferences of the application, read after what the test lets happen first.</summary>
    private sealed class HookedPreferences(IJobSearchPreferencesProvider inner, SponsorshipApiFactory factory) : IJobSearchPreferencesProvider, ICacheInvalidatable
    {
        public async Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken)
        {
            if (factory.WhenPreferencesAreRead is { } happens)
            {
                factory.WhenPreferencesAreRead = null;
                await happens();
            }

            return await inner.GetAsync(cancellationToken);
        }

        public Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken) => inner.SaveAsync(preferences, cancellationToken);
        public void Invalidate() => ((ICacheInvalidatable)inner).Invalidate();
    }

    private sealed class FakeSource(IReadOnlyList<DiscoveredJobPosting> jobs) : IJobDiscoverySource
    {
        public string Name => "Fake";
        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken) => Task.FromResult(JobSourceResult.Complete(jobs));
    }
}
