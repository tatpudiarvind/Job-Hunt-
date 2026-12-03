using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Jobs;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>
/// Phase 2, step 2.5: the three job sources against a provider that the test plays. Every employer, address and text
/// here is made up for the test; no posting of a real board is in the repository, and no test asks a real one.
/// </summary>
public sealed class JobSourceTests
{
    private static readonly JobDiscoveryRequest Search = new(null, ["C#"], [], ["Backend Engineer"], ["Germany"], [], null, SponsorshipFilterMode.RELAXED, 20, [], 60);

    /// <summary>The provider: answers as the test says, and keeps the addresses it was asked for.</summary>
    private sealed class Provider(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Uri> requested = new();
        public IReadOnlyList<Uri> Requested => requested.ToList();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requested.Enqueue(request.RequestUri!);
            return respond(request, cancellationToken);
        }
    }

    private static Provider Answering(Func<Uri, HttpResponseMessage> respond) => new((request, _) => Task.FromResult(respond(request.RequestUri!)));

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Redirect(string location) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };

    /// <summary>An answer whose length is not announced, as a provider that sends it in pieces gives it.</summary>
    private sealed class UnannouncedContent(Func<Stream> open) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => open().CopyToAsync(stream);
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult(open());

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>An answer that says how long it is, and must not be read: reading it fails.</summary>
    private sealed class AnnouncedContent(long length) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new IOException("The answer was read.");
        protected override Task<Stream> CreateContentReadStreamAsync() => throw new IOException("The answer was read.");

        protected override bool TryComputeLength(out long computed)
        {
            computed = length;
            return true;
        }
    }

    /// <summary>An answer that begins and never ends.</summary>
    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    private static string BoardOf(Uri address) => address.AbsolutePath.Split('/')[3];

    private static JobSourceOptions Boards(params string[] tokens) => new() { GreenhouseBoards = tokens.Select(token => new CareerBoard($"{token} GmbH", token)).ToList() };

    private static GreenhouseJobDiscoverySource Greenhouse(HttpMessageHandler provider, JobSourceOptions options) =>
        new(new HttpClient(provider), options, NullLogger<GreenhouseJobDiscoverySource>.Instance);

    private static LeverJobDiscoverySource Lever(HttpMessageHandler provider, params string[] accounts) =>
        new(new HttpClient(provider), new JobSourceOptions { LeverAccounts = accounts.Select(token => new CareerBoard($"{token} Ltd", token)).ToList() }, NullLogger<LeverJobDiscoverySource>.Instance);

    private static ArbeitnowJobDiscoverySource Arbeitnow(HttpMessageHandler provider, int pages = 5) =>
        new(new HttpClient(provider), new JobSourceOptions { ArbeitnowMaxPages = pages }, NullLogger<ArbeitnowJobDiscoverySource>.Instance);

    /// <summary>A posting as Greenhouse lists it: the text is markup, and the markup is escaped.</summary>
    private static object GreenhouseJob(int id, string title, string html, string? url = "", string location = "Berlin, Germany", string? firstPublished = null, string? updatedAt = null) => new
    {
        id,
        title,
        absolute_url = url == "" ? $"https://boards.example.com/jobs/{id}" : url,
        location = new { name = location },
        first_published = firstPublished,
        updated_at = updatedAt,
        metadata = new object[] { new { name = "Team", value = "Platform" }, new { name = "Level", value = (string?)null } },
        content = WebUtility.HtmlEncode(html)
    };

    private static string GreenhouseBoard(params object[] jobs) => JsonSerializer.Serialize(new { jobs, meta = new { total = jobs.Length } });

    private const string BackendPosting = "<p>You build services with <b>C#</b> and Azure.</p><h3>Benefits</h3><ul><li>Visa sponsorship</li><li>Pension</li></ul>";

    // ---- Greenhouse

    [Fact]
    public async Task Greenhouse_ReadsEveryBoard_KeepsTheLinesOfAPosting_AndSaysThatItsAnswerIsComplete()
    {
        var provider = Answering(address => Json(BoardOf(address) == "contoso"
            ? GreenhouseBoard(
                GreenhouseJob(4001, " Senior Backend Engineer ", BackendPosting),
                // Neither a role the search looks for nor a skill: read, and not kept.
                GreenhouseJob(4002, "Office Manager", "<p>You look after our Berlin office.</p>"),
                // No address: no posting.
                GreenhouseJob(4003, "Backend Engineer", BackendPosting, url: null))
            : GreenhouseBoard(GreenhouseJob(5001, "Data Analyst", "<p>SQL, and C# now and then.</p>", location: " Hamburg "))));

        var result = await Greenhouse(provider, Boards("contoso", "fabrikam")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Equal((2, 2, 3), (result.Asked, result.Answered, result.PostingsRead));
        Assert.Empty(result.Problems);
        Assert.Equal(
            ["https://boards-api.greenhouse.io/v1/boards/contoso/jobs?content=true", "https://boards-api.greenhouse.io/v1/boards/fabrikam/jobs?content=true"],
            provider.Requested.Select(address => address.AbsoluteUri).Order(StringComparer.Ordinal));
        // Step 2.6: a posting is named by its board and the number it has there, so that a job knows which board it stands on.
        Assert.Equal(["contoso/4001", "fabrikam/5001"], result.Postings.Select(posting => posting.ExternalId));
        // Each board says everything it lists, also what was not kept and what is no posting that can be read (4003 has
        // no address): a job whose posting is not among them is listed no longer.
        Assert.Equal(["contoso", "fabrikam"], result.Listings.Select(listing => listing.Scope));
        Assert.Equal(["contoso/4001", "contoso/4002", "contoso/4003"], result.Listings[0].ExternalIds.Order(StringComparer.Ordinal));
        Assert.Equal(["fabrikam/5001"], result.Listings[1].ExternalIds);
        var posting = result.Postings[0];
        Assert.Equal("Senior Backend Engineer", posting.Title);
        Assert.Equal("contoso GmbH", posting.Company);
        Assert.Equal("Berlin, Germany", posting.Location);
        Assert.Equal("Greenhouse", posting.Source);
        Assert.Equal("https://boards.example.com/jobs/4001", posting.Url);
        // The heading and the list are still a heading and a list.
        Assert.Equal("You build services with C# and Azure.\nBenefits\n- Visa sponsorship\n- Pension", posting.Description);
        Assert.Equal(["Platform"], posting.Tags);
        Assert.Equal("Hamburg", result.Postings[1].Location);
    }

    [Fact]
    public async Task Greenhouse_TakesTheDateAPostingWasFirstPublished_AndTheDateItWasChangedWhereThatIsAllThereIs()
    {
        var provider = Answering(_ => Json(GreenhouseBoard(
            GreenhouseJob(1, "Backend Engineer", BackendPosting, firstPublished: "2026-11-01T09:00:00-05:00", updatedAt: "2026-11-20T10:00:00-05:00"),
            GreenhouseJob(2, "Backend Engineer", BackendPosting, updatedAt: "2026-11-20T10:00:00-05:00"),
            GreenhouseJob(3, "Backend Engineer", BackendPosting, firstPublished: "yesterday"),
            GreenhouseJob(4, "Backend Engineer", BackendPosting))));

        var result = await Greenhouse(provider, Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(new DateTimeOffset(2026, 11, 1, 14, 0, 0, TimeSpan.Zero), result.Postings[0].PostedAt);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 15, 0, 0, TimeSpan.Zero), result.Postings[1].PostedAt);
        Assert.Null(result.Postings[2].PostedAt);
        Assert.Null(result.Postings[3].PostedAt);
    }

    [Fact]
    public async Task ABoardThatIsGone_IsAProblemOfTheResult_AndTheOtherBoardsAreStillRead()
    {
        var provider = Answering(address => BoardOf(address) == "gone" ? Json("""{"status":404,"error":"Job board not found"}""", HttpStatusCode.NotFound) : Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting))));

        var result = await Greenhouse(provider, Boards("contoso", "gone", "fabrikam")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal((3, 2), (result.Asked, result.Answered));
        Assert.Equal(["contoso GmbH", "fabrikam GmbH"], result.Postings.Select(posting => posting.Company));
        Assert.Equal("Board gone was not found (404)", Assert.Single(result.Problems).ToString());
        // A board that did not answer says nothing about its postings: none of them is taken for gone.
        Assert.Equal(["contoso", "fabrikam"], result.Listings.Select(listing => listing.Scope));
    }

    [Fact]
    public async Task WhenNoBoardAnswers_TheSourceFailed_AndEveryBoardIsNamedWithItsReason()
    {
        var provider = Answering(address => BoardOf(address) == "gone" ? Json("{}", HttpStatusCode.NotFound) : Json("Service unavailable", HttpStatusCode.ServiceUnavailable));

        var result = await Greenhouse(provider, Boards("gone", "down")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.FAILED, result.State);
        Assert.Equal((2, 0, 0), (result.Asked, result.Answered, result.PostingsRead));
        Assert.Empty(result.Postings);
        Assert.Equal(["Board gone was not found (404)", "Board down answered 503"], result.Problems.Select(problem => problem.ToString()));
    }

    [Theory]
    [InlineData("<html>Sorry, we are down for maintenance.</html>", "gave an answer that is not JSON")]
    [InlineData("", "gave an answer that is not JSON")]
    [InlineData("{}", "gave an answer without a list of jobs")]
    [InlineData("[]", "gave an answer without a list of jobs")]
    [InlineData("""{"jobs": 5}""", "gave an answer without a list of jobs")]
    public async Task AnAnswerThatIsNotWhatABoardGives_IsAProblem(string answer, string reason)
    {
        var result = await Greenhouse(Answering(_ => Json(answer)), Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.FAILED, result.State);
        Assert.Equal($"Board contoso {reason}", Assert.Single(result.Problems).ToString());
    }

    [Fact]
    public async Task EntriesThatAreNoPostings_ArePassedOver_AndTheOthersAreRead()
    {
        var jobs = """
            {"jobs": [
              null, 7, "text", [],
              {"id": {"nested": 1}, "title": "Backend Engineer", "absolute_url": "https://boards.example.com/jobs/1", "content": "C#"},
              {"id": 2, "title": 5, "absolute_url": "https://boards.example.com/jobs/2", "content": "C#"},
              {"id": 3, "title": "Backend Engineer", "absolute_url": "https://boards.example.com/jobs/3", "content": "  "},
              {"id": 4, "title": "Backend Engineer", "absolute_url": "https://boards.example.com/jobs/4", "content": "C# and Azure.", "location": "Berlin", "metadata": "none", "updated_at": 5},
              {"id": "five", "title": "Backend Engineer", "absolute_url": "https://boards.example.com/jobs/5", "content": "C# and Azure.", "location": null}
            ]}
            """;

        var result = await Greenhouse(Answering(_ => Json(jobs)), Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Equal(["contoso/4", "contoso/five"], result.Postings.Select(posting => posting.ExternalId));
        Assert.Equal(2, result.PostingsRead);
        // An entry with a name stands on the board, whether or not it can be read as a posting.
        Assert.Equal(["contoso/2", "contoso/3", "contoso/4", "contoso/five"], Assert.Single(result.Listings).ExternalIds.Order(StringComparer.Ordinal));
        Assert.All(result.Postings, posting => Assert.Equal("", posting.Location));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("/jobs/1")]
    [InlineData("ftp://boards.example.com/jobs/1")]
    [InlineData("boards.example.com/jobs/1")]
    public async Task APostingWhoseAddressIsNoWebAddress_IsNotTaken(string url)
    {
        var provider = Answering(_ => Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting, url: url), GreenhouseJob(2, "Backend Engineer", BackendPosting, url: " https://boards.example.com/jobs/2 "))));

        var result = await Greenhouse(provider, Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal("https://boards.example.com/jobs/2", Assert.Single(result.Postings).Url);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAnswerLargerThanTheLimit_IsNotRead_WhetherItsLengthIsAnnouncedOrNot(bool announced)
    {
        var large = Encoding.UTF8.GetBytes(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting + new string('x', 3_000_000))));
        var provider = Answering(address => BoardOf(address) == "large"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = announced ? new ByteArrayContent(large) : new UnannouncedContent(() => new MemoryStream(large)) }
            : Json(GreenhouseBoard(GreenhouseJob(2, "Backend Engineer", BackendPosting))));

        var result = await Greenhouse(provider, Boards("large", "small") with { MaxResponseBytes = 2 * 1024 * 1024 }).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal("small GmbH", Assert.Single(result.Postings).Company);
        Assert.Equal("Board large gave an answer larger than 2 MB, which was not read (Discovery:Limits:MaxResponseMegabytes)", Assert.Single(result.Problems).ToString());
    }

    [Fact]
    public async Task AnAnswerOfExactlyTheLimit_IsRead()
    {
        var board = GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting));
        var size = Encoding.UTF8.GetByteCount(board);

        var fits = await Greenhouse(Answering(_ => Json(board)), Boards("contoso") with { MaxResponseBytes = size }).SearchAsync(Search, CancellationToken.None);
        var tooLarge = await Greenhouse(Answering(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnannouncedContent(() => new MemoryStream(Encoding.UTF8.GetBytes(board))) }),
            Boards("contoso") with { MaxResponseBytes = size - 1 }).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, fits.State);
        Assert.Equal(JobSourceState.FAILED, tooLarge.State);
    }

    [Fact]
    public async Task AnAnswerThatSaysItIsLargerThanTheLimit_IsRefusedBeforeAnyOfItIsRead()
    {
        var provider = Answering(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new AnnouncedContent(3L * 1024 * 1024) });

        var result = await Greenhouse(provider, Boards("large") with { MaxResponseBytes = 2 * 1024 * 1024 }).SearchAsync(Search, CancellationToken.None);

        Assert.Equal("Board large gave an answer larger than 2 MB, which was not read (Discovery:Limits:MaxResponseMegabytes)", Assert.Single(result.Problems).ToString());
    }

    [Fact]
    public async Task ABoardWhoseAnswerNeverEnds_IsGivenUpAfterTheTimeLimit_AndTheOtherBoardsAreStillRead()
    {
        var provider = Answering(address => BoardOf(address) == "endless"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnannouncedContent(() => new EndlessStream()) }
            : Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting))));
        var watch = Stopwatch.StartNew();

        var result = await Greenhouse(provider, Boards("endless", "contoso") with { RequestTimeoutSeconds = 1 }).SearchAsync(Search, CancellationToken.None);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"The search took {watch.Elapsed.TotalSeconds:0.0} s.");
        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal("contoso GmbH", Assert.Single(result.Postings).Company);
        Assert.Equal("Board endless did not answer within 1 seconds", Assert.Single(result.Problems).ToString());
    }

    [Fact]
    public async Task WhatGoesWrongOnTheWay_IsSaidInWords_AndIsOneBoardsProblem()
    {
        var provider = new Provider((request, _) => BoardOf(request.RequestUri!) switch
        {
            "unreachable" => Task.FromException<HttpResponseMessage>(new HttpRequestException("No such host is known.")),
            // What the client throws when its own time limit ends, which is not the caller's cancellation.
            "slow" => Task.FromException<HttpResponseMessage>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 30 seconds elapsing.", new TimeoutException())),
            "broken" => Task.FromException<HttpResponseMessage>(new IOException("The response ended prematurely.")),
            "odd" => Task.FromException<HttpResponseMessage>(new InvalidOperationException("Something nobody thought of.")),
            "forbidden" => Task.FromResult(Json("{}", HttpStatusCode.Forbidden)),
            _ => Task.FromResult(Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting))))
        });

        var result = await Greenhouse(provider, Boards("unreachable", "slow", "broken", "odd", "forbidden", "contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal((6, 1), (result.Asked, result.Answered));
        Assert.Equal(
        [
            "Board unreachable could not be reached",
            "Board slow did not answer within 30 seconds",
            "Board broken broke off while answering",
            "Board odd gave an answer that could not be read",
            "Board forbidden answered 403"
        ], result.Problems.Select(problem => problem.ToString()));
        Assert.Equal("contoso GmbH", Assert.Single(result.Postings).Company);
        // What a provider or the network said is in the log, not in what the user is shown.
        Assert.DoesNotContain(result.Problems, problem => problem.Reason.Contains("host") || problem.Reason.Contains("prematurely") || problem.Reason.Contains("nobody"));
    }

    [Fact]
    public async Task ARedirectToAnotherHost_IsNotFollowed()
    {
        var provider = Answering(address => address.Host == "boards-api.greenhouse.io" ? Redirect("https://elsewhere.example.net/v1/boards/contoso/jobs") : Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting))));

        var result = await Greenhouse(provider, Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.FAILED, result.State);
        Assert.Equal("Board contoso redirected to another address (elsewhere.example.net), which was not followed", Assert.Single(result.Problems).ToString());
        Assert.Equal("boards-api.greenhouse.io", Assert.Single(provider.Requested).Host);
    }

    [Fact]
    public async Task ARedirectOnTheHostThatWasAsked_IsFollowed_AlsoWhenItIsWrittenAsAPath()
    {
        var provider = Answering(address => address.AbsolutePath switch
        {
            "/v1/boards/contoso/jobs" => Redirect("https://BOARDS-API.greenhouse.io/v2/boards/contoso/jobs?content=true"),
            "/v2/boards/contoso/jobs" => Redirect("/v3/boards/contoso/jobs?content=true"),
            _ => Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting)))
        });

        var result = await Greenhouse(provider, Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Single(result.Postings);
        Assert.Equal(["/v1/boards/contoso/jobs", "/v2/boards/contoso/jobs", "/v3/boards/contoso/jobs"], provider.Requested.Select(address => address.AbsolutePath));
    }

    [Theory]
    [InlineData("http://boards-api.greenhouse.io/v1/boards/contoso/jobs", "redirected to another address (boards-api.greenhouse.io), which was not followed")]
    [InlineData("https://boards-api.greenhouse.io.example.net/v1/boards/contoso/jobs", "redirected to another address (boards-api.greenhouse.io.example.net), which was not followed")]
    public async Task ARedirectThatLeavesTheHostOrItsProtection_IsNotFollowed(string target, string reason)
    {
        var provider = Answering(_ => Redirect(target));

        var result = await Greenhouse(provider, Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal($"Board contoso {reason}", Assert.Single(result.Problems).ToString());
        Assert.Single(provider.Requested);
    }

    [Fact]
    public async Task RedirectsWithoutEnd_AreGivenUp_AndARedirectThatDoesNotSayWhereToIsAProblem()
    {
        var circling = Answering(address => Redirect(address.AbsolutePath + "x"));
        var nowhere = Answering(_ => new HttpResponseMessage(HttpStatusCode.MovedPermanently));

        var circled = await Greenhouse(circling, Boards("contoso")).SearchAsync(Search, CancellationToken.None);
        var lost = await Greenhouse(nowhere, Boards("contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal("Board contoso redirected too many times", Assert.Single(circled.Problems).ToString());
        Assert.Equal(JobSourceHttp.MaxRedirects + 1, circling.Requested.Count);
        Assert.Equal("Board contoso answered 301 without saying where to", Assert.Single(lost.Problems).ToString());
    }

    [Fact]
    public async Task CancellingTheSearch_EndsIt_AndIsNotABoardsProblem()
    {
        var provider = new Provider(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Json("{}");
        });
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Greenhouse(provider, Boards("contoso", "fabrikam")).SearchAsync(Search, cancelled.Token));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("..")]
    [InlineData("contoso?content=false")]
    [InlineData("con toso")]
    [InlineData("contoso#x")]
    [InlineData("-contoso")]
    [InlineData("contoso.example.net")]
    public async Task ANameThatIsNoBoardName_IsNotAsked_AndTheResultSaysSo(string token)
    {
        var provider = Answering(_ => Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting))));

        var result = await Greenhouse(provider, Boards(token, "contoso")).SearchAsync(Search, CancellationToken.None);

        Assert.Equal($"Board {token} is not a board name, so it was not asked", Assert.Single(result.Problems).ToString());
        Assert.Equal("/v1/boards/contoso/jobs", Assert.Single(provider.Requested).AbsolutePath);
        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.False(JobSourceOptions.IsBoardName(token));
    }

    [Theory]
    [InlineData("contoso")]
    [InlineData("Contoso-Labs_2")]
    [InlineData("n26")]
    public void TheNamesBoardsHave_AreBoardNames(string token) => Assert.True(JobSourceOptions.IsBoardName(token));

    [Fact]
    public async Task WithoutABoard_TheSourceHasNothingToAsk_AndAsksNothing()
    {
        var provider = Answering(_ => Json("{}"));

        var result = await Greenhouse(provider, new JobSourceOptions()).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.DISABLED, result.State);
        Assert.Equal("Nothing to ask: no Greenhouse board is configured (Discovery:Greenhouse:Boards)", Assert.Single(result.Problems).ToString());
        Assert.Empty(provider.Requested);
    }

    [Fact]
    public async Task BoardsAreAskedSideBySide_AtMostSoManyAtATime_AndTheirPostingsKeepTheOrderOfTheBoards()
    {
        var tokens = Enumerable.Range(1, 9).Select(number => $"board{number}").ToArray();
        var inFlight = 0;
        var most = 0;
        var provider = new Provider(async (request, token) =>
        {
            var now = Interlocked.Increment(ref inFlight);
            int seen;
            while ((seen = Volatile.Read(ref most)) < now && Interlocked.CompareExchange(ref most, now, seen) != seen) { }
            // The later a board stands in the list, the sooner it answers.
            var board = BoardOf(request.RequestUri!);
            await Task.Delay((tokens.Length - Array.IndexOf(tokens, board)) * 20, token);
            Interlocked.Decrement(ref inFlight);
            return Json(GreenhouseBoard(GreenhouseJob(1, "Backend Engineer", BackendPosting)));
        });

        var result = await Greenhouse(provider, Boards(tokens) with { MaxConcurrentRequests = 3 }).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(3, most);
        Assert.Equal(tokens.Select(token => $"{token} GmbH"), result.Postings.Select(posting => posting.Company));
        Assert.Equal((9, 9), (result.Asked, result.Answered));
    }

    // ---- Lever

    private static string LeverPosting(object? description = null, object? lists = null, object? additional = null, object? createdAt = null) => JsonSerializer.Serialize(new object[]
    {
        new
        {
            id = "a1b2c3",
            text = " Backend Engineer ",
            hostedUrl = "https://jobs.example.com/contoso/a1b2c3",
            createdAt,
            categories = new { location = " Dublin, Ireland ", team = "Platform", commitment = "Full-time", allLocations = new[] { "Dublin, Ireland" } },
            descriptionPlain = "You build APIs with C#, said plainly.",
            description,
            lists,
            additionalPlain = "We do not provide visa sponsorship, said plainly.",
            additional
        }
    });

    [Fact]
    public async Task Lever_PutsTheDescriptionTheListsAndTheClosingTextTogether_InTheOrderOfThePage_WithTheirLines()
    {
        var created = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        var provider = Answering(_ => Json(LeverPosting(
            description: "<div>You build <b>APIs</b> with C#.</div><div><br></div><div>The team is in Dublin.</div>",
            lists: new object[] { new { text = "What we offer", content = "<li>Relocation</li><li>Pension</li>" }, new { text = "Requirements", content = "<li>C#</li>" } },
            additional: "<div>We do not provide visa sponsorship.</div>",
            createdAt: created.ToUnixTimeMilliseconds())));

        var result = await Lever(provider, "contoso").SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Equal("https://api.lever.co/v0/postings/contoso?mode=json", Assert.Single(provider.Requested).AbsoluteUri);
        var posting = Assert.Single(result.Postings);
        Assert.Equal(("contoso/a1b2c3", "Backend Engineer", "contoso Ltd", "Dublin, Ireland", "Lever", "https://jobs.example.com/contoso/a1b2c3"),
            (posting.ExternalId, posting.Title, posting.Company, posting.Location, posting.Source, posting.Url));
        var listing = Assert.Single(result.Listings);
        Assert.Equal(("contoso", "contoso/a1b2c3"), (listing.Scope, Assert.Single(listing.ExternalIds)));
        // The closing text is part of the posting: here it is where the posting refuses sponsorship. Nothing stands twice.
        Assert.Equal("You build APIs with C#.\nThe team is in Dublin.\nWhat we offer\n- Relocation\n- Pension\nRequirements\n- C#\nWe do not provide visa sponsorship.", posting.Description);
        Assert.Equal(["Dublin, Ireland", "Platform", "Full-time"], posting.Tags);
        Assert.Equal(created, posting.PostedAt);
    }

    [Theory]
    [InlineData(-5L)]
    // After the year 9999.
    [InlineData(99_999_999_999_999_999L)]
    public async Task Lever_ReadsThePlainText_WhereThereIsNoMarkup_AndADateThatIsNoneIsNoDate(long createdAt)
    {
        var provider = Answering(_ => Json(LeverPosting(createdAt: createdAt)));

        var posting = Assert.Single((await Lever(provider, "contoso").SearchAsync(Search, CancellationToken.None)).Postings);

        Assert.Equal("You build APIs with C#, said plainly.\nWe do not provide visa sponsorship, said plainly.", posting.Description);
        Assert.Null(posting.PostedAt);
    }

    [Theory]
    [InlineData("{}", "gave an answer without a list of postings")]
    [InlineData("""{"ok": false, "error": "Document not found"}""", "gave an answer without a list of postings")]
    [InlineData("not json", "gave an answer that is not JSON")]
    public async Task Lever_AnAnswerThatIsNoListOfPostings_IsAProblem(string answer, string reason)
    {
        var result = await Lever(Answering(address => address.AbsolutePath.EndsWith("/odd") ? Json(answer) : Json(LeverPosting(description: "<div>C#</div>"))), "odd", "contoso").SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal($"Account odd {reason}", Assert.Single(result.Problems).ToString());
        Assert.Single(result.Postings);
    }

    [Fact]
    public async Task Lever_ReadsEveryPosting_KeepsThoseWorthReadingFurther_AndAnEntryWithoutATextIsNoPosting()
    {
        var provider = Answering(_ => Json(JsonSerializer.Serialize(new object[]
        {
            new { id = "b1", text = "Backend Engineer", hostedUrl = "https://jobs.example.com/contoso/b1", categories = new { location = "Dublin, Ireland" }, descriptionPlain = "You build APIs with C#." },
            // Neither a role the search looks for nor a skill: read, and not kept.
            new { id = "o1", text = "Office Manager", hostedUrl = "https://jobs.example.com/contoso/o1", categories = new { location = "Dublin, Ireland" }, descriptionPlain = "You look after our Dublin office." },
            // No text: no posting, although it stands on the board.
            new { id = "e1", text = "Backend Engineer", hostedUrl = "https://jobs.example.com/contoso/e1", categories = new { location = "Dublin, Ireland" }, descriptionPlain = "" }
        })));

        var result = await Lever(provider, "contoso").SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Equal("contoso/b1", Assert.Single(result.Postings).ExternalId);
        Assert.Equal(2, result.PostingsRead);
        Assert.Equal(["contoso/b1", "contoso/e1", "contoso/o1"], Assert.Single(result.Listings).ExternalIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Lever_WithoutAnAccount_HasNothingToAsk_AndANameThatIsNoneIsNotAsked()
    {
        var provider = Answering(_ => Json("[]"));

        var none = await Lever(provider).SearchAsync(Search, CancellationToken.None);
        var odd = await Lever(provider, "a/b").SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.DISABLED, none.State);
        Assert.Equal("Nothing to ask: no Lever account is configured (Discovery:Lever:Accounts)", Assert.Single(none.Problems).ToString());
        Assert.Equal("Account a/b is not an account name, so it was not asked", Assert.Single(odd.Problems).ToString());
        Assert.Empty(provider.Requested);
    }

    // ---- Arbeitnow

    private static string ArbeitnowPage(params object[] jobs) => JsonSerializer.Serialize(new { data = jobs, links = new { next = (string?)null }, meta = new { current_page = 1 } });

    private static object ArbeitnowJob(string slug, string title = "Backend Engineer", string? company = "Contoso GmbH", string location = "Berlin", bool remote = false, object? createdAt = null,
        string description = "<p>C# and Azure.</p><ul><li>Visa sponsorship</li></ul>", object?[]? tags = null) => new
    {
        slug,
        title,
        company_name = company,
        url = $"https://jobs.example.com/{slug}",
        description,
        location,
        remote,
        tags = tags ?? new object?[] { "backend", null, 5, "c#" },
        created_at = createdAt
    };

    private static int PageOf(Uri address) => int.Parse(address.Query.Split('=')[1]);

    [Fact]
    public async Task Arbeitnow_ReadsPageAfterPage_UntilAPageIsEmpty()
    {
        var created = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        var provider = Answering(address => PageOf(address) switch
        {
            1 => Json(ArbeitnowPage(ArbeitnowJob("one", remote: true, createdAt: created.ToUnixTimeSeconds()), ArbeitnowJob("cook", title: "Cook"))),
            2 => Json(ArbeitnowPage(ArbeitnowJob("two", company: " ", location: "", remote: true, createdAt: "soon"), ArbeitnowJob("three", location: " Hamburg "))),
            _ => Json(ArbeitnowPage())
        });

        var result = await Arbeitnow(provider).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Equal((3, 3, 4), (result.Asked, result.Answered, result.PostingsRead));
        Assert.Equal(["https://www.arbeitnow.com/api/job-board-api?page=1", "https://www.arbeitnow.com/api/job-board-api?page=2", "https://www.arbeitnow.com/api/job-board-api?page=3"],
            provider.Requested.Select(address => address.AbsoluteUri));
        Assert.Equal(["one", "cook", "two", "three"], result.Postings.Select(posting => posting.ExternalId));
        // The board was read to its end (page 3 is empty), so it says everything it lists.
        var listing = Assert.Single(result.Listings);
        Assert.Equal("", listing.Scope);
        Assert.Equal(["cook", "one", "three", "two"], listing.ExternalIds.Order(StringComparer.Ordinal));
        var first = result.Postings[0];
        Assert.Equal(("Contoso GmbH", "Berlin (Remote)", "Arbeitnow", "https://jobs.example.com/one"), (first.Company, first.Location, first.Source, first.Url));
        Assert.Equal("C# and Azure.\n- Visa sponsorship", first.Description);
        Assert.Equal(["backend", "c#"], first.Tags);
        Assert.Equal(created, first.PostedAt);
        Assert.Equal(("Unknown company", "Remote"), (result.Postings[2].Company, result.Postings[2].Location));
        Assert.Null(result.Postings[2].PostedAt);
        Assert.Equal("Hamburg", result.Postings[3].Location);
    }

    [Fact]
    public async Task Arbeitnow_ReadsNoMorePagesThanItIsToldTo_AndSaysThatThePagesAfterThemWereNotRead()
    {
        var provider = Answering(address => Json(ArbeitnowPage(ArbeitnowJob($"job{PageOf(address)}"))));

        var result = await Arbeitnow(provider, pages: 2).SearchAsync(Search, CancellationToken.None);

        Assert.Equal((2, 2), (result.Asked, result.Answered));
        Assert.Equal(2, provider.Requested.Count);
        Assert.Equal(["job1", "job2"], result.Postings.Select(posting => posting.ExternalId));
        // Review 4: this was "OK", a source read in full. The board goes on beyond the pages that were read, so the
        // source was read in part, and the reason is given.
        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal("Pages after page 2 were not read (Discovery:Arbeitnow:MaxPages)", Assert.Single(result.Problems).ToString());
        // Of a posting that is not on the pages that were read, it is not known whether it is still listed.
        Assert.Empty(result.Listings);
    }

    [Fact]
    public async Task Arbeitnow_APageThatFails_EndsTheReading_AndTheResultSaysWhatWasRead()
    {
        var provider = Answering(address => PageOf(address) == 2 ? Json("Bad gateway", HttpStatusCode.BadGateway) : Json(ArbeitnowPage(ArbeitnowJob($"job{PageOf(address)}"))));

        var result = await Arbeitnow(provider).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal((2, 1), (result.Asked, result.Answered));
        Assert.Equal("job1", Assert.Single(result.Postings).ExternalId);
        Assert.Equal("Page 2 answered 502", Assert.Single(result.Problems).ToString());
        // What the board holds after the page that failed is not known, and is not asked for.
        Assert.Equal(2, provider.Requested.Count);
        Assert.Empty(result.Listings);
    }

    [Fact]
    public async Task Arbeitnow_APageThatIsNotFound_IsAProblem_AndNotTheEndOfTheBoard()
    {
        // The board answers a page after its end with an empty list. A page that is not found is a fault, and the
        // postings after it may still be listed. Review 4: this was taken for the end of the board, which would have
        // marked every job of the later pages as no longer listed.
        var provider = Answering(address => PageOf(address) == 3 ? Json("{}", HttpStatusCode.NotFound) : Json(ArbeitnowPage(ArbeitnowJob($"job{PageOf(address)}"))));

        var result = await Arbeitnow(provider).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal((3, 2), (result.Asked, result.Answered));
        Assert.Equal("Page 3 was not found (404)", Assert.Single(result.Problems).ToString());
        Assert.Equal(["job1", "job2"], result.Postings.Select(posting => posting.ExternalId));
        Assert.Empty(result.Listings);
        Assert.Equal(3, provider.Requested.Count);
    }

    [Fact]
    public async Task Arbeitnow_ABoardThatEndsOnTheLastPageThatMayBeRead_IsReadToItsEnd_OnlyWhenAnEmptyPageSaysSo()
    {
        // Two pages of postings and a third that is empty: with three pages to read the end is seen, with two it is not.
        var provider = Answering(address => PageOf(address) <= 2 ? Json(ArbeitnowPage(ArbeitnowJob($"job{PageOf(address)}"))) : Json(ArbeitnowPage()));

        var three = await Arbeitnow(provider, pages: 3).SearchAsync(Search, CancellationToken.None);
        var two = await Arbeitnow(provider, pages: 2).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, three.State);
        Assert.Empty(three.Problems);
        Assert.Equal(["job1", "job2"], Assert.Single(three.Listings).ExternalIds.Order(StringComparer.Ordinal));
        Assert.Equal(JobSourceState.PARTIAL, two.State);
        Assert.Empty(two.Listings);
    }

    [Fact]
    public async Task Arbeitnow_KeepsThePostingsWorthReadingFurther_AndANumberThatIsNoDateIsNoDate()
    {
        var provider = Answering(address => PageOf(address) == 1
            ? Json(ArbeitnowPage(
                // After the year 9999, and before 1970.
                ArbeitnowJob("late", createdAt: 99_999_999_999_999L),
                ArbeitnowJob("early", createdAt: -5),
                // Neither a role the search looks for nor a skill: read, and not kept.
                ArbeitnowJob("cook", title: "Cook", description: "<p>You cook for our guests.</p>", tags: ["kitchen"])))
            : Json(ArbeitnowPage()));

        var result = await Arbeitnow(provider).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.OK, result.State);
        Assert.Equal(["late", "early"], result.Postings.Select(posting => posting.ExternalId));
        Assert.All(result.Postings, posting => Assert.Null(posting.PostedAt));
        Assert.Equal(3, result.PostingsRead);
    }

    [Fact]
    public async Task Arbeitnow_CancellingTheSearch_EndsIt_AndIsNotAProblemOfAPage()
    {
        var provider = new Provider(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Json("{}");
        });
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Arbeitnow(provider).SearchAsync(Search, cancelled.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Page 1 was not found (404)")]
    [InlineData(HttpStatusCode.TooManyRequests, "Page 1 answered 429")]
    public async Task Arbeitnow_WhenTheFirstPageFails_TheSourceFailed(HttpStatusCode status, string problem)
    {
        var result = await Arbeitnow(Answering(_ => Json("{}", status))).SearchAsync(Search, CancellationToken.None);

        Assert.Equal(JobSourceState.FAILED, result.State);
        Assert.Equal(problem, Assert.Single(result.Problems).ToString());
    }

    [Fact]
    public async Task Arbeitnow_AnAnswerWithoutAListOfJobs_IsAProblem_AndWithNoPageToReadThereIsNothingToAsk()
    {
        var provider = Answering(_ => Json("""{"message": "Too many requests"}"""));

        var odd = await Arbeitnow(provider).SearchAsync(Search, CancellationToken.None);
        var off = await Arbeitnow(provider, pages: 0).SearchAsync(Search, CancellationToken.None);

        Assert.Equal("Page 1 gave an answer without a list of jobs", Assert.Single(odd.Problems).ToString());
        Assert.Equal(JobSourceState.DISABLED, off.State);
        Assert.Equal("Nothing to ask: no page of Arbeitnow is to be read (Discovery:Arbeitnow:MaxPages)", Assert.Single(off.Problems).ToString());
        Assert.Single(provider.Requested);
    }

    // ---- What the sources are told to ask

    [Fact]
    public void TheOptions_AreKeptWithinTheirBounds_AndEachBoardIsAskedOnce()
    {
        var options = new JobSourceOptions
        {
            GreenhouseBoards = [new CareerBoard(" Contoso ", " contoso "), new CareerBoard("Again", "CONTOSO"), new CareerBoard("", "fabrikam"), new CareerBoard("Nameless", " "), new CareerBoard("Odd", "a/b")],
            LeverAccounts = Enumerable.Range(1, 250).Select(number => new CareerBoard($"Company {number}", $"account{number}")).ToList(),
            ArbeitnowMaxPages = 500,
            MaxResponseBytes = 1,
            MaxConcurrentRequests = 0,
            RequestTimeoutSeconds = 100_000
        }.Normalized();

        // A board without a name of its employer goes by its own; a name that is no board name stays, to be reported.
        Assert.Equal([new CareerBoard("Contoso", "contoso"), new CareerBoard("fabrikam", "fabrikam"), new CareerBoard("Odd", "a/b")], options.GreenhouseBoards);
        Assert.Equal(JobSourceOptions.MaxBoardsPerSource, options.LeverAccounts.Count);
        Assert.Equal((20, 64 * 1024, 1, 120), (options.ArbeitnowMaxPages, options.MaxResponseBytes, options.MaxConcurrentRequests, options.RequestTimeoutSeconds));
        Assert.Equal(TimeSpan.FromSeconds(120), options.RequestTimeout);
        // And the other end of each bound.
        var other = new JobSourceOptions { ArbeitnowMaxPages = -3, MaxResponseBytes = long.MaxValue, MaxConcurrentRequests = 100, RequestTimeoutSeconds = 1 }.Normalized();
        Assert.Equal((0, 256L * 1024 * 1024, 16, 5), (other.ArbeitnowMaxPages, other.MaxResponseBytes, other.MaxConcurrentRequests, other.RequestTimeoutSeconds));
    }

    [Fact]
    public void WithoutConfiguration_NoBoardIsAsked_AndTheLimitsAreTheStandardOnes()
    {
        var options = new JobSourceOptions().Normalized();

        Assert.Empty(options.GreenhouseBoards);
        Assert.Empty(options.LeverAccounts);
        Assert.Equal((5, 32L * 1024 * 1024, 4, 30), (options.ArbeitnowMaxPages, options.MaxResponseBytes, options.MaxConcurrentRequests, options.RequestTimeoutSeconds));
    }

    [Theory]
    [InlineData("https://boards.example.com/jobs/1", "https://boards.example.com/jobs/1")]
    [InlineData("  HTTP://boards.example.com/jobs/1 ", "HTTP://boards.example.com/jobs/1")]
    [InlineData("mailto:jobs@example.com", null)]
    [InlineData("data:text/html,<script>alert(1)</script>", null)]
    [InlineData("//boards.example.com/jobs/1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void OnlyAWholeWebAddress_IsTakenForTheAddressOfAPosting(string? given, string? expected) => Assert.Equal(expected, JobSourceHttp.WebAddress(given));
}
