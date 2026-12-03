using System.Diagnostics;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// Phase 2, step 2.5: the text of a posting keeps its lines. A paragraph, a heading and a list item stand on a line
/// of their own, so that what a posting says by its form can still be read.
/// </summary>
public sealed class PostingTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Paragraphs_Headings_AndListItems_EachStandOnALineOfTheirOwn()
    {
        var text = PostingText.FromHtml("<div><h2>About the role</h2><p>You build services with <b>C#</b>, Azure and .NET.</p><h3>Benefits</h3><ul><li>Visa sponsorship</li><li>Pension</li></ul><p>Apply now.</p></div>");

        Assert.Equal("About the role\nYou build services with C#, Azure and .NET.\nBenefits\n- Visa sponsorship\n- Pension\nApply now.", text);
    }

    [Theory]
    // A paragraph inside an item is the item.
    [InlineData("<ul><li><p>Visa sponsorship</p></li><li><p>Pension</p></li></ul>", "- Visa sponsorship\n- Pension")]
    // After the list, the text is text again.
    [InlineData("<ul><li><p>Visa sponsorship</p></li></ul><p>Apply now.</p>", "- Visa sponsorship\nApply now.")]
    // A line break breaks the line, however it is written.
    [InlineData("First line<br>second line<BR/>third line<br />fourth", "First line\nsecond line\nthird line\nfourth")]
    // A list in a list.
    [InlineData("<ul><li>Benefits<ul><li>Visa sponsorship</li></ul></li><li>Pension</li></ul>", "- Benefits\n- Visa sponsorship\n- Pension")]
    // Numbered items are items.
    [InlineData("<ol><li>Apply</li><li>Interview</li></ol>", "- Apply\n- Interview")]
    // Tags with attributes, in any case.
    [InlineData("<P class=\"intro\" style=\"margin:0\">Hello</P><LI data-x=\"1\">Item</LI>", "Hello\n- Item")]
    // A table row is a line.
    [InlineData("<table><tr><td>Visa sponsorship</td><td>No</td></tr><tr><td>Pension</td><td>Yes</td></tr></table>", "Visa sponsorship No\nPension Yes")]
    public void TheFormsOfMarkup_AreReadAsLines(string html, string expected)
    {
        Assert.Equal(expected, PostingText.FromHtml(html));
    }

    [Fact]
    public void MarkupThatArrivesEscaped_IsReadAsMarkup_AndItsEntitiesAsCharacters()
    {
        // As one provider gives the text of a posting: the markup itself is escaped.
        var escaped = "&lt;p&gt;Fish &amp;amp; chips, R&amp;amp;D&amp;nbsp;team.&lt;/p&gt;&lt;ul&gt;&lt;li&gt;Visa sponsorship&lt;/li&gt;&lt;/ul&gt;";

        Assert.Equal("Fish & chips, R&D team.\n- Visa sponsorship", PostingText.FromHtml(escaped));
        // Markup that writes a tag as text keeps it as text: only a text without any markup is unescaped first.
        Assert.Equal("You write <div> elements by hand.", PostingText.FromHtml("<p>You write &lt;div&gt; elements by hand.</p>"));
    }

    [Fact]
    public void TextThatIsNotMarkup_KeepsItsLines_AndWhatLooksLikeATagButIsNoneStays()
    {
        Assert.Equal("First line\nSecond line", PostingText.FromHtml("  First line  \r\n\r\n   Second   line "));
        Assert.Equal("Teams of < 10 people, where a > b.", PostingText.FromHtml("Teams of < 10 people, where a > b."));
        Assert.Equal("Fish & chips", PostingText.FromHtml("Fish &amp; chips"));
    }

    [Fact]
    public void WhatAPageCarriesAndDoesNotShow_IsNotText()
    {
        var text = PostingText.FromHtml("<p>Shown.</p><script>var x = '<p>We sponsor visas.</p>';</script><style>p { color: red; }</style><!-- We sponsor visas. --><template><p>Hidden</p></template><p>Also shown.</p>");

        Assert.Equal("Shown.\nAlso shown.", text);
        // A comment ends where it says it ends, not at the next closing tag.
        Assert.Equal("Shown.\nAlso shown.", PostingText.FromHtml("<p>Shown.</p><!-- a note --><p>Also shown.</p>"));
    }

    [Fact]
    public void WhatIsNeverClosed_HidesEverythingAfterIt()
    {
        Assert.Equal("Shown.", PostingText.FromHtml("<p>Shown.</p><script>var x = 1; <p>We sponsor visas.</p>"));
        Assert.Equal("Shown.", PostingText.FromHtml("<p>Shown.</p><!-- <p>We sponsor visas.</p>"));
    }

    [Theory]
    [InlineData("We offer<span>visa sponsorship</span>for this role.", "We offer visa sponsorship for this role.")]
    [InlineData("<b>C#</b>, <i>Azure</i> ; <a href=\"https://example.com\">more</a> .", "C#, Azure; more.")]
    [InlineData("Experience with <code>.NET</code> and <em>C#</em> (<strong>required</strong> ).", "Experience with .NET and C# (required).")]
    [InlineData("Zero\u200Bwidth and soft\u00ADhyphen and no\u00A0break", "Zerowidth and softhyphen and no break")]
    // The blank after the mark of an item stays, also before a mark that closes.
    [InlineData("<ul><li>; or both</li></ul>", "- ; or both")]
    public void WhatInlineMarkupLeavesBehind_IsTidied(string html, string expected)
    {
        Assert.Equal(expected, PostingText.FromHtml(html));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    [InlineData("<p></p><ul><li></li></ul><br>")]
    public void NothingToRead_IsAnEmptyText(string? html)
    {
        Assert.Equal("", PostingText.FromHtml(html));
    }

    [Theory]
    [InlineData("<li")]
    [InlineData("<script>")]
    [InlineData("<p class=\"")]
    [InlineData("<!--")]
    [InlineData("</")]
    [InlineData("<<<<")]
    [InlineData("<a <b <c ")]
    public void MarkupMadeToKeepTheRulesBusy_IsReadInTimeThatItsLengthExplains(string piece)
    {
        var html = string.Concat(Enumerable.Repeat(piece, 300_000 / piece.Length)) + "<p>We sponsor visas.</p>";
        var watch = Stopwatch.StartNew();

        PostingText.FromHtml(html);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
    }

    [Theory]
    // Under a heading of what is offered, an item is an offer; under one of what is not, a refusal.
    [InlineData("<p>We build payment services.</p><h3>Benefits</h3><ul><li>Visa sponsorship</li><li>Pension</li></ul>", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("<p>We build payment services.</p><h3>What we don't offer</h3><ul><li>Visa sponsorship</li><li>A company car</li></ul>", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("<p>We build payment services.</p><h3>Your tasks</h3><ul><li>Visa sponsorship for clients</li><li>Payroll</li></ul>", SponsorshipStatus.UNKNOWN)]
    public void WithItsLines_APostingSaysByItsFormWhatItMeans(string html, SponsorshipStatus expected)
    {
        var evidence = SponsorshipClassifier.Classify("Backend Engineer", PostingText.FromHtml(html), "Berlin, Germany", "Fake", null, Now);

        Assert.Equal(expected, evidence.Status);
    }

    [Fact]
    public void RunTogetherIntoOneLine_TheSameTextSaysLess_WhichIsWhyTheLinesAreKept()
    {
        // What the sources stored before this step: every tag a blank, all of it one line.
        var oneLine = "We build payment services. Benefits Visa sponsorship Pension";

        Assert.Equal(SponsorshipStatus.UNKNOWN, SponsorshipClassifier.Classify("Backend Engineer", oneLine, "Berlin, Germany", "Fake", null, Now).Status);
    }
}