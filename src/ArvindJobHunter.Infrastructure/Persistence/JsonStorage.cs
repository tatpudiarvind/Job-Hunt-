using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Infrastructure.Persistence;

/// <summary>How the data files are written and read. The API has serializer options of its own.</summary>
internal static class JsonStorage
{
    /// <summary>Everything that is written as it is.</summary>
    private static readonly JsonSerializerOptions Plain = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly JsonSerializerOptions Options = new(Plain)
    {
        Converters = { new StoredSponsorshipEvidenceConverter(Plain) }
    };
}

/// <summary>
/// Writes a sponsorship status so that a build from before the status had five values can still read the file.
/// <para>
/// Such a build knows UNKNOWN, MENTIONED and EXCLUDED. Given any other name in "status" it cannot read the entry,
/// takes the whole of jobs.json for damaged, sets it aside and starts with an empty list. The data folder is the
/// same for every build that is started from one checkout, so going back to an earlier branch would do exactly
/// that. Therefore "status" always holds one of those three names, and a status that has no such name is written
/// beside it as "reading". This build reads "reading" where there is one and "status" where there is none, which
/// is also how a file written by an earlier build is read.
/// </para>
/// <para>
/// A name in "reading" that this build does not know is passed over, and "status" stands: a later build can add a
/// status without this one losing the file.
/// </para>
/// </summary>
internal sealed class StoredSponsorshipEvidenceConverter(JsonSerializerOptions plain) : JsonConverter<SponsorshipEvidence>
{
    internal const string Reading = "reading";

    private readonly string status = plain.PropertyNamingPolicy?.ConvertName(nameof(SponsorshipEvidence.Status)) ?? nameof(SponsorshipEvidence.Status);

    /// <summary>
    /// The nearest name an earlier build knows. Anything it has no name for is UNKNOWN to it, which is what it
    /// called a posting it could say nothing about; a status added later falls here as well.
    /// </summary>
    internal static SponsorshipStatus KnownToEarlierBuilds(SponsorshipStatus current) => current switch
    {
        SponsorshipStatus.MENTIONED or SponsorshipStatus.EXCLUDED => current,
        SponsorshipStatus.EXPLICITLY_AVAILABLE or SponsorshipStatus.POSSIBLE_OR_CONSIDERED => SponsorshipStatus.MENTIONED,
        SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE => SponsorshipStatus.EXCLUDED,
        _ => SponsorshipStatus.UNKNOWN
    };

    public override SponsorshipEvidence? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (JsonNode.Parse(ref reader) is not JsonObject stored) throw new JsonException("What a job says about sponsorship must be an object.");
        var reading = stored[Reading];
        stored.Remove(Reading);
        if (reading is JsonValue value && value.TryGetValue<string>(out var name)
            && Enum.GetNames<SponsorshipStatus>().Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            stored[status] = name;
        }

        return stored.Deserialize<SponsorshipEvidence>(plain);
    }

    public override void Write(Utf8JsonWriter writer, SponsorshipEvidence value, JsonSerializerOptions options)
    {
        var stored = JsonSerializer.SerializeToNode(value, plain)!.AsObject();
        var known = KnownToEarlierBuilds(value.Status);
        if (known != value.Status)
        {
            var written = stored[status]!.GetValue<string>();
            stored.Insert(stored.IndexOf(status) + 1, Reading, written);
            stored[status] = JsonSerializer.SerializeToNode(known, plain);
        }

        stored.WriteTo(writer, plain);
    }
}
