using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

public sealed class ResumeTextExtractorTests
{
    private static ExtractedResumeText Extract(params string[] paragraphs) =>
        ResumeTextExtractor.Extract(ResumeTextExtractor.ReadLines(paragraphs));

    private static IEnumerable<string> Of(ExtractedResumeText extracted, string factType) =>
        extracted.Items.Where(i => i.FactType == factType).Select(i => i.Text);

    [Fact]
    public void ReadLines_AssignsEachLineToTheSectionAboveIt_AndDropsTheHeadingLines()
    {
        var lines = ResumeTextExtractor.ReadLines(["Jordan Avery", "  SKILLS:  ", "• C#, Azure", "", "Work Experience", "- Built things", "Hobbies", "Chess"]);

        Assert.Equal(
            [
                (0, "Jordan Avery", ResumeTextExtractor.HeaderSection, (string?)null),
                (2, "C#, Azure", ResumeTextExtractor.SkillsSection, "SKILLS"),
                (5, "Built things", ResumeTextExtractor.ExperienceSection, "Work Experience"),
                (7, "Chess", ResumeTextExtractor.OtherSection, "Hobbies")
            ],
            lines.Select(l => (l.Paragraph, l.Text, l.SectionKey, l.SectionTitle)));
    }

    [Fact]
    public void AHeadingWithItsFirstLineOnTheSameLine_StartsTheSection()
    {
        // No heading stands on a line of its own here, so "Skills: ..." is what starts a section.
        var extracted = Extract(
            "Jordan Avery",
            "Skills: C#, ASP.NET Core, Azure, Docker",
            "Kubernetes, Terraform",
            "Education: BSc Computer Science, University of Leeds",
            "Certifications: Azure Developer Associate",
            "Work authorisation: British citizen");

        Assert.Equal(["C#", "ASP.NET Core", "Azure", "Docker", "Kubernetes", "Terraform"], Of(extracted, "SKILL"));
        Assert.Equal(["BSc Computer Science, University of Leeds"], Of(extracted, "EDUCATION"));
        Assert.Equal(["Azure Developer Associate"], Of(extracted, "CERTIFICATION"));
        Assert.Equal(["British citizen"], Of(extracted, "PREFERENCE"));
        Assert.Equal("Skills", extracted.Items[0].Section);
        Assert.Equal("C#, ASP.NET Core, Azure, Docker", extracted.Items[0].Excerpt);
        Assert.Equal(9, extracted.Items.Count);
    }

    [Fact]
    public void ALabelledLineUnderAHeading_NamesThatLineOnly_AndTheSectionGoesOn()
    {
        // Many resumes list the technologies of each job. That line must not turn the jobs below it into skills.
        var lines = ResumeTextExtractor.ReadLines(
        [
            "Experience",
            "Senior Engineer at Contoso, 2021 - Present",
            "Technologies: C#, Azure",
            "Engineer at Fabrikam, 2018 - 2021",
            "Skills: Java",
            "Education",
            "BSc Computer Science, University of Leeds"
        ]);

        Assert.Equal(
            [
                (1, "Senior Engineer at Contoso, 2021 - Present", ResumeTextExtractor.ExperienceSection, "Experience"),
                (2, "C#, Azure", ResumeTextExtractor.SkillsSection, "Technologies"),
                (3, "Engineer at Fabrikam, 2018 - 2021", ResumeTextExtractor.ExperienceSection, "Experience"),
                (4, "Java", ResumeTextExtractor.SkillsSection, "Skills"),
                (6, "BSc Computer Science, University of Leeds", ResumeTextExtractor.EducationSection, "Education")
            ],
            lines.Select(l => (l.Paragraph, l.Text, l.SectionKey, l.SectionTitle!)));

        var extracted = ResumeTextExtractor.Extract(lines);
        Assert.Equal(["C#", "Azure", "Java"], Of(extracted, "SKILL"));
        Assert.Equal(["Senior Engineer at Contoso, 2021 - Present", "Engineer at Fabrikam, 2018 - 2021"], Of(extracted, "EXPERIENCE"));
        Assert.Equal(["BSc Computer Science, University of Leeds"], Of(extracted, "EDUCATION"));
    }

    [Fact]
    public void WordsThatOnlyAppearSomewhere_AreNeverCertificationsOrPreferences()
    {
        var extracted = Extract(
            "Jordan Avery",
            "Senior Engineer",
            "Summary",
            "Azure certified engineer, open to remote work and relocation, AWS Certified Developer",
            "Experience",
            "Worked remotely for UK clients, hybrid from 2022");

        Assert.Empty(Of(extracted, "CERTIFICATION"));
        Assert.Empty(Of(extracted, "PREFERENCE"));
    }

    [Fact]
    public void ALabelInTheSkillsSection_IsNotASkill_AndAnotherHeadingEndsTheSection()
    {
        var extracted = Extract("Skills", "Languages: C#, TypeScript", "Cloud: Azure | AWS", "Languages Known", "English, German", "Interests", "Chess, Hiking");

        Assert.Equal(["C#", "TypeScript", "Azure", "AWS"], extracted.Items.Select(i => i.Text));
        Assert.All(extracted.Items, i => Assert.Equal("SKILL", i.FactType));
        // The evidence is the whole line, label included.
        Assert.Equal("Languages: C#, TypeScript", extracted.Items[0].Excerpt);
    }

    [Fact]
    public void WithoutASkillsSection_ASkillIsProposedOnlyWhereItsNameIsWrittenAsAWord()
    {
        // "Java" is not in "JavaScript", "Git" not in "GitHub", "SQL" not in "MySQL", "REST" not in "restoring".
        var line = "Built web tools in TypeScript and JavaScript, with Python for scripting, on GitHub and MySQL, while restoring old code.";
        var extracted = Extract("Jordan Avery", line);

        Assert.Equal(["TypeScript", "JavaScript", "Python"], extracted.Items.Select(i => i.Text));
        Assert.All(extracted.Items, i => Assert.Equal(("SKILL", 1, line), (i.FactType, i.Paragraph, i.Excerpt)));

        // The name is proposed as the resume spells it.
        Assert.Equal(["c#", "kubernetes"], Extract("Jordan Avery", "worked with kubernetes and c#").Items.Select(i => i.Text));
    }

    [Fact]
    public void ACurrentCompany_NeedsALineThatSaysTheJobIsThePresentOne()
    {
        Assert.Null(Extract("Jordan Avery", "Experience", "Lead Engineer at Contoso Ltd (2019 - 2022)").CurrentCompany);
        // Outside an Experience section the line is not read as a job at all.
        Assert.Null(Extract("Jordan Avery", "Summary", "Lead Engineer at Contoso Ltd (2019 - Present)").CurrentCompany);

        var current = Extract("Jordan Avery", "Experience", "Lead Engineer at Contoso Ltd (2019 - Present)").CurrentCompany;

        Assert.NotNull(current);
        Assert.Equal("Contoso Ltd", current.Text);
        Assert.Equal(2, current.Paragraph);
        Assert.Equal("Experience", current.Section);
        Assert.Equal("Lead Engineer at Contoso Ltd (2019 - Present)", current.Excerpt);
    }

    [Theory]
    [InlineData("Engineer at Contoso 2021 - Present")]
    [InlineData("Engineer at Contoso since 2021, currently leading the platform team")]
    [InlineData("Engineer at Contoso from March 2021 to date")]
    public void ACurrentCompany_EndsWhereTheDatesBegin(string line)
    {
        // A Word resume often has only a tab between the employer and the dates.
        Assert.Equal("Contoso", Extract("Jordan Avery", "Experience", line).CurrentCompany!.Text);
    }

    [Fact]
    public void TheRole_IsTakenFromTheHeader_AndIsNeverAContactLine()
    {
        var extracted = Extract("Jordan Avery", "jordan@example.com | +44 7700 900123", "https://www.linkedin.com/in/jordan-avery", "Senior Backend Engineer", "Skills", "C#");

        Assert.Equal("Jordan Avery", extracted.Name!.Text);
        Assert.Equal("Senior Backend Engineer", extracted.CurrentRole!.Text);
        Assert.Equal(3, extracted.CurrentRole.Paragraph);

        // A resume that opens with a heading has no header to read them from.
        var withoutHeader = Extract("Skills", "C#, Azure");
        Assert.Null(withoutHeader.Name);
        Assert.Null(withoutHeader.CurrentRole);
    }

    [Fact]
    public void FindLinkedInUrl_ReturnsTheAddressAndItsLine()
    {
        var lines = ResumeTextExtractor.ReadLines(["Jordan Avery", "Profile at https://www.linkedin.com/in/jordan-avery-123/, updated monthly", "Skills", "C#"]);

        var url = ResumeTextExtractor.FindLinkedInUrl(lines);

        Assert.NotNull(url);
        Assert.Equal("https://www.linkedin.com/in/jordan-avery-123/", url.Text);
        Assert.Equal(1, url.Paragraph);
        Assert.Equal("Profile at https://www.linkedin.com/in/jordan-avery-123/, updated monthly", url.Excerpt);
        Assert.Null(ResumeTextExtractor.FindLinkedInUrl(ResumeTextExtractor.ReadLines(["Jordan Avery", "https://github.com/jordan-avery"])));
    }

    [Theory]
    [InlineData("  • Built   things - ", "Built things")]
    [InlineData("\tSenior\tEngineer\t", "Senior Engineer")]
    [InlineData("-- C# --", "C#")]
    [InlineData("| | |", "")]
    [InlineData(" - • - ", "")]
    [InlineData(null, "")]
    public void Clean_RemovesBulletsAndExtraSpace_AndCleaningAgainChangesNothing(string? raw, string expected)
    {
        var cleaned = ResumeTextExtractor.Clean(raw);

        Assert.Equal(expected, cleaned);
        Assert.Equal(cleaned, ResumeTextExtractor.Clean(cleaned));
    }

    [Fact]
    public void ALineOfBulletsOrSeparators_IsNoLine()
    {
        Assert.Empty(ResumeTextExtractor.ReadLines(["| | |", " • ", "---", "\t"]));
        Assert.Equal(["C#", "Azure"], Extract("Skills", "| C# | | Azure |", "| | |").Items.Select(i => i.Text));
    }

    [Fact]
    public void ALineBreakInsideAParagraph_StartsANewLine_WithTheSameParagraphNumber()
    {
        // A Word paragraph can hold several lines, and a tab often stands between an employer and the dates.
        var lines = ResumeTextExtractor.ReadLines(new[]
        {
            (0, "Jordan Avery\nSenior Backend Engineer"),
            (4, "Experience"),
            (5, "Engineer at Contoso\t2021 - Present\nBuilt the billing platform\vLed five engineers\r\n")
        });

        Assert.Equal(
            [(0, "Jordan Avery"), (0, "Senior Backend Engineer"), (5, "Engineer at Contoso 2021 - Present"), (5, "Built the billing platform"), (5, "Led five engineers")],
            lines.Select(l => (l.Paragraph, l.Text)));

        var extracted = ResumeTextExtractor.Extract(lines);
        Assert.Equal("Jordan Avery", extracted.Name!.Text);
        Assert.Equal("Senior Backend Engineer", extracted.CurrentRole!.Text);
        Assert.Equal("Contoso", extracted.CurrentCompany!.Text);
        Assert.Equal(3, Of(extracted, "EXPERIENCE").Count());
    }

    [Fact]
    public void AnyOtherHeading_EndsACertificationsSection()
    {
        var extracted = Extract(
            "Certifications",
            "Certified Scrum Product Owner (2022)",
            "Languages Known",
            "English, Hindi, Telugu",
            "Personal Details",
            "Date of birth: 1 January 1990",
            "Hobbies & Interests",
            "Chess");

        var certification = Assert.Single(extracted.Items);
        Assert.Equal(("CERTIFICATION", "Certified Scrum Product Owner (2022)", "Certifications"), (certification.FactType, certification.Text, certification.Section));
    }

    [Fact]
    public void ALabelInsideAJob_IsNotAFact_AndDoesNotEndTheExperienceSection()
    {
        var extracted = Extract(
            "Experience",
            "Senior Engineer at Contoso, 2021 - Present",
            "Key Achievements:",
            "Cut the build time by half",
            "Responsibilities",
            "Led five engineers",
            "Tools used:",
            "Education",
            "BSc Computer Science, University of Leeds");

        Assert.Equal(["Senior Engineer at Contoso, 2021 - Present", "Cut the build time by half", "Led five engineers"], Of(extracted, "EXPERIENCE"));
        Assert.Equal(["BSc Computer Science, University of Leeds"], Of(extracted, "EDUCATION"));
        Assert.Equal(4, extracted.Items.Count);
    }

    [Fact]
    public void TheSameLabelUnderAnotherHeading_EndsThatSection_AndALineThatOnlyAnnouncesWhatFollowsIsNoFact()
    {
        // After "Certifications", "Projects" starts something else: its lines are not certifications.
        var extracted = Extract("Certifications", "Azure Developer Associate", "Projects", "Billing platform rebuild", "Skills", "Cloud:", "Azure, AWS");

        Assert.Equal(["Azure Developer Associate"], Of(extracted, "CERTIFICATION"));
        Assert.Equal(["Azure", "AWS"], Of(extracted, "SKILL"));
        Assert.Equal(3, extracted.Items.Count);
    }

    [Theory]
    [InlineData("Licenses & Certifications", "CERTIFICATION")]
    [InlineData("Licences and Certifications", "CERTIFICATION")]
    [InlineData("TRAINING AND CERTIFICATIONS:", "CERTIFICATION")]
    [InlineData("Education & Training", "EDUCATION")]
    [InlineData("Professional Experience", "EXPERIENCE")]
    [InlineData("Tools and Technologies", "SKILL")]
    [InlineData("Work Authorization", "PREFERENCE")]
    // What stands in brackets is a remark on the heading.
    [InlineData("Work Experience (10+ years)", "EXPERIENCE")]
    [InlineData("Skills [technical]", "SKILL")]
    public void AHeading_IsRecognised_WithAndOrAnAmpersandInIt(string heading, string factType)
    {
        var extracted = Extract("Jordan Avery", heading, "Something written under the heading");

        var item = Assert.Single(extracted.Items);
        Assert.Equal((factType, "Something written under the heading"), (item.FactType, item.Text));
        Assert.Equal(heading.TrimEnd(':'), item.Section);
    }

    [Fact]
    public void EveryLineOfASection_IsProposed()
    {
        var bullets = Enumerable.Range(1, 40).Select(i => $"Delivered project number {i} for a client").ToArray();

        var extracted = Extract(["Jordan Avery", "Experience", .. bullets, "Education", "BSc Computer Science, University of Leeds", "MSc Data Science, University of York", "A-levels, Leeds Sixth Form", "GCSEs, Leeds Grammar School"]);

        Assert.Equal(bullets, Of(extracted, "EXPERIENCE"));
        Assert.Equal(4, Of(extracted, "EDUCATION").Count());
    }

    [Fact]
    public void WithoutASectionForThem_JobsAndDegreesAreGuessedOnlyFromTheLinesBeforeTheFirstHeading()
    {
        var extracted = Extract(
            "Jordan Avery",
            "Senior Engineer, Contoso, 2019 - Present",
            "BSc Computer Science, University of Leeds",
            "jordan@example.com, available from 2026",
            "Summary",
            "Engineer since 2010 who studied at the University of Life and worked at many places",
            "Projects",
            "Billing platform at Fabrikam, 2018");

        Assert.Equal(["Senior Engineer, Contoso, 2019 - Present"], Of(extracted, "EXPERIENCE"));
        Assert.Equal(["BSc Computer Science, University of Leeds"], Of(extracted, "EDUCATION"));
        Assert.All(extracted.Items, i => Assert.Null(i.Section));
    }

    [Theory]
    [InlineData("Certified Scrum Master who mastered Kanban")]
    [InlineData("Jordan Avery | London | Senior Engineer at heart")]
    public void ALineWithoutADateOrADegree_IsNotGuessedToBeOne(string line)
    {
        var extracted = Extract("Jordan Avery", line);

        Assert.Empty(Of(extracted, "EXPERIENCE"));
        Assert.Empty(Of(extracted, "EDUCATION"));
    }

    [Theory]
    [InlineData("Remote, UK, Europe", new[] { "Remote", "UK", "Europe" })]
    [InlineData("Remote | Hybrid", new[] { "Remote", "Hybrid" })]
    [InlineData("Remote", new string[0])]
    [InlineData("Open to relocation within Europe for the right role", new string[0])]
    [InlineData("Remote, open to relocation within Europe for the right role", new string[0])]
    // A part of these lines says something else than the line does.
    [InlineData("No visa sponsorship required, UK, Europe", new string[0])]
    [InlineData("Not remote, hybrid", new string[0])]
    [InlineData("Remote, hybrid, won't relocate", new string[0])]
    [InlineData("Unavailable: nights, weekends", new string[0])]
    [InlineData("Locations: UK, Europe", new string[0])]
    [InlineData("Anywhere except London, Paris", new string[0])]
    [InlineData("Excluding UK, Ireland", new string[0])]
    [InlineData("Avoid travel, relocation", new string[0])]
    // A comma inside a number separates nothing, and a part that is only a number is not an item.
    [InlineData("Salary expectation £60,000", new string[0])]
    [InlineData("Minimum €85,000, remote", new[] { "Minimum €85,000", "remote" })]
    [InlineData("UK, 2026", new string[0])]
    public void OnlyAPlainListIsTakenItemByItem(string line, string[] expected)
    {
        Assert.Equal(expected, ResumeTextExtractor.ShortListItems(line));
    }

    [Fact]
    public void APreferenceLineThatIsNotAPlainList_IsKeptWhole()
    {
        var extracted = Extract("Preferences", "Remote, Hybrid", "Locations: UK, Europe", "No visa sponsorship required, open to relocation");

        Assert.Equal(
            ["Remote", "Hybrid", "Locations: UK, Europe", "No visa sponsorship required, open to relocation"],
            Of(extracted, "PREFERENCE"));
    }

    [Fact]
    public void ANumberOrBracketedText_IsNotSplitAtItsComma_AndASingleLetterCanBeASkill()
    {
        var extracted = Extract(
            "Skills", "Kubernetes (1,000+ nodes), Cloud (Azure, AWS), C, R, 2019",
            "Preferences", "Salary expectation £60,000", "Minimum €85,000, remote");

        Assert.Equal(["Kubernetes (1,000+ nodes)", "Cloud (Azure, AWS)", "C", "R"], Of(extracted, "SKILL"));
        Assert.Equal(["Salary expectation £60,000", "Minimum €85,000", "remote"], Of(extracted, "PREFERENCE"));
    }

    [Fact]
    public void AShortLineInASection_IsProposed_AndALineWithoutALetterIsNot()
    {
        var extracted = Extract("Certifications", "PMP", "CKA", "2019", "---", "Preferences", "UK");

        Assert.Equal(["PMP", "CKA"], Of(extracted, "CERTIFICATION"));
        Assert.Equal(["UK"], Of(extracted, "PREFERENCE"));
    }

    [Theory]
    [InlineData("No Java experience", true)]
    [InlineData("Not yet used in production: Rust, Go", true)]
    [InlineData("Never worked with COBOL", true)]
    [InlineData("I haven't used Rust", true)]
    [InlineData("Cannot relocate", true)]
    [InlineData("Neither Rust nor Go", true)]
    [InlineData("Non EU citizen", true)]
    [InlineData("Cloud certifications: none", true)]
    [InlineData("Without commercial experience: Rust, Go", true)]
    [InlineData("Anywhere except London, Paris", true)]
    [InlineData("Excluding UK, Ireland", true)]
    [InlineData("Avoid travel, relocation", true)]
    [InlineData("Languages other than Java", true)]
    [InlineData("Lacking production experience in Go", true)]
    // A hyphen makes the word part of a name, and a longer word is another word.
    [InlineData("No-code tools: Bubble, Zapier", false)]
    [InlineData("Non-functional testing, JMeter", false)]
    [InlineData("Volunteer at a not-for-profit", false)]
    [InlineData("NoSQL, Node.js, Notion, Nottingham, Norway", false)]
    [InlineData("Exception handling, exceptional delivery, Slack, Blackboard", false)]
    [InlineData("C#, Azure, Kubernetes", false)]
    public void RulesSomethingOut_FindsALineThatSaysNoNotWithoutOrExcept(string line, bool expected)
    {
        Assert.Equal(expected, ResumeTextExtractor.RulesSomethingOut(line));
    }

    [Fact]
    public void ALineThatRulesSomethingOut_IsNeverTakenApart()
    {
        // Taken apart, "Rust" and "Go" would be skills, which is the opposite of what the line says.
        var withSection = Extract("Skills", "Languages: C#, Python", "Not yet used in production: Rust, Go", "No-code tools: Bubble");

        Assert.Equal(["C#", "Python", "Not yet used in production: Rust, Go", "Bubble"], Of(withSection, "SKILL"));

        var withoutSection = Extract("Jordan Avery", "No Java or Kafka experience, some Docker", "Built tools in Python and Docker");

        Assert.Equal(["Docker", "Python"], Of(withoutSection, "SKILL"));
        Assert.All(withoutSection.Items, i => Assert.Equal("Built tools in Python and Docker", i.Excerpt));
    }

    [Fact]
    public void WhatALineSuchAsNotOpenToAnnounces_IsNotReadAtAll()
    {
        // Where the things it rules out end cannot be told, so nothing is read until the next heading or the next
        // line that announces something. Read without it, "Relocation" would be a preference.
        var extracted = Extract(
            "Preferences",
            "Remote, Hybrid",
            "Not open to:",
            "Relocation, Night shifts",
            "Contract roles",
            "Preferred locations:",
            "UK, Europe",
            "Skills",
            "No commercial experience yet:",
            "Rust, Go",
            "Used every day:",
            "C#, Azure");

        Assert.Equal(["Remote", "Hybrid", "UK", "Europe"], Of(extracted, "PREFERENCE"));
        Assert.Equal(["C#", "Azure"], Of(extracted, "SKILL"));
        Assert.Equal(6, extracted.Items.Count);
    }

    [Fact]
    public void ALabelOrAHeadingThatRulesSomethingOut_DoesNotStartAFactSection()
    {
        // The second line names skills only to rule them out, so it is not taken apart into "Rust" and "Go".
        var label = Extract("Jordan Avery", "Skills: C#, Azure", "Skills (not used professionally): Rust, Go");

        Assert.Equal(["C#", "Azure", "Skills (not used professionally): Rust, Go"], Of(label, "SKILL"));

        var heading = Extract("Certifications (not completed)", "Solutions Architect Associate", "Certifications", "Developer Associate");

        Assert.Equal(["Developer Associate"], Of(heading, "CERTIFICATION"));
        Assert.Single(heading.Items);
    }

    [Fact]
    public void BracketsThatHoldAList_AreContent_NotARemarkOnAHeading()
    {
        var extracted = Extract("Skills", "Languages (English, Hindi)", "C#, Azure", "Technical Skills (C#, SQL)");

        Assert.Equal(["Languages (English, Hindi)", "C#", "Azure", "Technical Skills (C#, SQL)"], Of(extracted, "SKILL"));
    }

    [Fact]
    public void ProjectsOrAchievementsWithoutAColon_IsASectionOfItsOwn_AfterExperienceToo()
    {
        var extracted = Extract(
            "Experience",
            "Engineer at Contoso, 2021 - Present",
            "Projects",
            "Chess engine in Rust (hobby project)",
            "Achievements",
            "Won the 2019 city hackathon",
            "Education",
            "BSc Computer Science, University of Leeds");

        Assert.Equal(["Engineer at Contoso, 2021 - Present"], Of(extracted, "EXPERIENCE"));
        Assert.Equal(["BSc Computer Science, University of Leeds"], Of(extracted, "EDUCATION"));
        Assert.Equal(2, extracted.Items.Count);
    }

    [Fact]
    public void InAResumeWithoutHeadingsOnTheirOwnLine_ALabelForSomethingElseEndsTheSkills()
    {
        var extracted = Extract("Jordan Avery", "Skills: C#, Azure", "Languages: English, German", "Hobbies: Chess, Running", "Education: BSc, University of Leeds");

        Assert.Equal(["C#", "Azure"], Of(extracted, "SKILL"));
        Assert.Equal(["BSc, University of Leeds"], Of(extracted, "EDUCATION"));
        Assert.Equal(3, extracted.Items.Count);
    }

    [Fact]
    public void AJobLineThatEndsWithAColon_IsContent()
    {
        var extracted = Extract("Experience", "Engineer at Contoso, 2019 - Present:", "Built the billing platform");

        Assert.Equal(["Engineer at Contoso, 2019 - Present:", "Built the billing platform"], Of(extracted, "EXPERIENCE"));
        Assert.Equal("Contoso", extracted.CurrentCompany!.Text);
    }

    [Theory]
    [InlineData("Senior Engineer at Hewlett-Packard, 2019 - Present", "Hewlett-Packard")]
    [InlineData("Engineer at Rolls-Royce (2020 - Present)", "Rolls-Royce")]
    [InlineData("Engineer at Contoso - London, 2019 – Present", "Contoso")]
    public void ACurrentCompany_KeepsAHyphenInItsName_AndEndsAtADashBetweenSpaces(string line, string company)
    {
        Assert.Equal(company, Extract("Jordan Avery", "Experience", line).CurrentCompany!.Text);
    }

    [Theory]
    // "current" and "currently" say nothing about the dates of the job.
    [InlineData("Maintained the current billing platform at Fabrikam, 2015 - 2018")]
    [InlineData("Currently looking at new opportunities")]
    // The line rules the employer out.
    [InlineData("Not at Contoso since 2020")]
    public void ACurrentCompany_IsTakenOnlyFromALineWhoseDatesSayTheJobGoesOn_AndThatRulesNothingOut(string line)
    {
        Assert.Null(Extract("Jordan Avery", "Experience", line).CurrentCompany);
    }
}

public sealed class ResumeEvidenceLocatorTests
{
    private static readonly IReadOnlyList<ResumeLine> Lines = ResumeTextExtractor.ReadLines(
    [
        "Jordan Avery",
        "Senior Backend Engineer with JavaScript and Azure experience",
        "Skills",
        "C#, .NET, ASP.NET Core, Azure, Node.js, C++",
        "Experience",
        "Senior Backend Engineer | Contoso Ltd",
        "Jan 2021 – Present",
        "Education",
        "B.Tech, Computer Science – JNTU University, 2012"
    ]);

    private static IReadOnlyList<ResumeLine> Read(params string[] paragraphs) => ResumeTextExtractor.ReadLines(paragraphs);

    [Theory]
    [InlineData("C#", 3, "C#")]
    [InlineData(".NET", 3, ".NET")]
    [InlineData("asp.net   core", 3, "ASP.NET Core")]
    [InlineData("node.js", 3, "Node.js")]
    [InlineData("C++", 3, "C++")]
    [InlineData("JAVASCRIPT", 1, "JavaScript")]
    [InlineData("Senior Backend Engineer", 5, "Senior Backend Engineer")]
    public void AName_IsFoundWhereItIsWritten_AndComesBackAsTheResumeSpellsIt(string name, int paragraph, string written)
    {
        var evidence = ResumeEvidenceLocator.LocateName(name, Lines);

        Assert.NotNull(evidence);
        Assert.Equal(paragraph, evidence.Paragraph);
        Assert.Equal(written, evidence.Text);
        Assert.Equal(written, evidence.Written);
        Assert.Equal(Lines.Single(l => l.Paragraph == paragraph).Text, evidence.Excerpt);
    }

    [Theory]
    [InlineData("Java")]
    [InlineData("C")]
    [InlineData("Core Java")]
    [InlineData("Rust")]
    [InlineData("PhD in Computer Science, Stanford University")]
    [InlineData("Certified Kubernetes Administrator")]
    [InlineData("")]
    [InlineData("  ,;  ")]
    public void WhatTheResumeDoesNotSay_HasNoEvidence(string statement)
    {
        Assert.Null(ResumeEvidenceLocator.LocateName(statement, Lines));
        Assert.Empty(ResumeEvidenceLocator.LocateStatement(statement, Lines));
        Assert.False(ResumeEvidenceLocator.IsWritten(statement, Lines));
    }

    [Theory]
    [InlineData("Azure DevOps")]
    [InlineData("SQL Server")]
    [InlineData("React Native")]
    public void AName_IsNotPutTogetherFromWordsOnDifferentLines(string name)
    {
        // Each name is two skills that happen to end one line and begin the next.
        var lines = Read("Skills", "Kubernetes, Azure", "DevOps, SQL", "Server administration, React", "Native apps");

        Assert.Null(ResumeEvidenceLocator.LocateName(name, lines));
        Assert.NotNull(ResumeEvidenceLocator.LocateName(name.Split(' ')[0], lines));
    }

    [Fact]
    public void AName_IsNotPutTogetherFromSeparateItemsOfOneLine()
    {
        Assert.Null(ResumeEvidenceLocator.LocateName("Azure DevOps", Read("Skills", "Kubernetes, Azure, DevOps")));
        Assert.Null(ResumeEvidenceLocator.LocateName("Azure Node.js", Lines));
        Assert.Equal("Azure DevOps", ResumeEvidenceLocator.LocateName("azure devops", Read("Skills", "Kubernetes, Azure DevOps"))!.Text);
    }

    [Fact]
    public void ALineThatRulesSomethingOut_IsNotEvidenceForAName()
    {
        var lines = Read("Jordan Avery", "No Java experience, some Kotlin", "Skills", "No-code tools: Bubble", "Kotlin, C#", "Migrated 40 services to Kubernetes without downtime");

        Assert.Null(ResumeEvidenceLocator.LocateName("Java", lines));
        Assert.Null(ResumeEvidenceLocator.LocateName("Kubernetes", lines));
        // Asked for, such a line is found, so the user can be told why the name was left out.
        Assert.Equal(1, ResumeEvidenceLocator.LocateName("Java", lines, includeLinesThatRuleSomethingOut: true)!.Paragraph);
        // A name that is also written in a plain line has that line as its evidence.
        Assert.Equal(4, ResumeEvidenceLocator.LocateName("Kotlin", lines)!.Paragraph);
        Assert.Equal(3, ResumeEvidenceLocator.LocateName("Bubble", lines)!.Paragraph);
    }

    [Fact]
    public void WhatALineSuchAsNotOpenToAnnounces_IsNoEvidence()
    {
        var lines = Read("Skills", "No commercial experience yet:", "Rust, Go", "Preferences", "Not open to:", "Relocation, Night shifts");

        // The lines are kept apart, under a section nothing is read from.
        Assert.Equal(["Rust, Go", "Relocation, Night shifts"], lines.Select(l => l.Text));
        Assert.All(lines, l => Assert.Equal(ResumeTextExtractor.RuledOutSection, l.SectionKey));

        Assert.Null(ResumeEvidenceLocator.LocateName("Rust", lines));
        Assert.Empty(ResumeEvidenceLocator.LocateStatement("Relocation, Night shifts", lines));
        Assert.False(ResumeEvidenceLocator.IsWritten("Relocation", lines));
        // Asked for, the line is found, so the user can be told why the name was left out.
        Assert.Equal(2, ResumeEvidenceLocator.LocateName("Rust", lines, includeLinesThatRuleSomethingOut: true)!.Paragraph);
    }

    [Theory]
    [InlineData("Visa sponsorship required", "No visa sponsorship required")]
    [InlineData("Open to relocation", "Not open to relocation")]
    [InlineData("AWS Solutions Architect Associate", "Currently pursuing AWS Solutions Architect Associate (exam booked)")]
    public void ASentence_ComesBackAsTheWholeLine_NeverAsAPartOfIt(string statement, string line)
    {
        // Each statement is written in the resume word for word, in a line that says something else.
        var lines = Read("Preferences", "No visa sponsorship required", "Not open to relocation", "Certifications", "Currently pursuing AWS Solutions Architect Associate (exam booked)");

        var evidence = Assert.Single(ResumeEvidenceLocator.LocateStatement(statement, lines));

        Assert.Equal(line, evidence.Text);
        Assert.Equal(line, evidence.Excerpt);
        Assert.Equal(statement, evidence.Written, ignoreCase: true);
    }

    [Fact]
    public void ARewordedSentence_ComesBackAsTheLineItWasTakenFrom()
    {
        var evidence = Assert.Single(ResumeEvidenceLocator.LocateStatement("B.Tech in Computer Science from JNTU University, 2012 (first class)", Lines));

        Assert.Equal("B.Tech, Computer Science – JNTU University, 2012", evidence.Text);
        Assert.Equal("B.Tech, Computer Science – JNTU University, 2012", evidence.Excerpt);
        Assert.Equal(8, evidence.Paragraph);
        Assert.Equal("Education", evidence.Section);
        Assert.Null(evidence.Written);
    }

    [Fact]
    public void ASentencePutTogetherFromConsecutiveLines_ComesBackAsThoseLines_OneByOne()
    {
        var evidence = ResumeEvidenceLocator.LocateStatement("Senior Backend Engineer at Contoso Ltd, Jan 2021 – Present", Lines);

        // The lines are never joined into one text: that would be the reader's wording, not the resume's.
        Assert.Equal(["Senior Backend Engineer | Contoso Ltd", "Jan 2021 – Present"], evidence.Select(e => e.Text));
        Assert.Equal([5, 6], evidence.Select(e => e.Paragraph));
        Assert.All(evidence, e =>
        {
            Assert.Equal("Experience", e.Section);
            Assert.Equal(e.Text, e.Excerpt);
            Assert.Null(e.Written);
        });
    }

    [Fact]
    public void OfSeveralLines_OnlyThoseTheSentenceTakesWordsFromAreItsEvidence()
    {
        var lines = Read("Experience", "Senior Backend Engineer | Contoso Ltd", "London", "Jan 2021 – Present");

        var evidence = ResumeEvidenceLocator.LocateStatement("Senior Backend Engineer at Contoso Ltd, Jan 2021 – Present", lines);

        Assert.Equal(["Senior Backend Engineer | Contoso Ltd", "Jan 2021 – Present"], evidence.Select(e => e.Text));
    }

    [Theory]
    [InlineData("Master of Computer Science, University of Leeds")]
    [InlineData("Backend Azure")]
    [InlineData("Azure Node.js")]
    [InlineData("Jordan Avery, JNTU University, Contoso Ltd")]
    public void WordsThatStandApartInTheResume_AreNotEvidenceForASentence(string statement)
    {
        Assert.Empty(ResumeEvidenceLocator.LocateStatement(statement, Lines));
    }

    [Fact]
    public void ASentence_IsNotAName()
    {
        const string statement = "Senior Backend Engineer at Contoso Ltd";

        Assert.Equal("Senior Backend Engineer | Contoso Ltd", Assert.Single(ResumeEvidenceLocator.LocateStatement(statement, Lines)).Text);
        Assert.Null(ResumeEvidenceLocator.LocateName(statement, Lines));
    }

    [Fact]
    public void TheExpectedSection_IsPreferredAsTheEvidence()
    {
        Assert.Equal(1, ResumeEvidenceLocator.LocateName("Azure", Lines)!.Paragraph);

        var inSkills = ResumeEvidenceLocator.LocateName("Azure", Lines, ResumeTextExtractor.SkillsSection);

        Assert.Equal(3, inSkills!.Paragraph);
        Assert.Equal("Skills", inSkills.Section);
        Assert.Equal(3, Assert.Single(ResumeEvidenceLocator.LocateStatement("Azure", Lines, ResumeTextExtractor.SkillsSection)).Paragraph);
    }

    [Theory]
    [InlineData("senior backend engineer", true)]
    [InlineData("Contoso Ltd Jan 2021", true)] // runs over two consecutive lines
    [InlineData("Contoso Ltd 2021", false)]
    [InlineData("Senior Backend Engineer at Contoso Ltd", false)]
    [InlineData("Java", false)]
    public void IsWritten_IsTrueOnlyForTextTheResumeContainsWordForWord(string text, bool expected)
    {
        Assert.Equal(expected, ResumeEvidenceLocator.IsWritten(text, Lines));
    }
}

public sealed class ResumeImportPreviewStoreTests
{
    private static ResumeImportSession Session(DateTimeOffset createdAt) => new(
        Guid.NewGuid(), "master-resume.docx", "master-resume.docx", "hash", FactProvenance.Heuristic, null, null,
        createdAt, createdAt + ResumeImportPreviewStore.Lifetime, [], new Dictionary<string, ExtractedResumeField>(), null);

    [Fact]
    public void APreview_IsAvailableUntilItExpires()
    {
        var clock = new ResumeImportTestKit.MutableClock();
        var store = new ResumeImportPreviewStore(clock);
        var session = Session(clock.UtcNow);
        store.Add(session);

        Assert.Same(session, store.Find(session.Id));
        Assert.Null(store.Find(Guid.NewGuid()));

        clock.UtcNow += ResumeImportPreviewStore.Lifetime - TimeSpan.FromSeconds(1);
        Assert.Same(session, store.Find(session.Id));

        clock.UtcNow += TimeSpan.FromSeconds(1);
        Assert.Null(store.Find(session.Id));
    }

    [Fact]
    public void OnlyTheMostRecentPreviewsAreKept()
    {
        var clock = new ResumeImportTestKit.MutableClock();
        var store = new ResumeImportPreviewStore(clock);
        var sessions = new List<ResumeImportSession>();
        for (var i = 0; i < ResumeImportPreviewStore.Capacity + 2; i++)
        {
            clock.UtcNow += TimeSpan.FromSeconds(1);
            sessions.Add(Session(clock.UtcNow));
            store.Add(sessions[^1]);
        }

        Assert.All(sessions.Take(2), session => Assert.Null(store.Find(session.Id)));
        Assert.All(sessions.Skip(2), session => Assert.Same(session, store.Find(session.Id)));
    }

    [Fact]
    public async Task OneConfirmationRunsAtATime()
    {
        var store = new ResumeImportPreviewStore();
        var first = await store.BeginConfirmationAsync(CancellationToken.None);

        var second = store.BeginConfirmationAsync(CancellationToken.None);
        Assert.False(second.IsCompleted);

        // Ending a confirmation twice lets only one other in.
        first.Dispose();
        first.Dispose();
        var entered = await second.WaitAsync(TimeSpan.FromSeconds(5));
        var third = store.BeginConfirmationAsync(CancellationToken.None);
        Assert.False(third.IsCompleted);

        entered.Dispose();
        (await third.WaitAsync(TimeSpan.FromSeconds(5))).Dispose();
    }

    [Fact]
    public async Task AConfirmationThatWasCancelledWhileWaiting_DoesNotBlockTheNext()
    {
        var store = new ResumeImportPreviewStore();
        var running = await store.BeginConfirmationAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var waiting = store.BeginConfirmationAsync(cancellation.Token);

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        running.Dispose();

        (await store.BeginConfirmationAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5))).Dispose();
    }
}
