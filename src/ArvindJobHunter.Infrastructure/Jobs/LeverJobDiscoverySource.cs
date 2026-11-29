using System.Globalization;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Infrastructure.Jobs;

/// <summary>
/// The public postings that employers keep at Lever (https://github.com/lever/postings-api). Which accounts are asked
/// is configuration (<c>Discovery:Lever:Accounts</c>).
/// </summary>
public sealed class LeverJobDiscoverySource(HttpClient http, JobSourceOptions options, ILogger<LeverJobDiscoverySource> logger) : IJobDiscoverySource
{
    public const string SourceName = "Lever";

    public string Name => SourceName;

    public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
    {
        // Whether a posting is worth reading further is asked in one place, for every source alike.
        var relevant = new PostingRelevance(request);
        return JobSourceHttp.ReadAllAsync(options.LeverAccounts, account => $"Account {account.Token}", (account, token) => ReadAsync(account, relevant, token), options, logger,
            "no Lever account is configured (Discovery:Lever:Accounts)", cancellationToken);
    }

    private async Task<BoardAnswer> ReadAsync(CareerBoard account, PostingRelevance relevant, CancellationToken cancellationToken)
    {
        if (!JobSourceOptions.IsBoardName(account.Token)) throw new JobSourceException("is not an account name, so it was not asked");
        using var answer = await JobSourceHttp.GetJsonAsync(http, new Uri($"https://api.lever.co/v0/postings/{Uri.EscapeDataString(account.Token)}?mode=json"), options, cancellationToken);
        if (answer.RootElement.ValueKind != JsonValueKind.Array) throw new JobSourceException("gave an answer without a list of postings");

        var kept = new List<DiscoveredJobPosting>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var read = 0;
        foreach (var item in answer.RootElement.EnumerateArray())
        {
            // An entry with a name stands on the board, also one that cannot be read as a posting.
            if (JobSourceHttp.Text(item, "id") is { } id && !string.IsNullOrWhiteSpace(id)) names.Add(JobSourceHttp.PostingName(account.Token, id.Trim()));
            if (Parse(account, item) is not { } posting) continue;
            read++;
            if (relevant.Includes(posting)) kept.Add(posting);
        }

        return new BoardAnswer(kept, read, new JobSourceListing(account.Token, names));
    }

    /// <summary>One posting of an account, or null for an entry without an id, a title, a web address or a text.</summary>
    internal static DiscoveredJobPosting? Parse(CareerBoard account, JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = JobSourceHttp.Text(item, "id");
        var title = JobSourceHttp.Text(item, "text");
        var url = JobSourceHttp.WebAddress(JobSourceHttp.Text(item, "hostedUrl"));
        var categories = item.TryGetProperty("categories", out var found) && found.ValueKind == JsonValueKind.Object ? found : default;
        var description = Describe(item);
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title) || url is null || description.Length == 0) return null;

        var tags = new List<string>();
        if (categories.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in categories.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.Value.GetString())) tags.Add(property.Value.GetString()!.Trim());
            }
        }

        DateTimeOffset? postedAt = null;
        if (item.TryGetProperty("createdAt", out var created))
        {
            postedAt = created.ValueKind switch
            {
                // Milliseconds since 1970. A number that is no date is no date.
                JsonValueKind.Number when created.TryGetInt64(out var milliseconds) && milliseconds is > 0 and < 253_402_300_800_000 => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds),
                JsonValueKind.String when DateTimeOffset.TryParse(created.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) => parsed,
                _ => null
            };
        }

        return new DiscoveredJobPosting(JobSourceHttp.PostingName(account.Token, id.Trim()), title.Trim(), account.Company, JobSourceHttp.Text(categories, "location")?.Trim() ?? string.Empty, SourceName, url, description, tags, postedAt);
    }

    /// <summary>
    /// The text of a posting in the order the page shows it: the description, each list under its heading, and the
    /// closing text. The closing text is where a posting often says what it offers and what it does not.
    /// </summary>
    private static string Describe(JsonElement item)
    {
        var parts = new List<string>();
        void Add(string text)
        {
            if (text.Length > 0) parts.Add(text);
        }

        Add(Lines(item, "description", "descriptionPlain"));
        if (item.TryGetProperty("lists", out var lists) && lists.ValueKind == JsonValueKind.Array)
        {
            foreach (var list in lists.EnumerateArray())
            {
                Add(PostingText.FromHtml(JobSourceHttp.Text(list, "text")));
                Add(PostingText.FromHtml(JobSourceHttp.Text(list, "content")));
            }
        }

        Add(Lines(item, "additional", "additionalPlain"));
        return string.Join('\n', parts);
    }

    // The marked-up form keeps its lists as lists. The plain form is read where there is no other.
    private static string Lines(JsonElement item, string markup, string plain) =>
        PostingText.FromHtml(JobSourceHttp.Text(item, markup)) is { Length: > 0 } text ? text : PostingText.FromHtml(JobSourceHttp.Text(item, plain));
}