using System.Globalization;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Infrastructure.Jobs;

/// <summary>
/// The public careers boards that employers keep at Greenhouse (https://developers.greenhouse.io/job-board.html).
/// Which boards are asked is configuration (<c>Discovery:Greenhouse:Boards</c>).
/// </summary>
public sealed class GreenhouseJobDiscoverySource(HttpClient http, JobSourceOptions options, ILogger<GreenhouseJobDiscoverySource> logger) : IJobDiscoverySource
{
    public const string SourceName = "Greenhouse";

    public string Name => SourceName;

    public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
    {
        // Whether a posting is worth reading further is asked in one place, for every source alike.
        var relevant = new PostingRelevance(request);
        return JobSourceHttp.ReadAllAsync(options.GreenhouseBoards, board => $"Board {board.Token}", (board, token) => ReadAsync(board, relevant, token), options, logger,
            "no Greenhouse board is configured (Discovery:Greenhouse:Boards)", cancellationToken);
    }

    private async Task<BoardAnswer> ReadAsync(CareerBoard board, PostingRelevance relevant, CancellationToken cancellationToken)
    {
        if (!JobSourceOptions.IsBoardName(board.Token)) throw new JobSourceException("is not a board name, so it was not asked");
        using var answer = await JobSourceHttp.GetJsonAsync(http, new Uri($"https://boards-api.greenhouse.io/v1/boards/{Uri.EscapeDataString(board.Token)}/jobs?content=true"), options, cancellationToken);
        if (answer.RootElement.ValueKind != JsonValueKind.Object || !answer.RootElement.TryGetProperty("jobs", out var listed) || listed.ValueKind != JsonValueKind.Array)
            throw new JobSourceException("gave an answer without a list of jobs");

        var kept = new List<DiscoveredJobPosting>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var read = 0;
        foreach (var item in listed.EnumerateArray())
        {
            // An entry with a name stands on the board, also one that cannot be read as a posting.
            if (IdOf(item) is { } id) names.Add(JobSourceHttp.PostingName(board.Token, id));
            if (Parse(board, item) is not { } posting) continue;
            read++;
            if (relevant.Includes(posting)) kept.Add(posting);
        }

        return new BoardAnswer(kept, read, new JobSourceListing(board.Token, names));
    }

    /// <summary>One posting of a board, or null for an entry without an id, a title, a web address or a text.</summary>
    internal static DiscoveredJobPosting? Parse(CareerBoard board, JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = IdOf(item);
        var title = JobSourceHttp.Text(item, "title");
        var url = JobSourceHttp.WebAddress(JobSourceHttp.Text(item, "absolute_url"));
        var location = item.TryGetProperty("location", out var place) ? JobSourceHttp.Text(place, "name") : null;
        // The text arrives as escaped markup. Its paragraphs, headings and list items are kept as lines.
        var content = PostingText.FromHtml(JobSourceHttp.Text(item, "content"));
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title) || url is null || content.Length == 0) return null;

        var tags = new List<string>();
        if (item.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in metadata.EnumerateArray())
            {
                if (JobSourceHttp.Text(entry, "value") is { } value && !string.IsNullOrWhiteSpace(value)) tags.Add(value);
            }
        }

        // When the posting was first published, where the board says so; otherwise when it was last changed.
        return new DiscoveredJobPosting(JobSourceHttp.PostingName(board.Token, id), title.Trim(), board.Company, location?.Trim() ?? string.Empty, SourceName, url, content, tags, Date(item, "first_published") ?? Date(item, "updated_at"));
    }

    // The id is a number at this provider.
    private static string? IdOf(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var number) && number.ValueKind is JsonValueKind.Number or JsonValueKind.String
        && number.ToString() is { } id && !string.IsNullOrWhiteSpace(id) ? id.Trim() : null;

    private static DateTimeOffset? Date(JsonElement item, string name) =>
        JobSourceHttp.Text(item, name) is { } written && DateTimeOffset.TryParse(written, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) ? parsed : null;
}