using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>
/// Phase 2, step 2.6: a job knows which posting it is. Two addresses that differ only in what does not name a
/// posting are the same address, a job knows the name its posting has at its source, and whether the source still
/// listed the posting when it was last read in full.
/// </summary>
public sealed class JobIdentityTests
{
    private static readonly DateTimeOffset Morning = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("https://boards.example.com/contoso/jobs/4001", "https://boards.example.com/contoso/jobs/4001")]
    // The scheme, the case of the host, a default port, a slash at the end and a fragment do not name the posting.
    [InlineData("HTTP://Boards.Example.COM:80/contoso/jobs/4001/#apply", "https://boards.example.com/contoso/jobs/4001")]
    [InlineData("https://boards.example.com:443/contoso/jobs/4001", "https://boards.example.com/contoso/jobs/4001")]
    // Neither do parameters that say where a visitor came from, nor the order of the others.
    [InlineData("https://jobs.example.com/view?utm_source=linkedin&lang=en&gh_src=abc&id=7&UTM_Campaign=x&fbclid=1", "https://jobs.example.com/view?id=7&lang=en")]
    [InlineData("  https://jobs.example.com/a?  ", "https://jobs.example.com/a")]
    // A port that is not the default one is part of the address.
    [InlineData("https://jobs.example.com:8443/a", "https://jobs.example.com:8443/a")]
    public void AnAddress_IsComparedWithoutWhatDoesNotNameThePosting(string url, string canonical)
    {
        Assert.Equal(canonical, JobUrl.Canonical(url));
    }

    [Theory]
    [InlineData("https://jobs.example.com/a?id=1", "https://jobs.example.com/a?id=2")]
    // A parameter that could name a posting at some site is kept: two postings are rather kept apart than merged.
    [InlineData("https://jobs.example.com/a?ref=1", "https://jobs.example.com/a")]
    [InlineData("https://jobs.example.com/a?src=team", "https://jobs.example.com/a")]
    // The path may be written in its own case at a site, and is not made one.
    [InlineData("https://jobs.example.com/Job/ABC", "https://jobs.example.com/job/abc")]
    [InlineData("https://jobs.example.com/a", "https://jobs.example.org/a")]
    public void AddressesThatNameAnotherPosting_AreNotTheSame(string first, string second)
    {
        Assert.False(JobUrl.Same(first, second));
    }

    [Fact]
    public void AddressesThatDifferOnlyInWhatDoesNotNameThePosting_AreTheSame()
    {
        Assert.True(JobUrl.Same("http://jobs.example.com/a/", "https://JOBS.example.com/a?utm_medium=email#top"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("jobs.example.com/a")]
    [InlineData("/jobs/a")]
    [InlineData("ftp://jobs.example.com/a")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:jobs@example.com")]
    [InlineData("file:///C:/jobs/a.html")]
    public void WhatIsNoWebAddress_IsNoAddressOfAPosting_AndNamesNone(string? url)
    {
        Assert.False(JobUrl.IsWebAddress(url));
        Assert.Null(JobUrl.Canonical(url));
        // An address that is no web address is not the same as itself: it names no posting.
        Assert.False(JobUrl.Same(url, url));
    }

    [Fact]
    public void AJob_IsCreatedWithAWebAddressOrNone_AndNothingElseIsTakenForOne()
    {
        var withAddress = Job.Create("Backend Engineer", "Contoso", "Berlin", "Manual", "  https://careers.example.com/jobs/1  ", "C#");
        var withNone = Job.Create("Backend Engineer", "Contoso", "Berlin", "Manual", "   ", "C#");
        var refused = Assert.Throws<ArgumentException>(() => Job.Create("Backend Engineer", "Contoso", "Berlin", "Manual", "javascript:alert(1)", "C#"));

        Assert.Equal("https://careers.example.com/jobs/1", withAddress.Url);
        Assert.Null(withNone.Url);
        Assert.StartsWith(Job.InvalidUrlMessage, refused.Message);
        // A job that was added by hand knows nothing of a source.
        Assert.Equal((null, null, null, null), (withAddress.ExternalId, withAddress.PostedAt, withAddress.LastSeenAt, withAddress.LastCheckedAt));
        Assert.False(withAddress.NoLongerListed());
    }

    [Fact]
    public void WhatASearchFindsOut_IsRecorded_AndATimeNeverGoesBack()
    {
        var job = Job.Create("Backend Engineer", "Contoso", "Berlin", "Greenhouse", "https://boards.example.com/contoso/jobs/1", "C#");
        var posted = Morning.AddDays(-10);

        var seen = job.Sighted(Morning, Morning, " contoso/1 ", posted);
        var earlier = seen.Sighted(Morning.AddDays(-1), Morning.AddDays(-1), "contoso/9", null);
        var nothingNew = seen.Sighted(null, null);

        Assert.Equal(("contoso/1", posted, Morning, Morning), (seen.ExternalId, seen.PostedAt, seen.LastSeenAt, seen.LastCheckedAt));
        // This is no change of the job itself.
        Assert.Equal(job.UpdatedAt, seen.UpdatedAt);
        // An earlier time does not replace a later one, a name that is known stays, and a date that is known is not replaced by nothing.
        Assert.Equal(("contoso/1", posted, Morning, Morning), (earlier.ExternalId, earlier.PostedAt, earlier.LastSeenAt, earlier.LastCheckedAt));
        Assert.Same(seen, nothingNew);
        Assert.Same(seen, seen.Sighted(Morning, Morning, "contoso/1", posted));
        // A name of blanks is no name.
        Assert.Null(job.Sighted(Morning, null, "  ").ExternalId);
    }

    [Fact]
    public void APostingThatItsBoardNoLongerListed_IsMarked_UntilItIsListedAgain()
    {
        var listed = Job.Create("Backend Engineer", "Contoso", "Berlin", "Greenhouse", "https://boards.example.com/contoso/jobs/1", "C#").Sighted(Morning, Morning, "contoso/1");

        // The board was read in full a day later, and did not list it.
        var gone = listed.Sighted(null, Morning.AddDays(1));
        // Two days later it was listed again.
        var back = gone.Sighted(Morning.AddDays(2), Morning.AddDays(2));

        Assert.False(listed.NoLongerListed());
        Assert.True(gone.NoLongerListed());
        Assert.Equal(Morning, gone.LastSeenAt);
        Assert.False(back.NoLongerListed());
        // Read in part, a board says nothing of a posting that is missing: no time of a full read, no mark.
        Assert.False(listed.Sighted(null, null).NoLongerListed());
        Assert.False(Job.Create("Backend Engineer", "Contoso", "Berlin", "Arbeitnow", "https://jobs.example.com/1", "C#").Sighted(Morning, null, "backend-1").NoLongerListed());
    }
}
