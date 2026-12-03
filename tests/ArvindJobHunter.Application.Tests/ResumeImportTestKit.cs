using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>The resume import services wired to in-memory stores, a real temporary resume file and a clock the test controls.</summary>
internal sealed class ResumeImportTestKit : IDisposable
{
    public static readonly Guid User = Guid.Parse("7b0f6f0e-2a55-4c6b-9d59-0d6f1f4b9a10");

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-import-tests-{Guid.NewGuid():N}");

    public ResumeImportTestKit(ILlmProvider? llm = null, JobSearchPreferences? searchPreferences = null)
    {
        Directory.CreateDirectory(directory);
        ResumePath = Path.Combine(directory, "master-resume.docx");
        Llm = llm ?? new ScriptedLlm(LlmProviders.Demo, _ => throw new InvalidOperationException("The offline provider must not be called."));
        Preferences = new InMemoryPreferences(searchPreferences ?? new JobSearchPreferences());
        Audit = new AuditService(AuditStore, NullLogger<AuditService>.Instance);
        FactService = new CandidateFactService(Facts, Audit, NullLogger<CandidateFactService>.Instance);
        ProfileService = new CandidateProfileService(Profiles, Audit, NullLogger<CandidateProfileService>.Instance);
        Previews = new ResumeImportPreviewStore(Clock);
        Service = new ResumeAnalysisService(Documents, new FixedLlmResolver(Llm), ProfileService, FactService, Preferences, Previews, Audit, NullLogger<ResumeAnalysisService>.Instance);
    }

    public string ResumePath { get; }
    public MutableClock Clock { get; } = new();
    public ILlmProvider Llm { get; }
    public InMemoryRepository<CandidateFact> Facts { get; } = new(f => f.Id);
    public RecordingAuditStore AuditStore { get; } = new();
    public InMemoryProfiles Profiles { get; } = new();
    public InMemoryPreferences Preferences { get; }
    public StubDocuments Documents { get; } = new();
    public AuditService Audit { get; }
    public CandidateFactService FactService { get; }
    public CandidateProfileService ProfileService { get; }
    public ResumeImportPreviewStore Previews { get; }
    public ResumeAnalysisService Service { get; }

    /// <summary>Writes the resume file (so it has a real hash) and sets the paragraphs the document reader returns for it.</summary>
    public string WriteResume(params string[] paragraphs)
    {
        File.WriteAllText(ResumePath, string.Join("\n", paragraphs));
        Documents.Paragraphs = paragraphs.Select((text, index) => new ResumeParagraph(index, text, null)).ToList();
        return ApplicationPackageService.FileHash(ResumePath);
    }

    public Task<IReadOnlyList<CandidateFact>> AllFactsAsync() => Facts.ListAsync(CancellationToken.None);

    public async Task<CandidateFact> AddManualFactAsync(string factType, string name, string value, bool verified)
    {
        var fact = await FactService.AddAsync(factType, name, value, "typed in", User, CancellationToken.None);
        return verified ? (await FactService.SetVerificationAsync(fact.Id, true, User, CancellationToken.None))! : fact;
    }

    public IReadOnlyList<string> AuditActions => AuditStore.Events.Select(e => e.Action).ToList();

    public void Dispose()
    {
        try { if (Directory.Exists(directory)) Directory.Delete(directory, true); } catch (IOException) { /* best effort */ }
    }

    public sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    public sealed class StubDocuments : IResumeDocumentService
    {
        public IReadOnlyList<ResumeParagraph> Paragraphs { get; set; } = [];
        public Exception? ReadFailure { get; set; }

        public Task<ResumeDocument> ReadAsync(string path, CancellationToken cancellationToken) =>
            ReadFailure is null ? Task.FromResult(new ResumeDocument(Paragraphs)) : Task.FromException<ResumeDocument>(ReadFailure);

        public Task<ResumeChangeReport> ApplyChangesAsync(string masterPath, string outputPath, IReadOnlyList<ResumeChange> changes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    public sealed class FixedLlmResolver(ILlmProvider provider) : ILlmProviderResolver
    {
        public Task<ILlmProvider> ResolveAsync(CancellationToken cancellationToken) => Task.FromResult(provider);
    }

    /// <summary>A provider that answers with what the test scripts and remembers every request it was sent.</summary>
    public sealed class ScriptedLlm(string name, Func<LlmRequest, string> answer, string model = "test-model") : ILlmProvider
    {
        public List<LlmRequest> Requests { get; } = [];
        public string Name => name;
        public bool IsConfigured => true;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new LlmResponse(answer(request), name, model));
        }
    }

    public sealed class InMemoryRepository<T>(Func<T, Guid> id) : IRepository<T> where T : class
    {
        private readonly List<T> items = [];
        public int Writes { get; private set; }

        /// <summary>Runs before each write. A test sets it to make a write take time, as a write to disk does.</summary>
        public Func<Task>? BeforeWrite { get; set; }

        public Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<T>>(items.ToList());
        public Task<T?> GetAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult(items.FirstOrDefault(i => id(i) == key));

        public async Task UpsertAsync(T item, CancellationToken cancellationToken)
        {
            if (BeforeWrite is not null) await BeforeWrite();
            // As a store on disk does, a write refuses to start once its request was cancelled.
            cancellationToken.ThrowIfCancellationRequested();
            Writes++;
            var index = items.FindIndex(i => id(i) == id(item));
            if (index >= 0) items[index] = item; else items.Add(item);
        }

        public Task<bool> DeleteAsync(Guid key, CancellationToken cancellationToken)
        {
            Writes++;
            return Task.FromResult(items.RemoveAll(i => id(i) == key) > 0);
        }
    }

    public sealed class RecordingAuditStore : IAuditStore
    {
        public List<AuditEvent> Events { get; } = [];

        public Task AddAsync(AuditEvent entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Events.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditEvent>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AuditEvent>>(Events.ToList());
    }

    public sealed class InMemoryProfiles : ICandidateProfileRepository
    {
        public CandidateProfile? Current { get; private set; }
        public int Saves { get; private set; }
        public Task<CandidateProfile?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Current?.Id == id ? Current : null);

        public Task SaveAsync(CandidateProfile profile, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Current = profile;
            Saves++;
            return Task.CompletedTask;
        }
    }

    public sealed class InMemoryPreferences(JobSearchPreferences initial) : IJobSearchPreferencesProvider
    {
        public JobSearchPreferences Value { get; private set; } = initial;
        public int Saves { get; private set; }
        public Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Value);

        public Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Value = preferences;
            Saves++;
            return Task.CompletedTask;
        }
    }
}
