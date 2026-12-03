using System.Buffers;
using System.Text.Json;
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
/// <para>
/// A file that was changed by hand is read as the plain reader would read it: of a name that stands twice the last
/// one counts, and a number that is no status is read as UNKNOWN, which is also what is written for it.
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
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("What a job says about sponsorship must be an object.");
        // Of a name that stands twice, the last one counts, as it does for every other entry of the file.
        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject()) properties[property.Name] = property.Value;
        var name = properties.Remove(Reading, out var reading) && reading.ValueKind == JsonValueKind.String
            ? Enum.GetNames<SponsorshipStatus>().FirstOrDefault(known => known.Equals(reading.GetString(), StringComparison.OrdinalIgnoreCase))
            : null;

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in properties)
            {
                if (name is not null && key == status) continue;
                writer.WritePropertyName(key);
                value.WriteTo(writer);
            }

            if (name is not null) writer.WriteString(status, name);
            writer.WriteEndObject();
        }

        var evidence = JsonSerializer.Deserialize<SponsorshipEvidence>(buffer.WrittenSpan, plain);
        // A number that is no status says nothing that could be acted on.
        return evidence is not null && !Enum.IsDefined(evidence.Status) ? evidence with { Status = SponsorshipStatus.UNKNOWN } : evidence;
    }

    public override void Write(Utf8JsonWriter writer, SponsorshipEvidence value, JsonSerializerOptions options)
    {
        var known = KnownToEarlierBuilds(value.Status);
        // What is written as the status is the name an earlier build knows. The status itself stands beside it when
        // it is another one, and when it is a status at all.
        var stored = JsonSerializer.SerializeToElement(value with { Status = known }, plain);
        writer.WriteStartObject();
        foreach (var property in stored.EnumerateObject())
        {
            property.WriteTo(writer);
            if (property.NameEquals(status) && known != value.Status && Enum.IsDefined(value.Status)) writer.WriteString(Reading, value.Status.ToString());
        }

        writer.WriteEndObject();
    }
}
