using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HistoryVisualized.Import;

/// <summary>One "capital" statement. Years are null when Wikidata does not give them.</summary>
public sealed record CapitalClaim(string State, string City, string Name, double Lon, double Lat, int? From, int? To);

public sealed record WikidataFacts(string Retrieved, CapitalClaim[] Capitals, Dictionary<string, string> Labels, Dictionary<string, SortedDictionary<int, long>> Populations)
{
    public static WikidataFacts Load(string path) => File.Exists(path)
        ? JsonSerializer.Deserialize<WikidataFacts>(File.ReadAllBytes(path), BorderImporter.Json)!
        : throw new FileNotFoundException("Run the importer with 'wikidata' first to look up capitals and populations.", path);
}

/// <summary>Asks Wikidata (CC0) for the capitals of the states on the map and the dated populations of the cities.</summary>
public static partial class Wikidata
{
    /// <summary>Marks an id in data/wikipedia-pages.json that OpenHistoricalMap gives a state by mistake.</summary>
    public const string Person = "person";

    private const int BatchSize = 400;
    private static readonly string[] Languages = ["en", "de", "it", "fr"];

    public static bool IsId(string? text) => text is not null && Id().IsMatch(text);

    /// <summary>
    /// Wikidata exports years with a year 0, so 27 BCE arrives as -0026. A date of 1 January usually means that only the
    /// year is known.
    /// </summary>
    public static int? Year(string? date, bool isEnd)
    {
        if (date is null || DatePattern().Match(date) is not { Success: true } m) return null;
        int year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (year <= 0) year--;
        bool afterJuly = int.Parse(m.Groups[2].Value) >= 7, yearOnly = m.Groups[2].Value == "01" && m.Groups[3].Value == "01";
        if (yearOnly) return year;
        return isEnd ? afterJuly ? year : Timeline.Previous(year) : afterJuly ? Timeline.Next(year) : year;
    }

    /// <summary>
    /// Finds the Wikipedia page of each item: the English one, or else a German, Italian or French one. The answers are written
    /// like "en:Duchy of Carinthia" and are empty if there is no such page.
    /// </summary>
    public static async Task FetchArticles(IEnumerable<string> items, string output)
    {
        using var http = Client();
        string[] ids = items.Where(IsId).Distinct().Order(StringComparer.Ordinal).ToArray();
        var found = new SortedDictionary<string, string>(ids.ToDictionary(i => i, _ => ""), StringComparer.Ordinal);
        await foreach (var r in Ask(http, ids, BatchSize, """
            SELECT ?item ?language ?title ?person WHERE { VALUES ?item { IDS }
              BIND(EXISTS { ?item wdt:P31 wd:Q5 } AS ?person)
              OPTIONAL { ?page schema:about ?item ; schema:isPartOf ?site ; schema:inLanguage ?language ; schema:name ?title .
                FILTER(?site IN (<https://en.wikipedia.org/>, <https://de.wikipedia.org/>, <https://it.wikipedia.org/>, <https://fr.wikipedia.org/>)) } }
            """))
        {
            string item = Entity(r("item")!);
            if (r("person") == "true") found[item] = Person;
            else if (r("language") is { } language && (found[item] == "" || Rank(language) < Rank(found[item][..2])))
                found[item] = $"{language}:{r("title")}";
        }
        File.WriteAllText(output, JsonSerializer.Serialize(found, new JsonSerializerOptions(BorderImporter.Json) { WriteIndented = true }) + "\n");
        Console.WriteLine($"wikipedia: {found.Count} states, " + string.Join(", ", found.Values
            .GroupBy(v => v == "" ? "without a page" : v == Person ? "with the id of a person" : v[..2]).Select(g => $"{g.Count()} {g.Key}")));

        static int Rank(string language) => Array.IndexOf(Languages, language);
    }

    public static async Task Fetch(IEnumerable<string> states, IEnumerable<string> cities, string output)
    {
        using var http = Client();
        var capitals = new List<CapitalClaim>();
        await foreach (var r in Ask(http, states.Where(IsId).Distinct().Order(), 2000, """
            SELECT ?item ?city ?name ?lat ?lon ?from ?to WHERE { VALUES ?item { IDS }
              ?item p:P36 ?s . ?s ps:P36 ?city ; wikibase:rank ?rank . FILTER(?rank != wikibase:DeprecatedRank)
              ?city p:P625/psv:P625 ?c . ?c wikibase:geoLatitude ?lat ; wikibase:geoLongitude ?lon .
              ?city rdfs:label ?name . FILTER(LANG(?name) = "en")
              OPTIONAL { ?s pq:P580 ?from } OPTIONAL { ?s pq:P582 ?to } }
            """))
            capitals.Add(new CapitalClaim(Entity(r("item")!), Entity(r("city")!), r("name")!,
                double.Parse(r("lon")!, CultureInfo.InvariantCulture), double.Parse(r("lat")!, CultureInfo.InvariantCulture),
                Year(r("from"), false), Year(r("to"), true)));
        // A city can have several coordinates; one is enough.
        var distinct = capitals.DistinctBy(c => (c.State, c.City, c.From, c.To)).ToArray();

        string[] places = cities.Concat(distinct.Select(c => c.City)).Where(IsId).Distinct().Order().ToArray();
        var labels = new Dictionary<string, string>();
        await foreach (var r in Ask(http, places, 2000, """
            SELECT ?item ?name WHERE { VALUES ?item { IDS } ?item rdfs:label ?name . FILTER(LANG(?name) = "en") }
            """))
            labels[Entity(r("item")!)] = r("name")!;

        var figures = new List<(string City, int Year, long People)>();
        // Figures that cover only a part (P518), such as one district or age group, are left out.
        await foreach (var r in Ask(http, places, BatchSize, """
            SELECT ?item ?people ?date WHERE { VALUES ?item { IDS }
              ?item p:P1082 ?s . ?s ps:P1082 ?people ; pq:P585 ?date ; wikibase:rank ?rank .
              FILTER(?rank != wikibase:DeprecatedRank) FILTER NOT EXISTS { ?s pq:P518 ?part } }
            """))
            if (Year(r("date"), false) is { } year && double.TryParse(r("people"), CultureInfo.InvariantCulture, out double people) && people >= 1)
                figures.Add((Entity(r("item")!), year, (long)people));
        // Two figures for one year usually differ in the area they cover, so take the middle one.
        var populations = figures.GroupBy(f => f.City).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key,
            g => new SortedDictionary<int, long>(g.GroupBy(f => f.Year).ToDictionary(y => y.Key,
                y => y.Select(f => f.People).Order().ElementAt(y.Count() / 2))));

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllBytes(output, JsonSerializer.SerializeToUtf8Bytes(
            new WikidataFacts(DateTime.UtcNow.ToString("yyyy-MM-dd"), distinct, labels, populations), BorderImporter.Json));
        Console.WriteLine($"wikidata: {distinct.Length} capitals of {distinct.Select(c => c.State).Distinct().Count()} states, "
            + $"{figures.Count} population figures for {populations.Count} cities");
    }

    private static HttpClient Client()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(70) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HistoryVisualized-importer/1.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/sparql-results+json");
        return http;
    }

    private static async IAsyncEnumerable<Func<string, string?>> Ask(
        HttpClient http, IEnumerable<string> ids, int batchSize, string query)
    {
        foreach (string[] batch in ids.Chunk(batchSize))
        {
            string text = query.Replace("IDS", string.Join(" ", batch.Select(i => "wd:" + i)));
            using var reply = JsonDocument.Parse(await Post(http, text));
            foreach (var row in reply.RootElement.GetProperty("results").GetProperty("bindings").EnumerateArray())
                yield return name => row.TryGetProperty(name, out var v) ? v.GetProperty("value").GetString() : null;
        }
    }

    private static async Task<byte[]> Post(HttpClient http, string query)
    {
        for (int attempt = 1; ; attempt++)
        {
            using var reply = await http.PostAsync("https://query.wikidata.org/sparql",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["query"] = query }));
            if (attempt < 5 && (reply.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
            {
                await Task.Delay(reply.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(10 * attempt)); // the service asks clients to slow down
                continue;
            }
            reply.EnsureSuccessStatusCode();
            return await reply.Content.ReadAsByteArrayAsync();
        }
    }

    private static string Entity(string uri) => uri[(uri.LastIndexOf('/') + 1)..];

    [GeneratedRegex(@"^Q\d+$")]
    private static partial Regex Id();

    [GeneratedRegex(@"^(-?\d{4,})-(\d\d)-(\d\d)T")]
    private static partial Regex DatePattern();
}
