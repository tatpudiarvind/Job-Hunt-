using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Infrastructure.Jobs;

/// <summary>
/// A public job board for Europe (https://www.arbeitnow.com/api/job-board-api), free and without a key. It is read
/// page by page; how many pages is configuration (<c>Discovery:Arbeitnow:MaxPages</c>). The board is read to its end
/// only when a page without postings is reached. When the last page that may be read still lists postings, the board
/// may go on, and the result says that the pages after it were not read.
/// </summary>
public sealed class ArbeitnowJobDiscoverySource(HttpClient http, JobSourceOptions options, ILogger<ArbeitnowJobDiscoverySource> logger) : IJobDiscoverySource
{
    public const string SourceName = "Arbeitnow";

    public string Name => SourceName;

    public async Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
    {
        if (options.ArbeitnowMaxPages <= 0)
            return new JobSourceResult([], [new JobSourceProblem("Nothing to ask:", "no page of Arbeitnow is to be read (Discovery:Arbeitnow:MaxPages)")], 0, 0, 0);

        // Whether a posting is worth reading further is asked in one place, for every source alike.
        var relevant = new PostingRelevance(request);
        var kept = new List<DiscoveredJobPosting>();
        var problems = new List<JobSourceProblem>();
        var asked = 0;
        var answered = 0;
        var read = 0;
        // The names of all postings the pages list, and whether the last page of the board was reached.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var readToItsEnd = false;
        for (var page = 1; page <= options.ArbeitnowMaxPages; page++)
        {
            asked++;
            try
            {
                using var answer = await JobSourceHttp.GetJsonAsync(http, new Uri($"https://www.arbeitnow.com/api/job-board-api?page={page}"), options, cancellationToken);
                if (answer.RootElement.ValueKind != JsonValueKind.Object || !answer.RootElement.TryGetProperty("data", out var listed) || listed.ValueKind != JsonValueKind.Array)
                    throw new JobSourceException("gave an answer without a list of jobs");
                answered++;
                // A page without postings is the end of the board.
                readToItsEnd = listed.GetArrayLength() == 0;
                if (readToItsEnd) break;
                foreach (var item in listed.EnumerateArray())
                {
                    // An entry with a name stands on the board, also one that cannot be read as a posting.
                    if (JobSourceHttp.Text(item, "slug") is { } slug && !string.IsNullOrWhiteSpace(slug)) names.Add(slug.Trim());
                    if (Parse(item) is not { } posting) continue;
                    read++;
                    if (relevant.Includes(posting)) kept.Add(posting);
                }
            }
            catch (JobSourceException ex)
            {
                // The pages after it are not asked. What the board holds from here on is not known, and the result says so.
                // A page that is not found is no end of the board either: the board answers a page after its end with
                // an empty list, so a missing page is a fault, and the postings after it may still be listed.
                problems.Add(new JobSourceProblem($"Page {page}", ex.Message));
                logger.LogWarning(ex.InnerException, "Job discovery: Arbeitnow page {Page} {Reason}", page, ex.Message);
                break;
            }
        }

        // Every page that may be read listed postings: the board may go on, and what it lists after them is not known.
        if (!readToItsEnd && problems.Count == 0)
            problems.Add(new JobSourceProblem($"Pages after page {options.ArbeitnowMaxPages}", "were not read (Discovery:Arbeitnow:MaxPages)"));

        return new JobSourceResult(kept, problems, asked, answered, read)
        {
            // Only a board that was read to its end says which postings it no longer lists. When the pages that are
            // read are fewer than the board has, a posting that is not on them may stand on a later page.
            Listings = readToItsEnd ? [new JobSourceListing("", names)] : []
        };
    }

    /// <summary>One posting of the board, or null for an entry without a name, a title, a web address or a text.</summary>
    internal static DiscoveredJobPosting? Parse(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var slug = JobSourceHttp.Text(item, "slug");
        var title = JobSourceHttp.Text(item, "title");
        var company = JobSourceHttp.Text(item, "company_name");
        var url = JobSourceHttp.WebAddress(JobSourceHttp.Text(item, "url"));
        // Paragraphs, headings and list items are kept as lines.
        var description = PostingText.FromHtml(JobSourceHttp.Text(item, "description"));
        if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(title) || url is null || description.Length == 0) return null;

        var location = JobSourceHttp.Text(item, "location")?.Trim() ?? "";
        if (item.TryGetProperty("remote", out var remote) && remote.ValueKind == JsonValueKind.True)
        {
            location = location.Length == 0 ? "Remote" : $"{location} (Remote)";
        }

        var tags = new List<string>();
        if (item.TryGetProperty("tags", out var listed) && listed.ValueKind == JsonValueKind.Array)
        {
            tags.AddRange(listed.EnumerateArray().Where(tag => tag.ValueKind == JsonValueKind.String).Select(tag => tag.GetString()!).Where(tag => !string.IsNullOrWhiteSpace(tag)));
        }

        // Seconds since 1970. A number that is no date is no date.
        DateTimeOffset? postedAt = item.TryGetProperty("created_at", out var created) && created.ValueKind == JsonValueKind.Number && created.TryGetInt64(out var seconds) && seconds is > 0 and < 253_402_300_800
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

        return new DiscoveredJobPosting(slug.Trim(), title.Trim(), string.IsNullOrWhiteSpace(company) ? "Unknown company" : company.Trim(), location, SourceName, url, description, tags, postedAt);
    }
}