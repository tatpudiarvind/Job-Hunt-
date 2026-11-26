using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// A fact may become trusted only through the user's own action. These tests read the production source and fail when
/// any other code gains a way to mark a fact verified, which is how machine-extracted facts once became trusted.
/// </summary>
public sealed partial class FactVerificationGuardTests
{
    private static readonly string SourceRoot = FindSourceRoot();

    private static IEnumerable<(string File, string Text)> ProductionSource() =>
        Directory.EnumerateDirectories(SourceRoot)
            .Where(project => !project.EndsWith(".Web", StringComparison.OrdinalIgnoreCase)) // the Angular app has no C# and a very large node_modules folder
            .SelectMany(project => Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path)));

    [Fact]
    public void TheProductionSourceIsRead()
    {
        // The other tests in this class would pass vacuously if no source were found.
        var files = ProductionSource().Select(s => s.File).ToList();
        Assert.Contains("CandidateFact.cs", files);
        Assert.Contains("CandidateFactService.cs", files);
        Assert.Contains("ResumeAnalysisService.cs", files);
        Assert.Contains("Program.cs", files);
        Assert.True(files.Count > 80, $"Only {files.Count} source files were found under {SourceRoot}.");
    }

    [Fact]
    public void OnlyTheFactService_SetsVerification_AndTheMigrationOnlyWithdrawsIt()
    {
        var callers = ProductionSource()
            .Where(s => s.File != "CandidateFact.cs")
            .Where(s => SetVerificationCall().IsMatch(s.Text))
            .ToList();

        Assert.Equal(["AutoVerifiedFactMigration.cs", "CandidateFactService.cs"], callers.Select(s => s.File).Order());

        var migration = callers.Single(s => s.File == "AutoVerifiedFactMigration.cs").Text;
        Assert.All(SetVerificationCall().Matches(migration), call => Assert.Equal("false", call.Groups["argument"].Value));

        // In the service the call sits in the one method the verify and invalidate routes reach, and it names the user.
        var service = callers.Single(s => s.File == "CandidateFactService.cs").Text;
        var call = Assert.Single(SetVerificationCall().Matches(service));
        Assert.Equal("verified, userId", call.Groups["argument"].Value);
    }

    [Fact]
    public void NoProductionCode_SetsTheVerifiedFlag_OrBuildsAFactDirectly()
    {
        // Outside the domain record, nothing assigns the flag (to any value) or calls the constructor that takes it.
        var offenders = ProductionSource()
            .Where(s => s.File != "CandidateFact.cs")
            .Where(s => VerifiedFlagAssignment().IsMatch(s.Text) || FactConstructorCall().IsMatch(s.Text))
            .Select(s => s.File)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void OnlyTheMigration_NamesAVerifier_AndOnlyTheUserTheAuditTrailRecords()
    {
        // A verified document fact is trusted once it names the user who verified it, so naming one is guarded like
        // the flag itself.
        var assigning = ProductionSource()
            .Where(s => s.File != "CandidateFact.cs")
            .Where(s => VerifierAssignment().IsMatch(s.Text))
            .Select(s => s.File)
            .ToList();
        Assert.Empty(assigning);

        var caller = Assert.Single(ProductionSource(), s => s.File != "CandidateFact.cs" && WithVerifierCall().IsMatch(s.Text));
        Assert.Equal("AutoVerifiedFactMigration.cs", caller.File);
        var call = Assert.Single(WithVerifierCall().Matches(caller.Text));
        Assert.Equal("decision.UserId", call.Groups["argument"].Value);
    }

    [Fact]
    public void OnlyTheVerifyAndInvalidateRoutes_ReachTheServiceMethodThatVerifies()
    {
        var callers = ProductionSource()
            .Where(s => s.File != "CandidateFactService.cs")
            .Where(s => s.Text.Contains("SetVerificationAsync", StringComparison.Ordinal))
            .Select(s => s.File)
            .ToList();

        Assert.Equal(["CandidateFactEndpoints.cs"], callers);
    }

    [Fact]
    public void WhatUsesFacts_AsksWhetherAFactIsTrusted_NotWhetherItIsMarkedVerified()
    {
        // The stored flag alone does not make a fact usable (CandidateFact.IsTrusted). Only the migration reads it,
        // to find the facts whose flag was set by nobody.
        var readers = ProductionSource()
            .Where(s => s.File != "CandidateFact.cs")
            .Where(s => VerifiedFlagRead().IsMatch(s.Text))
            .Select(s => s.File)
            .ToList();

        Assert.Equal(["AutoVerifiedFactMigration.cs"], readers);
    }

    [Fact]
    public void ResumeImport_NeverCallsTheVerificationMethod()
    {
        foreach (var (file, text) in ProductionSource().Where(s => s.File is "ResumeAnalysisService.cs" or "ResumeTextExtractor.cs" or "ResumeEvidenceLocator.cs" or "ResumeImportPreviewStore.cs" or "ResumeImportEndpoints.cs"))
        {
            Assert.False(text.Contains("SetVerification", StringComparison.Ordinal), $"{file} must not verify facts.");
        }
    }

    private static string FindSourceRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ArvindJobHunter.slnx"))) return Path.Combine(directory.FullName, "src");
        }

        throw new InvalidOperationException($"The solution folder was not found above {AppContext.BaseDirectory}; the guard tests need the source tree.");
    }

    [GeneratedRegex(@"\.SetVerification\s*\((?<argument>[^)]*)\)")]
    private static partial Regex SetVerificationCall();

    // "IsVerified = …" in an initializer or a with-expression, and "IsVerified: …" as a named argument; not "==".
    [GeneratedRegex(@"\bIsVerified\s*(?:=(?!=)|:)")]
    private static partial Regex VerifiedFlagAssignment();

    [GeneratedRegex(@"\bVerifiedBy\s*(?:=(?!=)|:)")]
    private static partial Regex VerifierAssignment();

    [GeneratedRegex(@"\.WithVerifier\s*\((?<argument>[^)]*)\)")]
    private static partial Regex WithVerifierCall();

    // The flag read from an object ("fact.IsVerified"); not the word in a comment or a declaration.
    [GeneratedRegex(@"\.IsVerified\b(?!"")")]
    private static partial Regex VerifiedFlagRead();

    [GeneratedRegex(@"new\s+CandidateFact\s*\(")]
    private static partial Regex FactConstructorCall();
}
