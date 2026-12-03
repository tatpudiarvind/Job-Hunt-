using System.Text.Json;
using System.Text.Json.Serialization;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

public sealed class CandidateFactTests
{
    private const string Hash = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";
    private const string OtherHash = "60303ae22b998861bce3b28f33eec1be758a213c86c93c076dbe9f558c11c752";

    // The options the JSON store uses for every data file.
    private static readonly JsonSerializerOptions StoreJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private static FactProvenance Source(string hash = Hash, string? excerpt = "C#, Azure, Kubernetes", string method = FactProvenance.Heuristic) =>
        FactProvenance.Create("resume.docx", hash, "Skills", 4, excerpt, method,
            method == FactProvenance.Llm ? "OpenAI" : null, method == FactProvenance.Llm ? "gpt-4o-mini" : null,
            new DateTimeOffset(2026, 11, 23, 10, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData(CandidateFact.ManualSource)]
    [InlineData(CandidateFact.ResumeSource)]
    public void Create_IsNeverVerified_WhateverTheSource(string sourceType)
    {
        var fact = CandidateFact.Create("skill", " C# ", " C# ", "resume.docx", sourceType);

        Assert.False(fact.IsVerified);
        Assert.Null(fact.VerifiedAt);
        Assert.Null(fact.VerifiedBy);
        Assert.Equal("SKILL", fact.FactType);
        Assert.Equal("C#", fact.Name);
        Assert.Empty(fact.Provenance);
    }

    [Fact]
    public void CreateImported_IsUnverified_AndCarriesTheEvidenceItWasReadFrom()
    {
        var fact = CandidateFact.CreateImported("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source());

        Assert.False(fact.IsVerified);
        Assert.Null(fact.VerifiedBy);
        Assert.True(fact.NeedsReview());
        Assert.False(fact.IsManual());
        Assert.Equal("RESUME", fact.SourceType);
        Assert.Equal("resume.docx", fact.SourceReference);
        var source = Assert.Single(fact.Provenance);
        Assert.Equal(Hash, source.DocumentHash);
        Assert.Equal("Skills", source.Section);
        Assert.Equal(4, source.Paragraph);
        Assert.Equal("C#, Azure, Kubernetes", source.Excerpt);
        Assert.Equal(FactProvenance.Heuristic, source.Method);
    }

    [Theory]
    [InlineData("MANUAL")]
    [InlineData("manual")]
    [InlineData(" ")]
    public void CreateImported_RejectsTheManualSourceType(string sourceType)
    {
        Assert.Throws<ArgumentException>(() => CandidateFact.CreateImported("SKILL", "C#", "C#", sourceType, Source()));
    }

    [Fact]
    public void SetVerification_RecordsWhoVerified_AndForgetsItWhenVerificationIsWithdrawn()
    {
        var user = Guid.NewGuid();
        var verified = CandidateFact.CreateImported("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source()).SetVerification(true, user);

        Assert.True(verified.IsVerified);
        Assert.Equal(user, verified.VerifiedBy);
        Assert.NotNull(verified.VerifiedAt);
        Assert.False(verified.NeedsReview());

        var withdrawn = verified.SetVerification(false, user);

        Assert.False(withdrawn.IsVerified);
        Assert.Null(withdrawn.VerifiedBy);
        Assert.Null(withdrawn.VerifiedAt);
        Assert.True(withdrawn.NeedsReview());
    }

    [Fact]
    public void NeedsReview_IsOnlyForUnverifiedFactsThatWereReadFromADocument()
    {
        Assert.False(CandidateFact.Create("SKILL", "C#", "C#", "typed in").NeedsReview());
        Assert.True(CandidateFact.Create("SKILL", "C#", "C#", "old import", CandidateFact.ResumeSource).NeedsReview());
    }

    [Theory]
    // source type, marked verified, names who verified it => trusted, needs review
    [InlineData(CandidateFact.ManualSource, false, false, false, false)]
    [InlineData(CandidateFact.ManualSource, true, false, true, false)] // typed in and verified in an earlier version, which recorded no user
    [InlineData(CandidateFact.ManualSource, true, true, true, false)]
    [InlineData(CandidateFact.ResumeSource, false, false, false, true)]
    [InlineData(CandidateFact.ResumeSource, true, false, false, true)] // marked verified with nobody behind it
    [InlineData(CandidateFact.ResumeSource, true, true, true, false)]
    public void IsTrusted_NeedsAVerifiedFact_AndForAFactReadFromADocumentTheUserWhoVerifiedIt(
        string sourceType, bool markedVerified, bool namesVerifier, bool trusted, bool needsReview)
    {
        var fact = CandidateFact.Create("SKILL", "C#", "C#", "source", sourceType);
        if (markedVerified) fact = fact.SetVerification(true, namesVerifier ? Guid.NewGuid() : null);

        Assert.Equal(markedVerified, fact.IsVerified);
        Assert.Equal(trusted, fact.IsTrusted());
        Assert.Equal(needsReview, fact.NeedsReview());
    }

    [Fact]
    public void WithVerifier_NamesTheUserBehindAnExistingVerification_AndNeverVerifiesAnything()
    {
        var user = Guid.NewGuid();
        var unverified = CandidateFact.Create("SKILL", "C#", "C#", "resume.docx", CandidateFact.ResumeSource);
        var verifiedByNobody = unverified.SetVerification(true);
        var verifiedByUser = unverified.SetVerification(true, user);

        Assert.Same(unverified, unverified.WithVerifier(user));

        var named = verifiedByNobody.WithVerifier(user);
        Assert.Equal(verifiedByNobody with { VerifiedBy = user }, named);
        Assert.False(verifiedByNobody.IsTrusted());
        Assert.True(named.IsTrusted());

        // A verifier that is already recorded is never replaced.
        Assert.Same(verifiedByUser, verifiedByUser.WithVerifier(Guid.NewGuid()));
    }

    [Fact]
    public void WithSource_AddsEvidence_WithoutChangingTheClaimOrItsVerification()
    {
        var user = Guid.NewGuid();
        var manual = CandidateFact.Create("SKILL", "Kubernetes", "3 years in production", "typed in").SetVerification(true, user);

        var withEvidence = manual.WithSource(Source());

        Assert.True(withEvidence.IsVerified);
        Assert.Equal(user, withEvidence.VerifiedBy);
        Assert.Equal("3 years in production", withEvidence.Value);
        Assert.Equal(CandidateFact.ManualSource, withEvidence.SourceType);
        Assert.Equal("typed in", withEvidence.SourceReference);
        Assert.Single(withEvidence.Provenance);
    }

    [Fact]
    public void WithSource_RecordsADocumentOnce_AndKeepsTheHistoryOfDifferentDocuments()
    {
        var fact = CandidateFact.CreateImported("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source());

        var again = fact.WithSource(Source(excerpt: "the same file read a second time"));
        var updated = again.WithSource(Source(OtherHash));

        Assert.Same(fact, again);
        Assert.Equal([Hash, OtherHash], updated.Provenance.Select(p => p.DocumentHash));
        Assert.True(updated.HasSourceDocument(OtherHash.ToUpperInvariant()));
    }

    [Fact]
    public void WithSource_KeepsOnlyTheMostRecentDocuments()
    {
        var fact = CandidateFact.Create("SKILL", "C#", "C#", "typed in");
        var hashes = Enumerable.Range(0, CandidateFact.MaxSources + 3).Select(i => i.ToString("x2").PadLeft(64, 'a')).ToList();

        foreach (var hash in hashes) fact = fact.WithSource(Source(hash));

        Assert.Equal(CandidateFact.MaxSources, fact.Provenance.Count);
        Assert.Equal(hashes.Skip(3), fact.Provenance.Select(p => p.DocumentHash));
    }

    [Fact]
    public void ReplaceValue_WithdrawsVerification_BecauseTheClaimChanged_AndTheFactThenNeedsReview()
    {
        var verified = CandidateFact.Create("SKILL", "Kubernetes", "3 years in production", "typed in").SetVerification(true, Guid.NewGuid());

        var replaced = verified.ReplaceValue(" Kubernetes ", CandidateFact.ResumeSource, Source());

        Assert.Equal("Kubernetes", replaced.Value);
        Assert.False(replaced.IsVerified);
        Assert.Null(replaced.VerifiedBy);
        Assert.Null(replaced.VerifiedAt);
        Assert.Single(replaced.Provenance);
        Assert.Equal(verified.Id, replaced.Id);
        // The wording is the document's now, so the fact is treated like any other fact read from a document.
        Assert.Equal(CandidateFact.ResumeSource, replaced.SourceType);
        Assert.True(replaced.NeedsReview());
        Assert.Throws<ArgumentException>(() => verified.ReplaceValue("Kubernetes", CandidateFact.ManualSource, Source()));
    }

    [Fact]
    public void Edit_RewordsTheClaim_AndWithdrawsItsVerification_BecauseTheNewWordingWasNeverVerified()
    {
        var imported = CandidateFact.CreateImported("EXPERIENCE", "Engineer at Contoso 2021 - Present", "Engineer at Contoso 2021 - Present", CandidateFact.ResumeSource, Source())
            .SetVerification(true, Guid.NewGuid());

        var edited = imported.Edit(" Senior Engineer at Contoso ", " Senior Engineer at Contoso, 2021 to now ");

        Assert.Equal(("Senior Engineer at Contoso", "Senior Engineer at Contoso, 2021 to now"), (edited.Name, edited.Value));
        Assert.False(edited.IsVerified);
        Assert.Null(edited.VerifiedBy);
        Assert.Null(edited.VerifiedAt);
        Assert.False(edited.IsTrusted());
        // It is still a fact read from a document: it waits for review and still shows the text it was read from.
        Assert.True(edited.NeedsReview());
        Assert.Equal((imported.Id, imported.FactType, imported.SourceType, imported.SourceReference, imported.CreatedAt),
            (edited.Id, edited.FactType, edited.SourceType, edited.SourceReference, edited.CreatedAt));
        Assert.Equal(imported.Provenance, edited.Provenance);
    }

    [Fact]
    public void Edit_WithTheSameWording_ChangesNothing_SoTheVerificationStays()
    {
        var verified = CandidateFact.Create("SKILL", "Kubernetes", "3 years in production", "typed in").SetVerification(true, Guid.NewGuid());

        Assert.Same(verified, verified.Edit("Kubernetes", "3 years in production"));
        Assert.Same(verified, verified.Edit("  Kubernetes ", " 3 years in production  "));
        // Letter case is part of the wording.
        Assert.False(verified.Edit("kubernetes", "3 years in production").IsVerified);
    }

    [Theory]
    [InlineData("", "value")]
    [InlineData("   ", "value")]
    [InlineData("name", "")]
    [InlineData("name", "  ")]
    public void Edit_RequiresANameAndAValue(string name, string value)
    {
        var fact = CandidateFact.Create("SKILL", "Kubernetes", "3 years in production", "typed in");

        Assert.Throws<ArgumentException>(() => fact.Edit(name, value));
    }

    [Fact]
    public void MergeFrom_TakesInTheOtherFactsDocuments_AndKeepsItsOwnWordingAndVerification()
    {
        var user = Guid.NewGuid();
        var kept = CandidateFact.CreateImported("SKILL", "REST APIs", "REST APIs", CandidateFact.ResumeSource, Source()).SetVerification(true, user);
        var other = CandidateFact.CreateImported("skill", "REST API", "REST API", CandidateFact.ResumeSource, Source(OtherHash, excerpt: "REST API design"));

        var merged = kept.MergeFrom(other);

        Assert.Equal((kept.Id, kept.FactType, kept.Name, kept.Value, kept.SourceType, kept.SourceReference, kept.CreatedAt),
            (merged.Id, merged.FactType, merged.Name, merged.Value, merged.SourceType, merged.SourceReference, merged.CreatedAt));
        Assert.True(merged.IsTrusted());
        Assert.Equal((user, kept.VerifiedAt), (merged.VerifiedBy, merged.VerifiedAt));
        Assert.Equal([Hash, OtherHash], merged.Provenance.Select(p => p.DocumentHash));
        Assert.Equal("REST API design", merged.Provenance[1].Excerpt);
    }

    [Fact]
    public void MergeFrom_NeverMakesAFactTrusted_NotEvenWhenTheOtherIsVerified()
    {
        var unverified = CandidateFact.CreateImported("SKILL", "Angular", "Angular", CandidateFact.ResumeSource, Source());
        var verified = CandidateFact.CreateImported("SKILL", "Angular 17", "Angular 17", CandidateFact.ResumeSource, Source(OtherHash)).SetVerification(true, Guid.NewGuid());

        var merged = unverified.MergeFrom(verified);

        Assert.Equal(2, merged.Provenance.Count);
        Assert.False(merged.IsVerified);
        Assert.Null(merged.VerifiedBy);
        Assert.Null(merged.VerifiedAt);
        Assert.False(merged.IsTrusted());
        Assert.True(merged.NeedsReview());
    }

    [Fact]
    public void MergeFrom_ListsADocumentBothWereReadFromOnce_AsThisFactRecordedIt_AndChangesNothingWhenThereIsNoOtherDocument()
    {
        var kept = CandidateFact.CreateImported("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source());
        var sameDocument = CandidateFact.CreateImported("SKILL", "C# (.NET)", "C# (.NET)", CandidateFact.ResumeSource, Source(Hash.ToUpperInvariant(), excerpt: "C# (.NET)"));
        var typedIn = CandidateFact.Create("SKILL", "C# 12", "C# 12", "typed in");

        Assert.Same(kept, kept.MergeFrom(sameDocument));
        Assert.Same(kept, kept.MergeFrom(typedIn));
        Assert.Equal("C#, Azure, Kubernetes", Assert.Single(kept.Provenance).Excerpt);
    }

    [Fact]
    public void MergeFrom_KeepsTheDocumentsOldestFirst_AndOnlyTheMostRecent()
    {
        static DateTimeOffset At(int day) => new(2026, 11, day, 9, 0, 0, TimeSpan.Zero);
        static FactProvenance ReadOn(int day) =>
            FactProvenance.Create("resume.docx", day.ToString("x2").PadLeft(64, 'b'), null, null, null, FactProvenance.Heuristic, null, null, At(day));
        var kept = CandidateFact.Create("SKILL", "C#", "C#", "typed in");
        foreach (var day in new[] { 2, 4, 6, 8, 10, 12 }) kept = kept.WithSource(ReadOn(day));
        var other = CandidateFact.Create("SKILL", "C# 12", "C# 12", "typed in");
        foreach (var day in new[] { 1, 3, 5, 7, 9, 11, 13 }) other = other.WithSource(ReadOn(day));

        var merged = kept.MergeFrom(other);

        Assert.Equal(CandidateFact.MaxSources, merged.Provenance.Count);
        Assert.Equal(Enumerable.Range(4, CandidateFact.MaxSources).Select(At), merged.Provenance.Select(p => p.ImportedAt));
    }

    [Fact]
    public void MergeFrom_RefusesTheFactItself_AndAFactOfAnotherType()
    {
        var skill = CandidateFact.Create("SKILL", "Azure", "Azure", "typed in");
        var certification = CandidateFact.Create("CERTIFICATION", "Azure", "AZ-204", "typed in");

        Assert.Throws<ArgumentException>(() => skill.MergeFrom(skill));
        Assert.Throws<ArgumentException>(() => skill.MergeFrom(certification));
        Assert.Throws<ArgumentNullException>(() => skill.MergeFrom(null!));
    }

    [Fact]
    public void Matches_ComparesTypeAndName_IgnoringCaseAndSpacing()
    {
        var fact = CandidateFact.Create("SKILL", "ASP.NET  Core", "ASP.NET Core", "typed in");

        Assert.True(fact.Matches("skill", " asp.net core "));
        Assert.False(fact.Matches("CERTIFICATION", "ASP.NET Core"));
        Assert.False(fact.Matches("SKILL", "ASP.NET"));
        Assert.True(fact.HasValue("asp.net   core"));
        Assert.False(fact.HasValue("ASP.NET"));
    }

    [Fact]
    public void Provenance_Excerpt_IsNeverLongerThan300Characters_HoweverTheRecordIsBuilt()
    {
        var tooLong = new string('x', 5000);

        var created = Source(excerpt: tooLong);
        var constructed = new FactProvenance("resume.docx", Hash, null, null, tooLong, FactProvenance.Heuristic, null, null, DateTimeOffset.UtcNow);
        var copied = Source() with { Excerpt = tooLong };
        var deserialized = JsonSerializer.Deserialize<FactProvenance>(JsonSerializer.Serialize(new { documentName = "resume.docx", documentHash = Hash, excerpt = tooLong, method = "HEURISTIC", importedAt = DateTimeOffset.UtcNow }, StoreJson), StoreJson)!;

        foreach (var provenance in new[] { created, constructed, copied, deserialized })
        {
            Assert.Equal(FactProvenance.MaxExcerptLength, provenance.Excerpt!.Length);
            Assert.EndsWith("…", provenance.Excerpt);
        }
        Assert.Equal(new string('y', 300), Source(excerpt: new string('y', 300)).Excerpt);
        Assert.Null(Source(excerpt: "   ").Excerpt);
    }

    [Fact]
    public void Provenance_Create_RequiresARealHashAndAKnownMethod()
    {
        var at = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() => FactProvenance.Create("resume.docx", "not-a-hash", null, null, null, FactProvenance.Heuristic, null, null, at));
        Assert.Throws<ArgumentException>(() => FactProvenance.Create("resume.docx", Hash, null, null, null, "GUESSED", null, null, at));
        Assert.Throws<ArgumentException>(() => FactProvenance.Create(" ", Hash, null, null, null, FactProvenance.Heuristic, null, null, at));
        Assert.Throws<ArgumentException>(() => FactProvenance.Create("resume.docx", Hash, null, null, null, FactProvenance.Llm, null, null, at));
        Assert.Throws<ArgumentOutOfRangeException>(() => FactProvenance.Create("resume.docx", Hash, null, -1, null, FactProvenance.Heuristic, null, null, at));
    }

    [Fact]
    public void Provenance_Create_RecordsTheModelOnlyWhenAModelExtractedTheFact()
    {
        var at = DateTimeOffset.UtcNow;

        var byRules = FactProvenance.Create("resume.docx", Hash.ToUpperInvariant(), " Skills ", 2, "C#", FactProvenance.Heuristic, "OpenAI", "gpt-4o-mini", at);
        var byModel = FactProvenance.Create("resume.docx", Hash, null, null, "C#", FactProvenance.Llm, " OpenAI ", " gpt-4o-mini ", at);

        Assert.Null(byRules.LlmProvider);
        Assert.Null(byRules.LlmModel);
        Assert.Equal(Hash, byRules.DocumentHash);
        Assert.Equal("Skills", byRules.Section);
        Assert.Equal("OpenAI", byModel.LlmProvider);
        Assert.Equal("gpt-4o-mini", byModel.LlmModel);
    }

    [Fact]
    public void Fact_WithProvenance_SurvivesAJsonRoundTrip()
    {
        var user = Guid.NewGuid();
        var original = CandidateFact.CreateImported("CERTIFICATION", "Azure Developer Associate", "Azure Developer Associate", CandidateFact.ResumeSource, Source(method: FactProvenance.Llm))
            .WithSource(Source(OtherHash))
            .SetVerification(true, user);

        var json = JsonSerializer.Serialize(new List<CandidateFact> { original }, StoreJson);
        var loaded = Assert.Single(JsonSerializer.Deserialize<List<CandidateFact>>(json, StoreJson)!);

        Assert.Equal(original.Id, loaded.Id);
        Assert.Equal(original.Name, loaded.Name);
        Assert.True(loaded.IsVerified);
        Assert.Equal(user, loaded.VerifiedBy);
        Assert.Equal(original.VerifiedAt, loaded.VerifiedAt);
        Assert.Equal(2, loaded.Provenance.Count);
        Assert.Equal(original.Provenance[0], loaded.Provenance[0]);
        Assert.Equal(original.Provenance[1], loaded.Provenance[1]);
        Assert.Equal("OpenAI", loaded.Provenance[0].LlmProvider);
        Assert.Equal("gpt-4o-mini", loaded.Provenance[0].LlmModel);
    }

    [Fact]
    public void Fact_WrittenByAnEarlierVersion_LoadsWithoutProvenanceOrVerifier()
    {
        // Exactly what earlier versions stored: no "verifiedBy" and no "provenance".
        const string earlier = """
            [
              {
                "id": "0b7c1f5e-6a43-4a0e-9a53-1d2b5b8f6c11",
                "factType": "SKILL",
                "name": "C#",
                "value": "C#",
                "sourceType": "RESUME",
                "sourceReference": "master-resume.docx",
                "isVerified": true,
                "verifiedAt": "2026-10-20T08:15:30.1234567+00:00",
                "createdAt": "2026-10-20T08:15:30.1234567+00:00",
                "updatedAt": "2026-10-20T08:15:30.1234567+00:00"
              }
            ]
            """;

        var fact = Assert.Single(JsonSerializer.Deserialize<List<CandidateFact>>(earlier, StoreJson)!);

        Assert.Equal(Guid.Parse("0b7c1f5e-6a43-4a0e-9a53-1d2b5b8f6c11"), fact.Id);
        Assert.Equal("C#", fact.Name);
        Assert.Equal("RESUME", fact.SourceType);
        Assert.True(fact.IsVerified);
        Assert.Null(fact.VerifiedBy);
        Assert.Empty(fact.Provenance);
    }

    [Fact]
    public void Fact_WithANullProvenanceList_LoadsAsHavingNone()
    {
        var json = JsonSerializer.Serialize(CandidateFact.Create("SKILL", "C#", "C#", "typed in"), StoreJson).Replace("\"provenance\": []", "\"provenance\": null");
        Assert.Contains("\"provenance\": null", json);

        var fact = JsonSerializer.Deserialize<CandidateFact>(json, StoreJson)!;

        Assert.NotNull(fact.Provenance);
        Assert.Empty(fact.Provenance);
    }

    [Fact]
    public void StoredJson_KeepsEveryPropertyEarlierVersionsRead()
    {
        var json = JsonSerializer.Serialize(CandidateFact.Create("SKILL", "C#", "C#", "typed in"), StoreJson);
        using var document = JsonDocument.Parse(json);
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToList();

        foreach (var earlier in new[] { "id", "factType", "name", "value", "sourceType", "sourceReference", "isVerified", "verifiedAt", "createdAt", "updatedAt" })
            Assert.Contains(earlier, names);
        Assert.Equal(["provenance", "verifiedBy"], names.Except(["id", "factType", "name", "value", "sourceType", "sourceReference", "isVerified", "verifiedAt", "createdAt", "updatedAt"]).Order());
    }
}
