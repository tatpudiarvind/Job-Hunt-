using System.Text;
using System.Text.RegularExpressions;

namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// A country the application can tell from a location: its names, some of its cities, and the wider areas it belongs
/// to ("Europe", "DACH"). A country that is not listed here can still be a target: it is then matched by its name only.
/// </summary>
public sealed record KnownCountry(string Code, string Name, IReadOnlyList<string> Aliases, IReadOnlyList<string> Cities, IReadOnlyList<string> Areas);

/// <summary>The countries and wider areas the application knows. The one list of them: discovery and resume conventions both read it.</summary>
public static class CountryCatalogue
{
    public const string Europe = "Europe";

    /// <summary>The name earlier versions offered for the rest of Europe. It is kept as a way to write "Europe".</summary>
    public const string OtherEuropeanCountries = "Other European Countries";

    private static readonly string[] Eu = [Europe, "EU", "EEA", "EMEA"];

    public static IReadOnlyList<KnownCountry> Countries { get; } =
    [
        new("GB", "United Kingdom", ["UK", "U.K.", "Great Britain", "Britain", "England", "Scotland", "Wales", "Northern Ireland"],
            ["London", "Manchester", "Birmingham", "Bristol", "Leeds", "Edinburgh", "Glasgow", "Cambridge", "Oxford", "Cardiff", "Belfast", "Liverpool", "Newcastle", "Sheffield", "Nottingham", "Reading", "Brighton", "Southampton", "Leicester", "Aberdeen", "Milton Keynes"],
            [Europe, "EMEA"]),
        new("DE", "Germany", ["Deutschland", "Bavaria", "Bayern"],
            ["Berlin", "Munich", "München", "Muenchen", "Hamburg", "Frankfurt", "Cologne", "Köln", "Koeln", "Stuttgart", "Düsseldorf", "Duesseldorf", "Leipzig", "Dresden", "Karlsruhe", "Nuremberg", "Nürnberg", "Hannover", "Hanover", "Bonn", "Dortmund", "Essen", "Bremen", "Mannheim", "Heidelberg", "Darmstadt", "Potsdam", "Walldorf"],
            [.. Eu, "DACH"]),
        new("NL", "Netherlands", ["The Netherlands", "Holland", "Nederland"],
            ["Amsterdam", "Rotterdam", "Utrecht", "Eindhoven", "The Hague", "Den Haag", "Delft", "Leiden", "Groningen", "Haarlem", "Arnhem", "Nijmegen"],
            [.. Eu, "Benelux"]),
        new("IE", "Ireland", ["Republic of Ireland", "Éire"], ["Dublin", "Cork", "Galway", "Limerick", "Waterford"], Eu),
        new("FR", "France", [], ["Paris", "Lyon", "Toulouse", "Nantes", "Lille", "Bordeaux", "Marseille", "Nice", "Grenoble", "Montpellier", "Strasbourg", "Rennes", "Sophia Antipolis"], Eu),
        new("BE", "Belgium", ["België", "Belgique"], ["Brussels", "Bruxelles", "Brussel", "Antwerp", "Antwerpen", "Ghent", "Gent", "Leuven", "Liège"], [.. Eu, "Benelux"]),
        new("LU", "Luxembourg", ["Luxemburg"], ["Luxembourg City"], [.. Eu, "Benelux"]),
        new("CH", "Switzerland", ["Schweiz", "Suisse", "Svizzera"], ["Zurich", "Zürich", "Geneva", "Genève", "Genf", "Basel", "Bern", "Lausanne", "Zug", "Lugano", "Winterthur"], [Europe, "EMEA", "DACH"]),
        new("SE", "Sweden", ["Sverige"], ["Stockholm", "Gothenburg", "Göteborg", "Malmö", "Uppsala", "Linköping"], [.. Eu, "Nordics"]),
        new("NO", "Norway", ["Norge"], ["Oslo", "Bergen", "Trondheim", "Stavanger"], [Europe, "EEA", "EMEA", "Nordics"]),
        new("DK", "Denmark", ["Danmark"], ["Copenhagen", "København", "Aarhus", "Århus", "Odense", "Aalborg"], [.. Eu, "Nordics"]),
        new("FI", "Finland", ["Suomi"], ["Helsinki", "Espoo", "Tampere", "Turku", "Oulu"], [.. Eu, "Nordics"]),
        new("IS", "Iceland", [], ["Reykjavik", "Reykjavík"], [Europe, "EEA", "EMEA", "Nordics"]),
        new("AT", "Austria", ["Österreich", "Oesterreich"], ["Vienna", "Wien", "Linz", "Graz", "Salzburg", "Innsbruck"], [.. Eu, "DACH"]),
        new("ES", "Spain", ["España"], ["Madrid", "Barcelona", "Valencia", "Málaga", "Seville", "Sevilla", "Bilbao", "Zaragoza"], Eu),
        new("PT", "Portugal", [], ["Lisbon", "Lisboa", "Porto", "Braga", "Coimbra"], Eu),
        new("IT", "Italy", ["Italia"], ["Milan", "Milano", "Rome", "Roma", "Turin", "Torino", "Bologna", "Florence", "Firenze", "Naples", "Napoli"], Eu),
        new("MT", "Malta", [], ["Valletta", "Sliema"], Eu),
        new("GR", "Greece", ["Hellas"], ["Athens", "Thessaloniki"], Eu),
        new("CY", "Cyprus", [], ["Limassol", "Nicosia", "Larnaca"], Eu),
        new("PL", "Poland", ["Polska"], ["Warsaw", "Warszawa", "Krakow", "Kraków", "Cracow", "Wroclaw", "Wrocław", "Gdansk", "Gdańsk", "Poznan", "Poznań", "Lodz", "Łódź", "Katowice"], Eu),
        new("CZ", "Czech Republic", ["Czechia"], ["Prague", "Praha", "Brno", "Ostrava"], Eu),
        new("SK", "Slovakia", [], ["Bratislava", "Kosice", "Košice"], Eu),
        new("HU", "Hungary", [], ["Budapest", "Debrecen"], Eu),
        new("RO", "Romania", ["România"], ["Bucharest", "București", "Cluj", "Cluj-Napoca", "Timisoara", "Timișoara", "Iasi", "Iași"], Eu),
        new("BG", "Bulgaria", [], ["Sofia", "Plovdiv", "Varna"], Eu),
        new("HR", "Croatia", ["Hrvatska"], ["Zagreb", "Split"], Eu),
        new("SI", "Slovenia", ["Slovenija"], ["Ljubljana", "Maribor"], Eu),
        new("RS", "Serbia", ["Srbija"], ["Belgrade", "Beograd", "Novi Sad"], [Europe, "EMEA"]),
        new("EE", "Estonia", ["Eesti"], ["Tallinn", "Tartu"], [.. Eu, "Baltics"]),
        new("LV", "Latvia", ["Latvija"], ["Riga"], [.. Eu, "Baltics"]),
        new("LT", "Lithuania", ["Lietuva"], ["Vilnius", "Kaunas"], [.. Eu, "Baltics"]),
        new("SG", "Singapore", [], [], ["APAC"]),
        new("AE", "United Arab Emirates", ["UAE", "U.A.E.", "Emirates"], ["Dubai", "Abu Dhabi", "Sharjah"], ["EMEA", "Middle East"]),
        new("US", "United States", ["USA", "U.S.A.", "U.S.", "United States of America",
                "California", "Texas", "Massachusetts", "Illinois", "Florida", "Colorado", "Virginia", "North Carolina", "Pennsylvania", "Arizona", "Oregon", "Ohio", "Michigan", "Minnesota", "New Jersey", "Maryland", "Utah", "Tennessee", "Washington State"],
            ["New York", "San Francisco", "Seattle", "Austin", "Boston", "Chicago", "Los Angeles", "Denver", "Atlanta", "Washington", "San Jose", "San Diego", "Dallas", "Houston", "Miami", "Portland", "Philadelphia", "Palo Alto", "Mountain View", "Sunnyvale", "Redmond"],
            ["Americas", "North America"]),
        new("CA", "Canada", ["Ontario", "British Columbia", "Quebec", "Québec", "Alberta"], ["Toronto", "Vancouver", "Montreal", "Montréal", "Ottawa", "Calgary", "Waterloo", "Edmonton"], ["Americas", "North America"]),
        new("AU", "Australia", ["New South Wales", "Queensland"], ["Sydney", "Melbourne", "Brisbane", "Perth", "Adelaide", "Canberra"], ["APAC"]),
        new("NZ", "New Zealand", ["Aotearoa"], ["Auckland", "Wellington", "Christchurch"], ["APAC"]),
        new("IN", "India", ["Karnataka", "Maharashtra", "Telangana", "Tamil Nadu"], ["Bengaluru", "Bangalore", "Hyderabad", "Pune", "Chennai", "Mumbai", "Gurugram", "Gurgaon", "Noida", "Delhi", "New Delhi", "Kolkata", "Ahmedabad"], ["APAC"]),
    ];

    /// <summary>The words for each wider area. The short ones are abbreviations and are read in capitals only.</summary>
    internal static readonly (string Area, string[] Words, string[] Abbreviations)[] AreaWords =
    [
        (Europe, ["europe", "european", "europa", OtherEuropeanCountries], []),
        ("EU", ["european union"], ["EU", "E.U."]),
        ("EEA", ["european economic area"], ["EEA"]),
        ("EMEA", [], ["EMEA"]),
        ("DACH", [], ["DACH"]),
        ("Nordics", ["nordics", "nordic countries", "nordic region", "scandinavia"], []),
        ("Benelux", ["benelux"], []),
        ("Baltics", ["baltics", "baltic states"], []),
        ("APAC", ["asia pacific", "asia-pacific"], ["APAC"]),
        ("Americas", ["americas"], []),
        ("North America", ["north america"], []),
        ("Middle East", ["middle east"], ["MENA", "GCC"]),
    ];

    /// <summary>Country names and abbreviations that are read in capitals only: "US" is not "us", "EU" is not the French "eu".</summary>
    internal static readonly (string Text, string Code)[] CountryAbbreviations =
    [
        ("US", "US"), ("U.S.", "US"), ("U.S.A.", "US"), ("U.K.", "GB"), ("U.A.E.", "AE"),
        ("NSW", "AU"), ("VIC", "AU"), ("QLD", "AU")
    ];

    private static readonly Dictionary<string, KnownCountry> ByKey = BuildIndex();

    private static Dictionary<string, KnownCountry> BuildIndex()
    {
        var index = new Dictionary<string, KnownCountry>(StringComparer.OrdinalIgnoreCase);
        foreach (var country in Countries)
        {
            index.TryAdd(country.Code, country);
            index.TryAdd(LocationText.Fold(country.Name), country);
            foreach (var alias in country.Aliases) index.TryAdd(LocationText.Fold(alias), country);
        }

        return index;
    }

    /// <summary>The names a target country can be chosen from: every country of the catalogue, and the name for the rest of Europe.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Countries.Select(country => country.Name), OtherEuropeanCountries];

    /// <summary>The country that a code, a name or another name of it stands for; null for anything else.</summary>
    public static KnownCountry? Find(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : ByKey.GetValueOrDefault(LocationText.Fold(value.Trim()));

    public static KnownCountry? ByCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : Countries.FirstOrDefault(country => country.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The wider area that a word stands for ("Europe" for "Other European Countries", "EU" for "European Union"); null for anything else.</summary>
    public static string? FindArea(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var word = value.Trim();
        foreach (var (area, words, abbreviations) in AreaWords)
        {
            if (area.Equals(word, StringComparison.OrdinalIgnoreCase)
                || words.Contains(word, StringComparer.OrdinalIgnoreCase)
                || abbreviations.Contains(word, StringComparer.OrdinalIgnoreCase))
                return area;
        }

        return null;
    }

    /// <summary>Whether two areas have a country in common: "EMEA" and "Europe" have, "Nordics" and "DACH" have not.</summary>
    public static bool Overlap(string area, string other) =>
        area.Equals(other, StringComparison.OrdinalIgnoreCase)
        || Countries.Any(country => country.Areas.Contains(area, StringComparer.OrdinalIgnoreCase) && country.Areas.Contains(other, StringComparer.OrdinalIgnoreCase));
}

/// <summary>A country a location names, with the city when one is named.</summary>
public sealed record LocatedCountry(string Code, string Name, string? City);

public enum LocationSource
{
    /// <summary>Neither the location nor the description says where the role is.</summary>
    Nowhere,

    /// <summary>The posting's location field.</summary>
    Location,

    /// <summary>A sentence of the description that says where the role is, read because the location field names no place.</summary>
    Description
}

/// <summary>
/// Where a posting says the role is: the countries, the wider areas, whether it is remote, and the words that was
/// read from. A remote role that names no place is remote with its area not stated; it is not a role in every country.
/// </summary>
public sealed record NormalizedLocation(
    IReadOnlyList<LocatedCountry> Countries,
    IReadOnlyList<string> Areas,
    bool Remote,
    bool Worldwide,
    string? DecidedOn,
    LocationSource Source,
    string Text)
{
    public static NormalizedLocation Unknown { get; } = new([], [], false, false, null, LocationSource.Nowhere, "");

    /// <summary>Whether a country, a wider area or "anywhere" is named.</summary>
    public bool NamesAPlace => Countries.Count > 0 || Areas.Count > 0 || Worldwide;

    /// <summary>Remote, and the posting does not say from where.</summary>
    public bool RemoteAreaNotStated => Remote && !NamesAPlace;

    /// <summary>In words: "Berlin, Germany", "Remote, Europe", "Remote, area not stated".</summary>
    public string Describe()
    {
        var places = Countries.Select(country => country.City is null ? country.Name : $"{country.City}, {country.Name}").Concat(Areas).ToList();
        if (places.Count == 0 && Worldwide) places.Add("anywhere");
        if (Remote) return places.Count == 0 ? "Remote, area not stated" : $"Remote, {string.Join("; ", places)}";
        return places.Count == 0 ? "No place named" : string.Join("; ", places);
    }
}

public enum LocationMatchKind
{
    /// <summary>The user has no target country, so every posting is in scope.</summary>
    NoTargets,

    /// <summary>The posting is in a target country.</summary>
    Country,

    /// <summary>The posting names a wider area that a target country lies in, or that a target area overlaps.</summary>
    Area,

    /// <summary>The posting says the role can be done from anywhere.</summary>
    Worldwide,

    /// <summary>The posting's location has a place the user listed as a keyword.</summary>
    Keyword,

    /// <summary>Remote, and the posting does not say from where. In scope only when the user counts such roles.</summary>
    RemoteAreaNotStated,

    /// <summary>The posting is somewhere else.</summary>
    Elsewhere,

    /// <summary>The posting names no place that could be read.</summary>
    NoPlace
}

/// <summary>Whether a posting is where the user looks, which target decided, and why, in words.</summary>
public sealed record LocationMatch(bool InScope, LocationMatchKind Kind, string? Target, string Reason)
{
    /// <summary>The reason as a sentence, for where it stands on its own: "The role is in Berlin, Germany."</summary>
    public string Sentence { get; init; } = Reason + ".";
}

/// <summary>Text handling shared by the catalogue and the normaliser.</summary>
internal static class LocationText
{
    // The Latin letters from U+00C0 to U+024F that are written with an accent, a cedilla, an ogonek, a stroke or a
    // bar, each above the letter it is written on. A table and not string.Normalize: .NET in its globalization-
    // invariant mode, common in containers, takes every text as normalised and changes nothing, so "Espana" would not
    // be found as "España" there. Letters that stand for two (ß, æ, œ, þ) are not in it: every character gives one
    // character. Made from the Unicode decompositions; LocationNormalizerTests compares it with them.
    private const string Accented =
        "ÀÁÂÃÄÅÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖØÙÚÛÜÝàáâãäåçèéêëìíîïðñòóô" +
        "õöøùúûüýÿĀāĂăĄąĆćĈĉĊċČčĎďĐđĒēĔĕĖėĘęĚěĜĝĞğĠġĢģĤĥĦ" +
        "ħĨĩĪīĬĭĮįİıĴĵĶķĹĺĻļĽľĿŀŁłŃńŅņŇňŌōŎŏŐőŔŕŖŗŘřŚśŜŝŞ" +
        "şŠšŢţŤťŦŧŨũŪūŬŭŮůŰűŲųŴŵŶŷŸŹźŻżŽžƠơƯưǍǎǏǐǑǒǓǔǕǖǗǘ" +
        "ǙǚǛǜǞǟǠǡǦǧǨǩǪǫǬǭǰǴǵǸǹǺǻȀȁȂȃȄȅȆȇȈȉȊȋȌȍȎȏȐȑȒȓȔȕȖȗȘ" +
        "șȚțȞȟȦȧȨȩȪȫȬȭȮȯȰȱȲȳ";

    private const string Plain =
        "AAAAAACEEEEIIIIDNOOOOOOUUUUYaaaaaaceeeeiiiidnooo" +
        "ooouuuuyyAaAaAaCcCcCcCcDdDdEeEeEeEeEeGgGgGgGgHhH" +
        "hIiIiIiIiIiJjKkLlLlLlLlLlNnNnNnOoOoOoRrRrRrSsSsS" +
        "sSsTtTtTtUuUuUuUuUuUuWwYyYZzZzZzOoUuAaIiOoUuUuUu" +
        "UuUuAaAaGgKkOoOojGgNnAaAaAaEeEeIiIiOoOoRrRrUuUuS" +
        "sTtHhAaEeOoOoOoOoYy";

    private const char FirstAccented = '\u00C0';
    private const char LastAccented = '\u024F';

    // For each character from FirstAccented to LastAccented, the letter it is read as: itself where it has no accent.
    private static readonly char[] Bases = BasesOf(Accented, Plain);

    /// <summary>
    /// The text without accents, character for character: "München" as "Munchen", "Kraków" as "Krakow". Every
    /// character gives one character, so a place found in the folded text stands at the same place in the original.
    /// The same on every computer, whatever language support it has.
    /// </summary>
    public static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            builder.Append(ch switch
            {
                '\u2019' or '\u2018' => '\'',
                '–' or '—' => '-', '\u00A0' => ' ',
                < '\u0080' => ch,
                >= FirstAccented and <= LastAccented => Bases[ch - FirstAccented],
                _ => ch
            });
        }

        return builder.ToString();
    }

    private static char[] BasesOf(string accented, string plain)
    {
        var bases = new char[LastAccented - FirstAccented + 1];
        for (var i = 0; i < bases.Length; i++) bases[i] = (char)(FirstAccented + i);
        for (var i = 0; i < accented.Length; i++) bases[accented[i] - FirstAccented] = plain[i];
        return bases;
    }
}

/// <summary>
/// Reads where a posting says the role is. The location field decides. The description is read only when the
/// location names no place, and then only for a sentence that says where the role is ("This role is based in ...",
/// "Remote within ...", "Location: ..."): a head office or a list of offices named elsewhere in the description does
/// not place the role.
/// </summary>
public static partial class LocationNormalizer
{
    private const int MaxLocationLength = 400;
    private const int MaxDescriptionLength = 20_000;
    private const int MaxDecidedOnLength = 200;
    private const int TimeoutMs = 1_000;
    private const RegexOptions Insensitive = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private enum Kind { Country, City, Area }

    private sealed record Entry(Kind Kind, string Value, string? City);

    private sealed record Token(int Index, int Length, Kind Kind, string Value, string? City);

    // Two-letter codes of the states of the United States, as locations write them after a city: "Austin, TX".
    private static readonly HashSet<string> UsStates = new(StringComparer.Ordinal)
    {
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS", "KY", "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO", "MT",
        "NE", "NV", "NH", "NJ", "NM", "NY", "NC", "ND", "OH", "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY", "DC"
    };

    // A state code that is also the code of a country of the catalogue, where neither reading is the usual one:
    // "Wilmington, DE" is Delaware and "Walldorf, DE" is Germany. Without a city that is known, such a code decides nothing.
    private static readonly HashSet<string> AmbiguousStateCodes = new(StringComparer.Ordinal) { "DE", "MT" };

    private static readonly Dictionary<string, string> CanadianProvinces = new(StringComparer.Ordinal) { ["ON"] = "CA", ["BC"] = "CA", ["QC"] = "CA", ["AB"] = "CA" };

    /// <summary>A name to look for: its text without accents, what it stands for, and whether it is read in capitals only.</summary>
    private sealed record Phrase(string Text, Entry Entry, bool ExactCase);

    // Every name, under the first word of it, the longest first, so that "Northern Ireland" is not read as "Ireland".
    // A lookup by word, not one expression for several hundred names: such an expression takes seconds to prepare.
    private static readonly Dictionary<string, List<Phrase>> PhrasesByFirstWord = BuildPhrases();

    private static Dictionary<string, List<Phrase>> BuildPhrases()
    {
        var phrases = BuildWords().Select(word => new Phrase(word.Key, word.Value, false))
            .Concat(BuildAbbreviations().Select(abbreviation => new Phrase(abbreviation.Key, abbreviation.Value, true)));
        var byFirstWord = new Dictionary<string, List<Phrase>>(StringComparer.OrdinalIgnoreCase);
        foreach (var phrase in phrases)
        {
            var end = 0;
            while (end < phrase.Text.Length && char.IsLetterOrDigit(phrase.Text[end])) end++;
            if (end == 0) continue;
            var first = phrase.Text[..end];
            if (!byFirstWord.TryGetValue(first, out var list)) byFirstWord[first] = list = [];
            list.Add(phrase);
        }

        foreach (var list in byFirstWord.Values)
            list.Sort((a, b) => a.Text.Length != b.Text.Length ? b.Text.Length.CompareTo(a.Text.Length) : string.CompareOrdinal(a.Text, b.Text));
        return byFirstWord;
    }

    /// <summary>Every name of the catalogue in the text, as whole words, from left to right.</summary>
    private static List<Token> FindNames(string folded)
    {
        var tokens = new List<Token>();
        var index = 0;
        while (index < folded.Length)
        {
            if (!char.IsLetterOrDigit(folded[index])) { index++; continue; }
            var end = index;
            while (end < folded.Length && char.IsLetterOrDigit(folded[end])) end++;
            var next = end;
            if (PhrasesByFirstWord.TryGetValue(folded[index..end], out var candidates))
            {
                foreach (var phrase in candidates)
                {
                    var after = index + phrase.Text.Length;
                    if (after > folded.Length || (after < folded.Length && char.IsLetterOrDigit(folded[after]))) continue;
                    if (string.Compare(folded, index, phrase.Text, 0, phrase.Text.Length, phrase.ExactCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) != 0) continue;
                    tokens.Add(new Token(index, phrase.Text.Length, phrase.Entry.Kind, phrase.Entry.Value, phrase.Entry.City));
                    next = Math.Max(after, index + 1);
                    break;
                }
            }

            index = next;
        }

        return tokens;
    }

    private static Dictionary<string, Entry> BuildWords()
    {
        var words = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var country in CountryCatalogue.Countries)
        {
            words.TryAdd(LocationText.Fold(country.Name), new Entry(Kind.Country, country.Code, null));
            // An abbreviation with full stops is read in capitals only; every other name in any case.
            foreach (var alias in country.Aliases.Where(alias => !alias.Contains('.')))
                words.TryAdd(LocationText.Fold(alias), new Entry(Kind.Country, country.Code, null));
        }

        foreach (var (area, areaWords, _) in CountryCatalogue.AreaWords)
            foreach (var word in areaWords) words.TryAdd(LocationText.Fold(word), new Entry(Kind.Area, area, null));

        // A city that has the name of a country ("Luxembourg") is the country.
        foreach (var country in CountryCatalogue.Countries)
            foreach (var city in country.Cities) words.TryAdd(LocationText.Fold(city), new Entry(Kind.City, country.Code, city));

        return words;
    }

    private static Dictionary<string, Entry> BuildAbbreviations()
    {
        var abbreviations = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var (text, code) in CountryCatalogue.CountryAbbreviations) abbreviations[text] = new Entry(Kind.Country, code, null);
        foreach (var (area, _, areaAbbreviations) in CountryCatalogue.AreaWords)
            foreach (var abbreviation in areaAbbreviations) abbreviations[abbreviation] = new Entry(Kind.Area, area, null);
        return abbreviations;
    }


    /// <summary>What a location field says. Nothing is guessed: a text that names no place gives no country.</summary>
    public static NormalizedLocation Normalize(string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return NormalizedLocation.Unknown;
        var text = Blanks().Replace(location.Trim(), " ");
        if (text.Length > MaxLocationLength) text = text[..MaxLocationLength];
        try
        {
            return Read(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return NormalizedLocation.Unknown with { Text = text };
        }
    }

    /// <summary>Where the role is: what the location says, or, when that names no place, what a sentence of the description says.</summary>
    public static NormalizedLocation Locate(string? location, string? description)
    {
        var stated = Normalize(location) with { Source = LocationSource.Location };
        if (stated.NamesAPlace) return stated;
        var sentence = FromDescription(description);
        if (sentence is null) return stated.Remote ? stated : stated with { Source = LocationSource.Nowhere };
        return sentence with { Remote = stated.Remote || sentence.Remote, Source = LocationSource.Description };
    }

    private static NormalizedLocation Read(string text)
    {
        var folded = LocationText.Fold(text);
        var tokens = FindNames(folded);

        // "Paris or London", "Berlin / Remote": each part is a place of its own. A comma is not such a break: it also
        // stands between a city and its country.
        var breaks = Alternative().Matches(folded).Select(match => match.Index).ToList();
        int Part(int index) => breaks.Count(position => position < index);

        AddCodes(folded, tokens, Part);
        tokens.Sort((a, b) => a.Index.CompareTo(b.Index));

        var countries = new List<LocatedCountry>();
        void Add(string code, string? city)
        {
            var at = countries.FindIndex(country => country.Code == code);
            if (at < 0) countries.Add(new LocatedCountry(code, CountryCatalogue.ByCode(code)?.Name ?? code, city));
            else if (countries[at].City is null && city is not null) countries[at] = countries[at] with { City = city };
        }

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == Kind.Country) Add(token.Value, null);
            if (token.Kind != Kind.City) continue;
            // A city that is followed at once by a country or a state belongs to it, whatever country the name is best
            // known in: "Cambridge, MA", "Dublin, California", "Paris, TX".
            var next = i + 1 < tokens.Count ? tokens[i + 1] : null;
            var bound = next is { Kind: Kind.Country } && Part(next.Index) == Part(token.Index) && !Letters().IsMatch(folded[(token.Index + token.Length)..next.Index]);
            // The city as the posting wrote it.
            Add(bound ? next!.Value : token.Value, text.Substring(token.Index, token.Length));
        }

        var areas = tokens.Where(token => token.Kind == Kind.Area).Select(token => token.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var remote = RemoteWord().IsMatch(folded);
        // "Anywhere in Europe" is Europe. "Anywhere" alone is anywhere.
        var worldwide = countries.Count == 0 && areas.Count == 0 && WorldwideWord().IsMatch(folded);

        // The words as the posting wrote them: the folded text has every character where the original has it.
        var words = tokens.Select(token => text.Substring(token.Index, token.Length)).ToList();
        if (remote && RemoteWord().Match(folded) is { Success: true } remoteWord) words.Add(text.Substring(remoteWord.Index, remoteWord.Length));
        if (worldwide && WorldwideWord().Match(folded) is { Success: true } anywhere) words.Add(text.Substring(anywhere.Index, anywhere.Length));
        var decidedOn = string.Join(", ", words.Distinct(StringComparer.OrdinalIgnoreCase));
        if (decidedOn.Length > MaxDecidedOnLength) decidedOn = decidedOn[..MaxDecidedOnLength];

        return new NormalizedLocation(countries, areas, remote, worldwide, decidedOn.Length == 0 ? null : decidedOn, LocationSource.Location, text);
    }

    private static bool Overlaps(List<Token> tokens, int index, int length) =>
        tokens.Any(token => index < token.Index + token.Length && token.Index < index + length);

    /// <summary>
    /// Two-letter codes: after a comma ("Austin, TX", "Zwolle, NL", "Berlin, DE") and before a hyphen at the start
    /// ("DE-Berlin"). Many such codes are both a state of the United States and a country, so the city before the
    /// code decides where it can.
    /// </summary>
    private static void AddCodes(string folded, List<Token> tokens, Func<int, int> part)
    {
        foreach (Match match in CodeAfterComma().Matches(folded))
        {
            var code = match.Groups["code"];
            if (Overlaps(tokens, code.Index, code.Length)) continue;
            // The token right before the code, when nothing but the comma stands between them.
            var before = tokens.LastOrDefault(token => token.Index + token.Length <= code.Index && part(token.Index) == part(code.Index)
                && !Letters().IsMatch(folded[(token.Index + token.Length)..code.Index]));
            var country = CountryCatalogue.ByCode(code.Value)?.Code;
            string? decided = null;
            if (country is not null && before is { Kind: Kind.City } && before.Value == country) decided = country;
            else if (CanadianProvinces.TryGetValue(code.Value, out var province)) decided = province;
            else if (UsStates.Contains(code.Value))
            {
                var unitedStates = tokens.Any(token => token is { Kind: Kind.Country, Value: "US" } && part(token.Index) == part(code.Index));
                if (!AmbiguousStateCodes.Contains(code.Value) || unitedStates) decided = "US";
            }
            else if (country is not null) decided = country;

            if (decided is not null) tokens.Add(new Token(code.Index, code.Length, Kind.Country, decided, null));
        }

        foreach (Match match in CodeBeforeHyphen().Matches(folded))
        {
            var code = match.Groups["code"];
            var country = code.Value == "UK" ? "GB" : CountryCatalogue.ByCode(code.Value)?.Code;
            if (country is not null && !Overlaps(tokens, code.Index, code.Length)) tokens.Add(new Token(code.Index, code.Length, Kind.Country, country, null));
        }
    }

    /// <summary>The first sentence of the description that says where the role is and names a place, or null.</summary>
    private static NormalizedLocation? FromDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var text = description.Length > MaxDescriptionLength ? description[..MaxDescriptionLength] : description;
        try
        {
            foreach (Match match in PlaceStatement().Matches(text))
            {
                var statement = Blanks().Replace(match.Value, " ").Trim();
                // Where the company sits, where its offices are, where the job sometimes takes you and where it is not, is not where the role is.
                if (NotThePlaceOfTheRole().IsMatch(statement)) continue;
                // "... based in Amsterdam and work with teams across Europe": the place ends where the sentence goes on.
                var words = match.Groups["place"].Value;
                if (GoesOn().Match(words) is { Success: true } rest) words = words[..rest.Index];
                var place = Normalize(words);
                if (!place.NamesAPlace) continue;
                var remote = place.Remote || RemoteWord().IsMatch(statement);
                return place with { Remote = remote, DecidedOn = statement.Length > MaxDecidedOnLength ? statement[..MaxDecidedOnLength] : statement, Text = statement };
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // A text that cannot be read in the time allowed places nothing.
        }

        return null;
    }

    /// <summary>
    /// Whether a posting is where the user looks. A target is a country of the catalogue, a wider area ("Europe",
    /// "DACH", or the earlier "Other European Countries"), or any other name, which is then looked for as it is written.
    /// </summary>
    public static LocationMatch Match(NormalizedLocation where, IReadOnlyList<string> targets, bool includeRemoteWithoutArea = true, IReadOnlyList<string>? keywords = null)
    {
        if (targets.Count == 0) return new LocationMatch(true, LocationMatchKind.NoTargets, null, "No target country is set");

        foreach (var target in targets)
        {
            if (CountryCatalogue.Find(target) is { } country)
            {
                if (where.Countries.FirstOrDefault(located => located.Code == country.Code) is { } located)
                {
                    var place = located.City is null ? country.Name : $"{located.City}, {country.Name}";
                    return new LocationMatch(true, LocationMatchKind.Country, target, $"In {place}") { Sentence = $"The role is in {place}." };
                }
            }
            else if (CountryCatalogue.FindArea(target) is { } area)
            {
                // A wider area as a target: any country in it, and any posting that names an area it shares a country with.
                if (where.Countries.FirstOrDefault(located => CountryCatalogue.ByCode(located.Code)?.Areas.Contains(area, StringComparer.OrdinalIgnoreCase) == true) is { } inside)
                    return new LocationMatch(true, LocationMatchKind.Country, target, $"In {inside.Name}, which is in {area}") { Sentence = $"The role is in {inside.Name}, which is in {area}." };
                if (where.Areas.FirstOrDefault(named => CountryCatalogue.Overlap(named, area)) is { } named)
                    return new LocationMatch(true, LocationMatchKind.Area, target, where.Remote ? $"Remote, {named}" : $"In {named}")
                    {
                        Sentence = where.Remote ? $"The role is remote, within {named}." : $"The role is in {named}."
                    };
            }
            else if (ContainsName(where.Text, target))
            {
                // A country the catalogue does not know is found by its name only.
                return new LocationMatch(true, LocationMatchKind.Country, target, $"Names {target.Trim()}") { Sentence = $"The posting names {target.Trim()}." };
            }
        }

        // No target country is named, but a wider area that one of them lies in: "Remote - Europe" for someone who looks in Germany.
        foreach (var area in where.Areas)
        {
            var target = targets.FirstOrDefault(name => CountryCatalogue.Find(name)?.Areas.Contains(area, StringComparer.OrdinalIgnoreCase) == true);
            if (target is not null)
                return new LocationMatch(true, LocationMatchKind.Area, target, where.Remote ? $"Remote, {area}" : $"In {area}, with no country named")
                {
                    Sentence = where.Remote ? $"The role is remote, within {area}, with no country named." : $"The role is in {area}, with no country named."
                };
        }

        if (where.Worldwide) return new LocationMatch(true, LocationMatchKind.Worldwide, null, "Can be done from anywhere") { Sentence = "The role can be done from anywhere." };

        var keyword = (keywords ?? []).FirstOrDefault(word => ContainsName(where.Text, word));
        if (keyword is not null)
            return new LocationMatch(true, LocationMatchKind.Keyword, keyword.Trim(), $"Names a place you listed ({keyword.Trim()})") { Sentence = $"The posting names a place you listed ({keyword.Trim()})." };

        if (where.RemoteAreaNotStated)
            return new LocationMatch(includeRemoteWithoutArea, LocationMatchKind.RemoteAreaNotStated, null, "Remote, area not stated")
            {
                Sentence = "The role is remote, and the posting does not say from where."
            };

        return where.NamesAPlace
            ? new LocationMatch(false, LocationMatchKind.Elsewhere, null, where.Describe()) { Sentence = $"The role is somewhere else: {where.Describe()}." }
            : new LocationMatch(false, LocationMatchKind.NoPlace, null, "No place named");
    }

    /// <summary>Whether the text has the name as whole words, in any case and with or without accents.</summary>
    private static bool ContainsName(string text, string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || text.Length == 0) return false;
        var haystack = LocationText.Fold(text);
        var needle = LocationText.Fold(name.Trim());
        for (var index = haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase); index >= 0; index = haystack.IndexOf(needle, index + 1, StringComparison.OrdinalIgnoreCase))
        {
            var before = index == 0 || !char.IsLetterOrDigit(haystack[index - 1]);
            var end = index + needle.Length;
            var after = end >= haystack.Length || !char.IsLetterOrDigit(haystack[end]);
            if (before && after) return true;
        }

        return false;
    }

    [GeneratedRegex(@"\s+", RegexOptions.None, TimeoutMs)]
    private static partial Regex Blanks();

    [GeneratedRegex(@"\p{L}", RegexOptions.None, TimeoutMs)]
    private static partial Regex Letters();

    // What stands between two places that are each a place of their own.
    [GeneratedRegex(@"[;|/•+&]|\b(?:or|and)\b", Insensitive, TimeoutMs)]
    private static partial Regex Alternative();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:remote|remotely|work(?:ing)?\s+from\s+home|wfh|home[- ]?based|home[- ]?office|telecommut\w*|anywhere)(?![\p{L}\p{N}])", Insensitive, TimeoutMs)]
    private static partial Regex RemoteWord();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:worldwide|world[- ]wide|global|globally|anywhere)(?![\p{L}\p{N}])", Insensitive, TimeoutMs)]
    private static partial Regex WorldwideWord();

    // ", TX" at the end, before another comma or a bracket, or before a postcode.
    [GeneratedRegex(@",\s?(?<code>[A-Z]{2})(?=\s*(?:$|[,;|/()\[\]]|\s\d))", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex CodeAfterComma();

    // "DE-Berlin", "US - Austin" at the start of a place.
    [GeneratedRegex(@"(?:^|[;|/]\s*)(?<code>[A-Z]{2})\s?-\s?(?=\p{L})", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex CodeBeforeHyphen();

    // A sentence that says where the role is. The place is what follows, up to the end of the sentence.
    [GeneratedRegex(
        @"\b(?:job\s+|work\s+|office\s+)?locations?\s*[:\-–]\s*(?<place>[^.\n;|]{2,100})"
        + @"|\b(?:role|position|job|opportunity|vacancy)\s+(?:is|will\s+be|can\s+be)\s+(?:fully\s+|primarily\s+|mainly\s+)?(?:based|located|remote)\s+(?:in|at|out\s+of|within|across|from)\s+(?<place>[^.\n;]{2,80})"
        + @"|\b(?:you(?:'ll|\s+will)?|candidates?|applicants?)\s+(?:(?:will|must|should|need\s+to)\s+)?(?:be\s+)?(?:based|located|resident|living|reside|live)\s+(?:in|within)\s+(?<place>[^.\n;]{2,80})"
        + @"|\bremote(?:ly)?\s+(?:(?:role|position|work|working)\s+)?(?:within|in|across|throughout|from(?:\s+anywhere\s+in)?|anywhere\s+in)\s+(?<place>[^.\n;]{2,80})"
        + @"|\bremote(?:\s+(?:role|position|job))?\s*[(\-–:,]\s*(?<place>[^.\n;)]{2,60})",
        Insensitive | RegexOptions.ExplicitCapture, TimeoutMs)]
    private static partial Regex PlaceStatement();

    [GeneratedRegex(@"\b(?:headquarter\w*|head\s+office|hq|founded|offices|hubs|travel\w*|visit\w*|trips?|clients?|customers?|not|cannot|unable|outside|except|excluding)\b|n't\b", Insensitive, TimeoutMs)]
    private static partial Regex NotThePlaceOfTheRole();

    // Where a sentence leaves the place and goes on: a joining word before a word in lower case. "Germany and the
    // Netherlands" and "Berlin and Munich" are still places.
    [GeneratedRegex(@"\s+(?:and|where|with|who|but|as|so|to|while|which|for|on)\s+(?!the\b)(?=\p{Ll})", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex GoesOn();
}
