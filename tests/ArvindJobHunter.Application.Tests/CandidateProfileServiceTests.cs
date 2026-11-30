using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

public sealed class CandidateProfileServiceTests
{
    private static readonly Guid User = Guid.Parse("7b0f6f0e-2a55-4c6b-9d59-0d6f1f4b9a10");

    private readonly InMemoryCandidateProfileRepository repository = new();
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();
    private readonly CandidateProfileService service;

    public CandidateProfileServiceTests()
    {
        service = new CandidateProfileService(repository, new AuditService(auditStore, NullLogger<AuditService>.Instance), NullLogger<CandidateProfileService>.Instance);
    }

    [Fact]
    public async Task UpdateAsync_CreatesProfileWhenItDoesNotExist()
    {
        var id = Guid.NewGuid();

        var profile = await service.UpdateAsync(
            id,
            "Jordan Avery",
            "Senior Software Engineer",
            "Contoso",
            User,
            CancellationToken.None);

        Assert.Equal(id, profile.Id);
        Assert.Equal("Jordan Avery", profile.Name);
        Assert.Equal("Senior Software Engineer", profile.CurrentRole);
        Assert.Equal("Contoso", profile.CurrentCompany);
    }

    [Fact]
    public async Task UpdateAsync_UpdatesExistingProfileWithoutChangingIdentity()
    {
        var id = Guid.NewGuid();

        await service.UpdateAsync(id, "Jordan Avery", "Senior Software Engineer", "Contoso", User, CancellationToken.None);
        var updated = await service.UpdateAsync(id, "Jordan Avery", "AI Software Engineer", null, User, CancellationToken.None);

        Assert.Equal(id, updated.Id);
        Assert.Equal("AI Software Engineer", updated.CurrentRole);
        Assert.Null(updated.CurrentCompany);
        Assert.Single(repository.Profiles);
    }

    [Fact]
    public async Task UpdateAsync_KeepsEachChangeInTheHistory_AndWritesItToTheAuditTrailWithTheValuesBeforeAndAfter()
    {
        var id = Guid.NewGuid();

        var created = await service.UpdateAsync(id, "Jordan Avery", "Backend Engineer", null, User, CancellationToken.None);
        Assert.Equal(1, created.Revision);
        Assert.Equal([CandidateProfile.NameField, CandidateProfile.CurrentRoleField], created.History.Select(change => change.Field));
        Assert.Equal("PROFILE_UPDATED", auditStore.Events[^1].Action);
        Assert.Equal("NAME: (none) -> \"Jordan Avery\"; CURRENT_ROLE: (none) -> \"Backend Engineer\"", auditStore.Events[^1].Details);

        var updated = await service.UpdateAsync(id, "Jordan Avery", "Senior Backend Engineer", "Contoso", User, CancellationToken.None);

        Assert.Equal(2, updated.Revision);
        var latest = updated.History.Where(change => change.Revision == 2).ToList();
        Assert.Equal([(CandidateProfile.CurrentRoleField, "Backend Engineer", "Senior Backend Engineer"), (CandidateProfile.CurrentCompanyField, null, "Contoso")],
            latest.Select(change => (change.Field, change.From, change.To)));
        Assert.All(latest, change => Assert.Equal((ProfileChange.Manual, (string?)null, updated.UpdatedAt), (change.Source, change.SourceReference, (DateTimeOffset?)change.At)));
        var entry = auditStore.Events[^1];
        Assert.Equal(("PROFILE_UPDATED", "CandidateProfile", id.ToString(), User), (entry.Action, entry.TargetType, entry.TargetId, entry.UserId));
        Assert.Equal("CURRENT_ROLE: \"Backend Engineer\" -> \"Senior Backend Engineer\"; CURRENT_COMPANY: (none) -> \"Contoso\"", entry.Details);
        Assert.Equal(2, repository.Saves);
    }

    [Fact]
    public async Task UpdateAsync_WithTheValuesAlreadySaved_WritesNothing()
    {
        var id = Guid.NewGuid();
        var created = await service.UpdateAsync(id, "Jordan Avery", "Backend Engineer", "Contoso", User, CancellationToken.None);
        var (saves, events, updatedAt) = (repository.Saves, auditStore.Events.Count, created.UpdatedAt);

        var same = await service.UpdateAsync(id, " Jordan Avery ", "Backend Engineer", "Contoso ", User, CancellationToken.None);

        Assert.Equal((1, updatedAt), (same.Revision, same.UpdatedAt));
        Assert.Equal((saves, events), (repository.Saves, auditStore.Events.Count));
    }

    [Fact]
    public async Task UpdateAsync_FromAResumeImport_RecordsTheDocument_AndIsAuditedAsAccepted()
    {
        var id = Guid.NewGuid();
        await service.UpdateAsync(id, "Jordan Avery", "Backend Engineer", null, User, CancellationToken.None);

        var updated = await service.UpdateAsync(id, "Jordan Avery", "Senior Backend Engineer", null, User, CancellationToken.None, ProfileChange.ResumeImport, "master-resume.docx");

        var change = Assert.Single(updated.History, change => change.Revision == 2);
        Assert.Equal((ProfileChange.ResumeImport, "master-resume.docx"), (change.Source, change.SourceReference));
        Assert.Equal("PROFILE_UPDATED_FROM_IMPORT", auditStore.Events[^1].Action);
        Assert.Equal("CURRENT_ROLE: \"Backend Engineer\" -> \"Senior Backend Engineer\"; accepted from master-resume.docx", auditStore.Events[^1].Details);
    }

    private sealed class InMemoryCandidateProfileRepository : ICandidateProfileRepository
    {
        public List<CandidateProfile> Profiles { get; } = [];
        public int Saves { get; private set; }

        public Task<CandidateProfile?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Profiles.SingleOrDefault(profile => profile.Id == id));

        public Task SaveAsync(CandidateProfile profile, CancellationToken cancellationToken)
        {
            Saves++;
            if (!Profiles.Contains(profile))
            {
                Profiles.Add(profile);
            }

            return Task.CompletedTask;
        }
    }
}