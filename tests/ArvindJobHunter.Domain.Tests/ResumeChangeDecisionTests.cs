using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>
/// The user decides on each proposed resume change. Only accepted changes are approved and written; a version stored
/// before changes had decisions keeps the payload, and so the approval hash, of its time.
/// </summary>
public sealed class ResumeChangeDecisionTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private static ResumeChange Change(string oldText, string newText, string? id = null, string? decision = null) =>
        new("SUMMARY", oldText, newText, ["CandidateFact:C#"], id, decision);

    private static ResumeVersion Proposed() =>
        ResumeVersion.Propose(Guid.NewGuid(), "master.docx", [Change("a", "A"), Change("b", "B"), Change("c", "C")]);

    // A version as an earlier build stored it: no ids and no decisions.
    private static ResumeVersion Legacy(params ResumeChange[] changes) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "master.docx", null, ResumeVersionStatus.APPROVED, changes, Guid.NewGuid(), At, At);

    [Fact]
    public void AProposedVersion_WaitsForADecisionOnEveryChange_AndPutsNothingUpForApproval()
    {
        var version = Proposed();

        Assert.Equal(["c1", "c2", "c3"], version.Changes.Select(c => c.Id));
        Assert.All(version.Changes, c => Assert.Equal(ResumeChange.Proposed, c.Decision));
        Assert.All(version.Changes, c => Assert.Null(c.DecidedAt));
        Assert.Empty(version.AcceptedChanges());
        Assert.Equal("", version.PayloadForApproval());
    }

    [Fact]
    public void AProposedVersion_DoesNotKeepADecisionTheChangesCameWith()
    {
        var version = ResumeVersion.Propose(Guid.NewGuid(), "master.docx", [Change("a", "A", decision: ResumeChange.Accepted) with { DecidedAt = At }]);

        Assert.Equal(ResumeChange.Proposed, Assert.Single(version.Changes).Decision);
        Assert.Null(version.Changes[0].DecidedAt);
        Assert.Empty(version.AcceptedChanges());
    }

    [Fact]
    public void OnlyAcceptedChanges_AreInThePayload_InTheirOrder()
    {
        var version = Proposed()
            .WithDecision("c3", ResumeChange.Accepted, At)
            .WithDecision("c2", ResumeChange.Rejected, At)
            .WithDecision("c1", ResumeChange.Accepted, At);

        Assert.Equal(["c1", "c3"], version.AcceptedChanges().Select(c => c.Id));
        Assert.Equal("SUMMARY|a|A\nSUMMARY|c|C", version.PayloadForApproval());
        Assert.Equal(At, version.Changes[1].DecidedAt);
        Assert.Equal(ResumeChange.Rejected, version.Changes[1].Decision);
    }

    [Fact]
    public void UndoingADecision_LeavesTheChangeUndecided()
    {
        var version = Proposed().WithDecision("c1", ResumeChange.Accepted, At).WithDecision("c1", ResumeChange.Proposed, At.AddMinutes(1));

        Assert.Equal(ResumeChange.Proposed, version.Changes[0].Decision);
        Assert.Null(version.Changes[0].DecidedAt);
        Assert.Equal(At.AddMinutes(1), version.UpdatedAt);
        Assert.Empty(version.AcceptedChanges());
    }

    [Fact]
    public void ADecisionThatChangesTheAcceptedSet_VoidsTheApprovalAskedForBefore()
    {
        var approvalId = Guid.NewGuid();
        var approved = Proposed().WithDecision("c1", ResumeChange.Accepted, At).WithApproval(approvalId).MarkApproved();

        var widened = approved.WithDecision("c2", ResumeChange.Accepted, At);
        var narrowed = approved.WithDecision("c1", ResumeChange.Rejected, At);

        foreach (var version in new[] { widened, narrowed })
        {
            Assert.Null(version.ApprovalId);
            Assert.Equal(ResumeVersionStatus.PROPOSED, version.Status);
        }
    }

    [Fact]
    public void ADecisionThatLeavesTheAcceptedSetAsItWas_KeepsTheApproval()
    {
        var approvalId = Guid.NewGuid();
        var approved = Proposed().WithDecision("c1", ResumeChange.Accepted, At).WithApproval(approvalId).MarkApproved();

        // c2 was not accepted, and still is not.
        var version = approved.WithDecision("c2", ResumeChange.Rejected, At);

        Assert.Equal(approvalId, version.ApprovalId);
        Assert.Equal(ResumeVersionStatus.APPROVED, version.Status);
        Assert.Equal(ResumeChange.Rejected, version.Changes[1].Decision);
    }

    [Theory]
    [InlineData("accepted")]
    [InlineData("APPROVED")]
    [InlineData("")]
    public void ADecision_IsOneOfThree(string decision) =>
        Assert.Throws<ArgumentException>(() => Proposed().WithDecision("c1", decision, At));

    [Fact]
    public void ADecision_NeedsAChangeOfTheVersion() =>
        Assert.Throws<KeyNotFoundException>(() => Proposed().WithDecision("c9", ResumeChange.Accepted, At));

    [Fact]
    public void AVersionStoredBeforeDecisions_CountsEveryChangeAsAccepted_AndKeepsThePayloadOfItsTime()
    {
        var version = Legacy(Change("a", "A"), Change("b", "B"));

        Assert.Equal(2, version.AcceptedChanges().Count);
        Assert.Equal("SUMMARY|a|A\nSUMMARY|b|B", version.PayloadForApproval());
    }

    [Fact]
    public void AVersionStoredBeforeDecisions_IsGivenTheSameIdsEachTimeItIsRead()
    {
        var version = Legacy(Change("a", "A"), Change("b", "B"));

        Assert.Equal(["c1", "c2"], version.WithChangeIds().Changes.Select(c => c.Id));
        Assert.Equal(["c1", "c2"], version.WithChangeIds().Changes.Select(c => c.Id));
        Assert.Equal(version.PayloadForApproval(), version.WithChangeIds().PayloadForApproval());
    }

    [Fact]
    public void AMissingId_IsNotGivenOneAnotherChangeAlreadyHas()
    {
        var version = Legacy(Change("a", "A"), Change("b", "B", id: "c1"), Change("c", "C"));

        Assert.Equal(["c2", "c1", "c3"], version.WithChangeIds().Changes.Select(c => c.Id));
    }

    [Fact]
    public void AcceptingAChangeStoredBeforeDecisions_KeepsTheApprovalOfItsTime_AndRejectingItVoidsIt()
    {
        var version = Legacy(Change("a", "A"), Change("b", "B"));

        var accepted = version.WithDecision("c1", ResumeChange.Accepted, At);
        var rejected = version.WithDecision("c1", ResumeChange.Rejected, At);

        Assert.Equal(version.ApprovalId, accepted.ApprovalId);
        Assert.Equal(ResumeVersionStatus.APPROVED, accepted.Status);
        Assert.Null(rejected.ApprovalId);
        Assert.Equal(ResumeVersionStatus.PROPOSED, rejected.Status);
        Assert.Equal("SUMMARY|b|B", rejected.PayloadForApproval());
    }
}
