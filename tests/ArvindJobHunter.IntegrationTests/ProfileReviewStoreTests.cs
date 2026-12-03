using System.Text.Json;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Persistence;

namespace ArvindJobHunter.IntegrationTests;

/// <summary><c>profile-reviews.json</c> through the real JSON store: a review loads back as it was saved, decisions included.</summary>
public sealed class ProfileReviewStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-reviews-{Guid.NewGuid():N}");

    public ProfileReviewStoreTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private JsonListRepository<ProfileReview> Reviews() => new(new JsonFileStore<List<ProfileReview>>(directory, "profile-reviews.json"), review => review.Id);

    [Fact]
    public async Task AReview_LoadsBackAsItWasSaved()
    {
        var at = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
        var fact = Guid.NewGuid();
        var review = new ProfileReview(Guid.NewGuid(), at, ProfileReview.LinkedInExport, "Basic_LinkedInDataExport.zip",
            new LinkedInProfileText("Engineer", "About me", "Engineer at Contoso", ["C#", "Azure"], "https://asha.dev"),
            ["Backend Engineer"],
            [new SectionScore(ProfileSuggestion.Headline, 5, 20, ["It is short."])],
            [
                new ProfileSuggestion("r1", ProfileSuggestion.Headline, ProfileSuggestion.Statement, "Engineer", "Engineer | C#", [fact], ["Your profile: current role “Engineer”"],
                    "Your current role and your verified skills.", ProfileSuggestion.Rules, ProfileSuggestion.Proposed),
                new ProfileSuggestion("r2", ProfileSuggestion.Featured, ProfileSuggestion.Question, null, "Do you have a project to feature?", [], [],
                    "Nothing is suggested to feature without your own evidence.", ProfileSuggestion.Rules, ProfileSuggestion.Proposed)
            ],
            ["No stored posting is in your target countries yet."], 1, "OpenAI", "gpt-test").Decide("r1", ProfileSuggestion.Accepted, at.AddMinutes(5));

        await Reviews().UpsertAsync(review, CancellationToken.None);
        var loaded = await Reviews().GetAsync(review.Id, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(JsonSerializer.Serialize(review), JsonSerializer.Serialize(loaded));
        Assert.Equal((ProfileSuggestion.Accepted, at.AddMinutes(5)), (loaded!.Suggestions[0].Status, loaded.Suggestions[0].DecidedAt!.Value));
        Assert.Equal(25, loaded.OverallScore());
    }
}
