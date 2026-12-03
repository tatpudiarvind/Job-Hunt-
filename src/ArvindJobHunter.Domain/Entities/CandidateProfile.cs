namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// The candidate's name, current role and current company. Every change the user makes or accepts is kept in
/// <see cref="History"/> with its time, the value before and after, and how it was made; <see cref="Revision"/> counts
/// the changes. A profile written by an earlier version has no times and no history: those versions recorded none.
/// </summary>
public sealed class CandidateProfile
{
    public const string NameField = "NAME";
    public const string CurrentRoleField = "CURRENT_ROLE";
    public const string CurrentCompanyField = "CURRENT_COMPANY";

    /// <summary>The most recent field changes are kept; older ones are dropped beyond this number.</summary>
    public const int MaxHistory = 50;

    private List<ProfileChange> history = [];

    private CandidateProfile()
    {
    }

    /// <summary>A new profile. Its first revision records each field it was given, as made by <paramref name="source"/>.</summary>
    public CandidateProfile(Guid id, string name, string currentRole, string? currentCompany, string source = ProfileChange.Manual, string? sourceReference = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Candidate profile id is required.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Candidate name is required.", nameof(name));
        }

        Id = id;
        CreatedAt = DateTimeOffset.UtcNow;
        Apply(name, currentRole, currentCompany, source, sourceReference, CreatedAt.Value);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string CurrentRole { get; private set; } = string.Empty;
    public string? CurrentCompany { get; private set; }

    /// <summary>When the profile was created. Null for a profile an earlier version created: it recorded no time.</summary>
    public DateTimeOffset? CreatedAt { get; private set; }

    /// <summary>When a field last changed. Null for a profile an earlier version wrote, until it next changes.</summary>
    public DateTimeOffset? UpdatedAt { get; private set; }

    /// <summary>How many times the profile changed since times were recorded. Zero for one an earlier version wrote.</summary>
    public int Revision { get; private set; }

    /// <summary>The field changes, oldest first: at most <see cref="MaxHistory"/>, the most recent.</summary>
    public IReadOnlyList<ProfileChange> History => history;

    public byte[] Version { get; private set; } = Array.Empty<byte>();
    public List<CandidateSkill> Skills { get; private set; } = [];
    public List<CandidatePreference> Preferences { get; private set; } = [];

    /// <summary>A profile as it was stored, with its own times and history. Nothing is recorded by restoring it.</summary>
    public static CandidateProfile Restore(Guid id, string name, string currentRole, string? currentCompany,
        DateTimeOffset? createdAt, DateTimeOffset? updatedAt, int revision, IEnumerable<ProfileChange>? history)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Candidate profile id is required.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Candidate name is required.", nameof(name));
        }

        return new CandidateProfile
        {
            Id = id,
            Name = name.Trim(),
            CurrentRole = currentRole.Trim(),
            CurrentCompany = Blank(currentCompany),
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            Revision = Math.Max(0, revision),
            history = (history ?? []).Where(change => change is not null).TakeLast(MaxHistory).ToList()
        };
    }

    /// <summary>
    /// Changes the profile as the user did or accepted. Each field that changes is recorded with the time, the value
    /// before and after and <paramref name="source"/>, and together they make one revision. Values that are the same
    /// as now after trimming change nothing and record nothing. Returns the fields that changed.
    /// </summary>
    public IReadOnlyList<string> Update(string name, string currentRole, string? currentCompany, string source = ProfileChange.Manual, string? sourceReference = null)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(currentRole))
        {
            throw new ArgumentException("Name and current role are required.");
        }

        return Apply(name, currentRole, currentCompany, source, sourceReference, DateTimeOffset.UtcNow);
    }

    private IReadOnlyList<string> Apply(string name, string currentRole, string? currentCompany, string source, string? sourceReference, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("A change needs a source.", nameof(source));
        }

        var (newName, newRole, newCompany) = (name.Trim(), currentRole.Trim(), Blank(currentCompany));
        var revision = Revision + 1;
        var changes = new List<ProfileChange>();
        void Record(string field, string? from, string? to)
        {
            if (!string.Equals(from ?? "", to ?? "", StringComparison.Ordinal))
                changes.Add(new ProfileChange(at, revision, field, Blank(from), Blank(to), source.Trim().ToUpperInvariant(), Blank(sourceReference)));
        }

        Record(NameField, Name, newName);
        Record(CurrentRoleField, CurrentRole, newRole);
        Record(CurrentCompanyField, CurrentCompany, newCompany);
        if (changes.Count == 0) return [];

        (Name, CurrentRole, CurrentCompany) = (newName, newRole, newCompany);
        Revision = revision;
        UpdatedAt = at;
        history = history.Concat(changes).TakeLast(MaxHistory).ToList();
        return changes.Select(change => change.Field).ToList();
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>
/// One field of the profile changed: when, in which revision, the value before and after, and how. The user made
/// every such change, by typing it (<see cref="Manual"/>) or by accepting it from a document (<see cref="ResumeImport"/>,
/// with the document's name as <see cref="SourceReference"/>).
/// </summary>
public sealed record ProfileChange(DateTimeOffset At, int Revision, string Field, string? From, string? To, string Source, string? SourceReference = null)
{
    public const string Manual = "MANUAL";
    public const string ResumeImport = "RESUME_IMPORT";
}