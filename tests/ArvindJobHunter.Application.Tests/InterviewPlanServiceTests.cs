using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// Interview questions rest on the posting and their outlines on verified facts only; a question no fact supports is
/// a gap, the AI provider words outlines only with consent and under the claim check, and the user's notes stay.
/// </summary>
public sealed class InterviewPlanServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid User = Guid.NewGuid();
    private readonly ResumeImportTestKit.MutableClock clock = new();
    private readonly ResumeImportTestKit.InMemoryRepository<InterviewPlan> plans = new(p => p.JobId);
    private readonly ResumeImportTestKit.InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<CandidateFact> facts = new(f => f.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();
    private ResumeImportTestKit.ScriptedLlm llm = new(LlmProviders.Demo, _ => throw new InvalidOperationException("The offline provider must not be called."));

    private AuditService Audit => new(auditStore, NullLogger<AuditService>.Instance);

    private InterviewPlanService Service() => new(plans, jobs, new CandidateFactService(facts, Audit, NullLogger<CandidateFactService>.Instance),
        new ResumeImportTestKit.FixedLlmResolver(llm), Audit, NullLogger<InterviewPlanService>.Instance, clock);

    private async Task<CandidateFact> FactAsync(string type, string name, string value, bool verified = true)
    {
        var fact = CandidateFact.Create(type, name, value, "typed in");
        if (verified) fact = fact.SetVerification(true, User);
        await facts.UpsertAsync(fact, None);
        return fact;
    }

    private async Task<Job> JobAsync(IReadOnlyList<string> skills, IReadOnlyList<string> duties, string level = "Senior")
    {
        var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "C# role")
            .WithAnalysis(new JobAnalysis(skills, ["Go"], level, "A backend role.", duties, clock.UtcNow));
        await jobs.UpsertAsync(job, None);
        return job;
    }

    private sealed record Setup(Job Job, CandidateFact Skill, CandidateFact Experience);

    private async Task<Setup> TypicalAsync()
    {
        var skill = await FactAsync("SKILL", "C#", "C#");
        var experience = await FactAsync("EXPERIENCE", "Backend Engineer at Contoso", "Built payment services for European banks in C#");
        await FactAsync("SKILL", "Kubernetes", "Kubernetes", verified: false);
        // A preference says what the user wants, not what they did: it supports no answer, though it names C#.
        await FactAsync("PREFERENCE", "Wants C# roles", "Remote work");
        var job = await JobAsync(["C#", "Kubernetes", "c#"], ["Design and operate payment services for European banks", "Mentor junior engineers"]);
        return new Setup(job, skill, experience);
    }

    private static InterviewQuestion Asking(InterviewPlan plan, string restsOn) => Assert.Single(plan.Questions, question => question.RestsOn == restsOn);

    [Fact]
    public async Task TheQuestionsComeFromThePosting_AndEachOutlineIsVerifiedFactsInTheirOwnWords_OrAGap()
    {
        var (job, skill, experience) = await TypicalAsync();

        var plan = (await Service().BuildAsync(job.Id, wordWithAi: false, User, None))!;

        Assert.Equal(
            [("SKILL", "C#"), ("SKILL", "Kubernetes"), ("RESPONSIBILITY", "Design and operate payment services for European banks"), ("RESPONSIBILITY", "Mentor junior engineers"), ("SENIORITY", "Senior")],
            plan.Questions.Select(question => (question.Kind, question.RestsOn)));
        Assert.Equal("The posting asks for C#. Where have you used it, and what did you do with it?", Asking(plan, "C#").Text);
        Assert.Equal(
            [("Backend Engineer at Contoso: Built payment services for European banks in C#", experience.Id), ("C#", skill.Id)],
            Asking(plan, "C#").Outline.Select(point => (point.Text, Assert.Single(point.FactIds))));
        Assert.All(plan.Questions.SelectMany(question => question.Outline), point => Assert.Equal(OutlinePoint.Rules, point.Source));
        // A fact that is not verified, or a preference, supports nothing.
        Assert.True(Asking(plan, "Kubernetes").IsGap);
        Assert.True(Asking(plan, "Mentor junior engineers").IsGap);
        Assert.Equal([experience.Id], Asking(plan, "Design and operate payment services for European banks").Outline.SelectMany(point => point.FactIds));
        Assert.Equal([experience.Id], Asking(plan, "Senior").Outline.SelectMany(point => point.FactIds));
        Assert.Equal((InterviewPlanService.RulesVersion, (string?)null, clock.UtcNow), (plan.RulesVersion, plan.WordedBy, plan.BuiltAt!.Value));
        Assert.Equal("5 question(s), 2 without a verified fact to answer from; outlines in the facts' own words, and nothing was sent to an AI provider",
            Assert.Single(auditStore.Events, e => e.Action == "INTERVIEW_PLAN_BUILT").Details);
    }

    [Fact]
    public async Task APlanHasAtMostTwelveQuestions_AndNoneRestsOnALevelThePostingDoesNotState()
    {
        var job = await JobAsync(Enumerable.Range(1, 10).Select(i => $"Skill{i}").ToList(), Enumerable.Range(1, 8).Select(i => $"Duty number {i} of the role").ToList());

        var plan = (await Service().BuildAsync(job.Id, false, User, None))!;

        Assert.Equal((6, 5, 1), (plan.Questions.Count(q => q.Kind == "SKILL"), plan.Questions.Count(q => q.Kind == "RESPONSIBILITY"), plan.Questions.Count(q => q.Kind == "SENIORITY")));
        var unstated = await JobAsync(["C#"], [], "Not stated");
        Assert.DoesNotContain((await Service().BuildAsync(unstated.Id, false, User, None))!.Questions, question => question.Kind == "SENIORITY");
    }

    [Fact]
    public async Task AFactWithdrawnSinceTheBuild_SupportsNothing_AndBuildingAgainKeepsTheNotesAndInterviews()
    {
        var (job, skill, experience) = await TypicalAsync();
        var plan = (await Service().BuildAsync(job.Id, false, User, None))!;
        var csharp = Asking(plan, "C#").Id;
        await Service().SaveNotesAsync(job.Id, csharp, "  The payment platform story.  ", User, None);
        await Service().SaveNotesAsync(job.Id, Asking(plan, "Kubernetes").Id, "Read up on operators.", User, None);
        var interview = Assert.Single((await Service().SaveInterviewAsync(job.Id, null, new InterviewRequest("technical", clock.UtcNow.AddDays(3), "With the platform team"), User, None))!.Interviews);
        await facts.UpsertAsync(experience.SetVerification(false), None);

        var read = (await Service().GetAsync(job.Id, None))!;

        Assert.Equal([skill.Id], Asking(read, "C#").Outline.SelectMany(point => point.FactIds));
        Assert.True(Asking(read, "Senior").IsGap);

        // The posting no longer asks for Kubernetes: the question stays for its notes, marked as no longer in the posting.
        await jobs.UpsertAsync(job.WithAnalysis(job.Analysis! with { RequiredSkills = ["C#"] }), None);
        var rebuilt = (await Service().BuildAsync(job.Id, false, User, None))!;

        Assert.Equal((csharp, "The payment platform story."), (Asking(rebuilt, "C#").Id, Asking(rebuilt, "C#").UserNotes));
        Assert.Equal(("Read up on operators.", true), (Asking(rebuilt, "Kubernetes").UserNotes, Asking(rebuilt, "Kubernetes").NoLongerInPosting));
        Assert.Equal([interview], rebuilt.Interviews);
        Assert.DoesNotContain(rebuilt.Questions.SelectMany(question => question.Outline), point => point.FactIds.Contains(experience.Id));
    }

    [Fact]
    public async Task AFactRewordedAndVerifiedAgain_NoLongerSupportsWhatItUsedToSay_AndBuildingAgainUsesItsNewWords()
    {
        var (job, _, experience) = await TypicalAsync();
        var plan = (await Service().BuildAsync(job.Id, false, User, None))!;
        const string oldWords = "Backend Engineer at Contoso: Built payment services for European banks in C#";
        Assert.Contains(oldWords, Asking(plan, "C#").Outline.Select(point => point.Text));
        await Service().SaveNotesAsync(job.Id, Asking(plan, "C#").Id, "The payment platform story.", User, None);

        // Rewording withdraws the verification; the user then verifies the new words.
        await facts.UpsertAsync(experience.Edit(experience.Name, "Built card payment services for retail banks in C#").SetVerification(true, User), None);

        var read = (await Service().GetAsync(job.Id, None))!;
        Assert.DoesNotContain(read.Questions.SelectMany(question => question.Outline), point => point.FactIds.Contains(experience.Id));

        // The posting no longer asks for C#: the question stays for its notes, and its old words are gone from the file too.
        await jobs.UpsertAsync(job.WithAnalysis(job.Analysis! with { RequiredSkills = ["Kubernetes"] }), None);
        var rebuilt = (await Service().BuildAsync(job.Id, false, User, None))!;

        Assert.True(Asking(rebuilt, "C#").NoLongerInPosting);
        Assert.Equal(["Backend Engineer at Contoso: Built card payment services for retail banks in C#"],
            Asking(rebuilt, "Design and operate payment services for European banks").Outline.Select(point => point.Text));
        Assert.DoesNotContain(Assert.Single(await plans.ListAsync(None)).Questions.SelectMany(question => question.Outline), point => point.Text == oldWords);
    }

    [Fact]
    public async Task TheAiProvider_WordsOutlinesOnlyWithConsent_FromTheQuestionsOwnFacts_AndAPointThatStatesMoreIsLeftOut()
    {
        var (job, skill, experience) = await TypicalAsync();
        // A fact of another question: it supports the payment services responsibility, and not the question about C#.
        var project = await FactAsync("PROJECT", "Payment platform", "Payment platform for European banks");
        var csharp = InterviewQuestion.IdFor(InterviewQuestion.Skill, "C#");
        var payments = InterviewQuestion.IdFor(InterviewQuestion.Responsibility, "Design and operate payment services for European banks");
        llm = new ResumeImportTestKit.ScriptedLlm("OpenAI", _ => $$"""
            {"outlines":[
              {"questionId":"{{csharp}}","points":[
                {"text":"I built payment services for European banks in C#.","factIds":["{{experience.Id}}"]},
                {"text":"I led a team of twelve engineers in C#.","factIds":["{{experience.Id}}"]},
                {"text":"I built a payment platform for European banks.","factIds":["{{project.Id}}"]}]},
              {"questionId":"{{payments}}","points":[{"text":"I operated payment services for European banks.","factIds":["{{Guid.NewGuid()}}"]}]}]}
            """);

        Assert.DoesNotContain((await Service().BuildAsync(job.Id, wordWithAi: false, User, None))!.Questions.SelectMany(q => q.Outline), p => p.Source == OutlinePoint.Ai);
        Assert.Empty(llm.Requests);

        var plan = (await Service().BuildAsync(job.Id, wordWithAi: true, User, None))!;

        var sent = Assert.Single(llm.Requests).Messages.Single().Content;
        Assert.Contains("Built payment services for European banks in C#", sent);
        Assert.DoesNotContain("Remote work", sent);
        Assert.DoesNotContain("Mentor junior engineers", sent);
        Assert.Equal([("I built payment services for European banks in C#.", OutlinePoint.Ai)], Asking(plan, "C#").Outline.Select(point => (point.Text, point.Source)));
        // A question the provider did not word keeps the facts' own words.
        Assert.Equal(OutlinePoint.Rules, Assert.Single(Asking(plan, "Senior").Outline).Source);
        Assert.Equal("OpenAI", plan.WordedBy);
        Assert.Equal("interview-outlines@1", plan.WordedWithPrompt);
        Assert.Equal(PromptCatalog.InterviewOutlines, Assert.Single(llm.Requests).Prompt);
        Assert.Contains("3 point(s) it drafted stated more than the facts they cite, or cited none, and were left out.", Assert.Single(plan.BuildNotes!));
        Assert.EndsWith("outlines worded by OpenAI (test-model)", auditStore.Events[^1].Details);
    }

    [Fact]
    public async Task AnOutlineOrAPointThatLeavesOutAPart_IsJudgedOnItsOwn_AndTheOthersAreStillWorded()
    {
        // Models leave out what they have nothing for. A point without facts is left out and counted, an outline
        // without points words nothing, and the answer is not refused for either.
        var (job, _, experience) = await TypicalAsync();
        var csharp = InterviewQuestion.IdFor(InterviewQuestion.Skill, "C#");
        var payments = InterviewQuestion.IdFor(InterviewQuestion.Responsibility, "Design and operate payment services for European banks");
        llm = new ResumeImportTestKit.ScriptedLlm("OpenAI", _ => $$"""
            {"outlines":[
              {"questionId":"{{csharp}}","points":[
                {"text":"I built payment services for European banks in C#.","factIds":["{{experience.Id}}"]},
                {"text":"A point that cites nothing."}]},
              {"questionId":"{{payments}}"}]}
            """);

        var plan = (await Service().BuildAsync(job.Id, wordWithAi: true, User, None))!;

        Assert.Equal([("I built payment services for European banks in C#.", OutlinePoint.Ai)], Asking(plan, "C#").Outline.Select(point => (point.Text, point.Source)));
        Assert.All(Asking(plan, "Design and operate payment services for European banks").Outline, point => Assert.Equal(OutlinePoint.Rules, point.Source));
        Assert.Contains("1 point(s) it drafted stated more than the facts they cite, or cited none, and were left out.", Assert.Single(plan.BuildNotes!));
    }

    [Fact]
    public async Task TheOfflineProvider_IsNeverAsked_AndThePlanSaysSo()
    {
        var (job, _, _) = await TypicalAsync();

        var plan = (await Service().BuildAsync(job.Id, wordWithAi: true, User, None))!;

        Assert.Empty(llm.Requests);
        Assert.Null(plan.WordedBy);
        Assert.Null(plan.WordedWithPrompt);
        Assert.Equal(["No AI provider is configured, so the outlines are your facts in their own words. Nothing was sent."], plan.BuildNotes);
    }

    [Fact]
    public async Task AJobThatWasNotAnalysed_HasNoQuestions_AndAnUnknownJobNoPlan()
    {
        var job = Job.Create("Engineer", "Contoso", "Berlin", "MANUAL", null, "C# role");
        await jobs.UpsertAsync(job, None);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().BuildAsync(job.Id, false, User, None));

        Assert.Equal("Analyze the job first: the questions come from its analysis.", refused.Message);
        Assert.Null(await Service().BuildAsync(Guid.NewGuid(), false, User, None));
        Assert.Null(await Service().SaveInterviewAsync(Guid.NewGuid(), null, new InterviewRequest("HR", null, null), User, None));
        Assert.Empty(await plans.ListAsync(None));
    }

    [Fact]
    public async Task Interviews_AreAddedChangedAndDeleted_AsEntered_AndEachChangeIsAudited()
    {
        var job = await JobAsync(["C#"], []);
        var at = clock.UtcNow.AddDays(2);

        var added = Assert.Single((await Service().SaveInterviewAsync(job.Id, null, new InterviewRequest(" hr ", at, " Ask about the team "), User, None))!.Interviews);
        clock.UtcNow = clock.UtcNow.AddHours(1);
        var changed = Assert.Single((await Service().SaveInterviewAsync(job.Id, added.Id, new InterviewRequest("ONSITE", at.AddDays(1), null), User, None))!.Interviews);

        Assert.Equal(("HR", "Ask about the team"), (added.Kind, added.Notes));
        Assert.Equal((added.Id, "ONSITE", at.AddDays(1), added.CreatedAt), (changed.Id, changed.Kind, changed.At!.Value, changed.CreatedAt));
        await Assert.ThrowsAsync<ArgumentException>(() => Service().SaveInterviewAsync(job.Id, null, new InterviewRequest("COFFEE", null, null), User, None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().SaveInterviewAsync(job.Id, Guid.NewGuid(), new InterviewRequest("HR", null, null), User, None));
        Assert.Empty((await Service().DeleteInterviewAsync(job.Id, added.Id, User, None))!.Interviews);
        Assert.Null(await Service().DeleteInterviewAsync(job.Id, added.Id, User, None));
        Assert.Equal(["INTERVIEW_ADDED", "INTERVIEW_UPDATED", "INTERVIEW_DELETED"], auditStore.Events.Select(e => e.Action));
    }

    [Fact]
    public async Task Notes_AreKeptWithinTheirLimit_OnAQuestionThePlanHas()
    {
        var (job, _, _) = await TypicalAsync();
        var plan = (await Service().BuildAsync(job.Id, false, User, None))!;
        var id = Asking(plan, "C#").Id;

        await Assert.ThrowsAsync<ArgumentException>(() => Service().SaveNotesAsync(job.Id, id, new string('x', InterviewPlan.MaxNotesLength + 1), User, None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().SaveNotesAsync(job.Id, "q-unknown", "notes", User, None));
        Assert.Null(await Service().SaveNotesAsync(Guid.NewGuid(), id, "notes", User, None));
        Assert.Null(Asking((await Service().SaveNotesAsync(job.Id, id, "   ", User, None))!, "C#").UserNotes);
    }

    [Fact]
    public async Task DeletingTheJob_DeletesItsPlan_AndNoOtherJobsPlan()
    {
        var gone = await JobAsync(["C#"], []);
        var kept = await JobAsync(["Go"], []);
        await Service().BuildAsync(gone.Id, false, User, None);
        await Service().BuildAsync(kept.Id, false, User, None);

        await new JobService(jobs, new ResumeImportTestKit.InMemoryRepository<JobApplication>(a => a.Id), Audit, NullLogger<JobService>.Instance, clock, null, plans)
            .DeleteAsync(gone.Id, User, None);

        Assert.Equal(kept.Id, Assert.Single(await plans.ListAsync(None)).JobId);
    }
}
