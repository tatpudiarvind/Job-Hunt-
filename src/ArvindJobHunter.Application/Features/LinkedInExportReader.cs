using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>The archive cannot be read as LinkedIn's data export, or it is over a limit. Nothing was kept.</summary>
public sealed class LinkedInExportException(string message) : InvalidOperationException(message);

/// <summary>What was read from the archive, for the user to check before a review, and what was not.</summary>
public sealed record LinkedInExportContent(LinkedInProfileText Profile, IReadOnlyList<string> Notes);

/// <summary>
/// Reads the archive LinkedIn gives its members ("Get a copy of your data"), which the user downloads from LinkedIn
/// and uploads here. It is read in memory and not kept. Only the headline, the summary and the websites of
/// <c>Profile.csv</c>, the positions of <c>Positions.csv</c> and the skill names of <c>Skills.csv</c> are read; the
/// other columns (birth date, address, and so on) and every other file of the archive are left alone. The archive
/// and each file read from it are limited in size, so that a damaged or hostile archive cannot fill the memory.
/// </summary>
public static partial class LinkedInExportReader
{
    public const long MaxArchiveBytes = 20 * 1024 * 1024;
    public const int MaxEntries = 5000;
    public const int MaxCsvBytes = 2 * 1024 * 1024;
    public const int MaxRows = 2000;
    public const int MaxPositions = 50;

    private const string ProfileFile = "Profile.csv";
    private const string PositionsFile = "Positions.csv";
    private const string SkillsFile = "Skills.csv";

    public static LinkedInExportContent Read(Stream archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            throw new LinkedInExportException("The file is not a .zip archive. Upload the archive LinkedIn sends you, as it is.");
        }

        using (zip)
        {
            if (zip.Entries.Count > MaxEntries)
                throw new LinkedInExportException($"The archive has more than {MaxEntries} files. Ask LinkedIn for the smaller archive of your profile data.");

            var profile = ReadTable(zip, ProfileFile, ["Headline", "Summary"]);
            var positions = ReadTable(zip, PositionsFile, ["Title"]);
            var skills = ReadTable(zip, SkillsFile, ["Name"]);
            if (profile is null && positions is null && skills is null)
                throw new LinkedInExportException($"The archive has none of {ProfileFile}, {PositionsFile} or {SkillsFile}. Upload the archive LinkedIn sends you, as it is.");

            var notes = new List<string>();
            var first = profile?.Rows.FirstOrDefault();
            var headline = Cap(first?.Get("Headline"), LinkedInProfileText.MaxHeadlineLength, "headline", notes);
            var about = Cap(first?.Get("Summary"), LinkedInProfileText.MaxAboutLength, "summary", notes);
            var websites = string.Join('\n', WebAddress().Matches(first?.Get("Websites") ?? "").Select(match => match.Value.TrimEnd('.', ',', ';', ']')).Distinct(StringComparer.OrdinalIgnoreCase));

            var positionRows = (positions?.Rows ?? []).Where(row => !string.IsNullOrWhiteSpace(row.Get("Title"))).ToList();
            if (positionRows.Count > MaxPositions)
            {
                notes.Add($"Only the first {MaxPositions} of {positionRows.Count} positions were read.");
                positionRows = positionRows.Take(MaxPositions).ToList();
            }

            var experience = Cap(string.Join("\n\n", positionRows.Select(Position)), LinkedInProfileText.MaxExperienceLength, "experience", notes);
            var skillNames = (skills?.Rows ?? []).Select(row => row.Get("Name")?.Trim() ?? "")
                .Where(name => name.Length is > 0 and <= LinkedInProfileText.MaxSkillLength)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(LinkedInProfileText.MaxSkills).ToList();

            notes.Add(Found(profile, positions, skills, positionRows.Count, skillNames.Count));
            notes.Add("Featured items are not part of LinkedIn's archive: the websites of your profile are listed under Featured instead. Add what you feature yourself.");
            notes.Add("Only your headline, summary, websites, positions and skill names were read. Your birth date, address, messages, connections and everything else in the archive were not read, and the archive was not kept.");
            return new LinkedInExportContent(new LinkedInProfileText(headline, about, experience, skillNames, websites.Length == 0 ? null : websites), notes);
        }
    }

    private static string Position(Row row)
    {
        var title = row.Get("Title")!.Trim();
        var company = row.Get("Company Name")?.Trim();
        var started = row.Get("Started On")?.Trim();
        var finished = row.Get("Finished On")?.Trim();
        var period = string.IsNullOrEmpty(started) ? null : $"{started} – {(string.IsNullOrEmpty(finished) ? "present" : finished)}";
        var heading = string.Join(" ", new[] { title, string.IsNullOrEmpty(company) ? null : $"at {company}", period is null ? null : $"({period})" }.Where(part => part is not null));
        var description = row.Get("Description")?.Trim();
        return string.IsNullOrEmpty(description) ? heading : $"{heading}\n{description}";
    }

    private static string Found(Table? profile, Table? positions, Table? skills, int positionCount, int skillCount)
    {
        var read = new List<string>();
        if (profile is not null) read.Add(ProfileFile);
        if (positions is not null) read.Add($"{PositionsFile} ({positionCount} position{(positionCount == 1 ? "" : "s")})");
        if (skills is not null) read.Add($"{SkillsFile} ({skillCount} skill{(skillCount == 1 ? "" : "s")})");
        var missing = new[] { (ProfileFile, profile), (PositionsFile, positions), (SkillsFile, skills) }.Where(file => file.Item2 is null).Select(file => file.Item1).ToList();
        return $"Read {string.Join(", ", read)}." + (missing.Count > 0 ? $" Not in the archive: {string.Join(", ", missing)}." : "");
    }

    private static string? Cap(string? text, int max, string what, List<string> notes)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Replace("\r\n", "\n").Trim();
        if (text.Length <= max) return text;
        notes.Add($"The {what} is longer than {max} characters; only the first {max} were read.");
        return text[..max];
    }

    /// <summary>The first file of that name anywhere in the archive, read as a table, or null when there is none.</summary>
    private static Table? ReadTable(ZipArchive zip, string fileName, IReadOnlyList<string> required)
    {
        var entry = zip.Entries.FirstOrDefault(candidate => string.Equals(candidate.Name, fileName, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return null;
        if (entry.Length > MaxCsvBytes) throw new LinkedInExportException($"{fileName} in the archive is larger than {MaxCsvBytes / (1024 * 1024)} MB.");

        string text;
        try
        {
            using var stream = entry.Open();
            text = ReadAtMost(stream, MaxCsvBytes, fileName);
        }
        catch (InvalidDataException)
        {
            throw new LinkedInExportException($"{fileName} in the archive cannot be read: the archive is damaged.");
        }

        var rows = Csv.Parse(text, MaxRows + 5);
        // A few of LinkedIn's files start with notes before the header; the header is the first row with the columns needed.
        var headerIndex = rows.Take(5).ToList().FindIndex(row => required.All(name => row.Any(cell => string.Equals(cell.Trim(), name, StringComparison.OrdinalIgnoreCase))));
        if (headerIndex < 0) throw new LinkedInExportException($"{fileName} in the archive does not have the columns LinkedIn writes ({string.Join(", ", required)}).");
        var header = rows[headerIndex].Select(cell => cell.Trim()).ToList();
        var data = rows.Skip(headerIndex + 1).Take(MaxRows).Select(cells => new Row(header, cells)).ToList();
        return new Table(data);
    }

    // The entry's declared size can be false, so what is read is counted as well.
    private static string ReadAtMost(Stream stream, int max, string fileName)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > max) throw new LinkedInExportException($"{fileName} in the archive is larger than {max / (1024 * 1024)} MB.");
            buffer.Write(chunk, 0, read);
        }

        return new UTF8Encoding(false).GetString(buffer.GetBuffer(), 0, (int)buffer.Length).TrimStart('\uFEFF');
    }

    private sealed record Table(IReadOnlyList<Row> Rows);

    private sealed record Row(IReadOnlyList<string> Header, IReadOnlyList<string> Cells)
    {
        public string? Get(string column)
        {
            var index = Header.ToList().FindIndex(name => string.Equals(name, column, StringComparison.OrdinalIgnoreCase));
            return index >= 0 && index < Cells.Count ? Cells[index] : null;
        }
    }

    [GeneratedRegex(@"https?://[^\s,\]\[""<>]+", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex WebAddress();
}

/// <summary>Comma-separated values as RFC 4180 writes them: quoted fields may hold commas, quotes ("") and line breaks.</summary>
public static class Csv
{
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text, int maxRows)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length && rows.Count < maxRows; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
                continue;
            }

            switch (c)
            {
                case '"' when field.Length == 0:
                    quoted = true;
                    break;
                case ',':
                    row.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    row.Add(field.ToString());
                    field.Clear();
                    if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                    row = [];
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }

        if (rows.Count < maxRows && (field.Length > 0 || row.Count > 0))
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }
}
