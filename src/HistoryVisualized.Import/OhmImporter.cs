using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

public sealed record OhmBorder(
    int Id, string Name, string LocalName, int From, int To, string Kind, string Color, double[] Label, double[] Box,
    double Area, string Wikipedia, string Wikidata, int Chunk, string Record, int[] Upstream,
    string Source, string SourceVersion, string License);

/// <summary>
/// Imports borders and cities from OpenHistoricalMap. Every line of a border must pass the license check;
/// otherwise the whole border is refused and the coarser Cliopatria border stays visible.
/// </summary>
public static class OhmImporter
{
    private const int ChunkSize = 20, Decimals = 3;
    private const double Tolerance = 0.002; // about 200 m, less than a pixel when Switzerland fills the window
    private const int LastTerritoryYear = 1805; // the Holy Roman Empire ended in 1806; later level 3-4 units are provinces

    private static readonly HashSet<string> AdministrativeTypes =
        ["imperial_circle", "circle", "province", "canton", "governorate", "bailiwick", "military_administration"];

    public sealed record Shape(
        string Name, string LocalName, int From, int To, string Kind, string Wikidata, long Relation,
        MultiPolygon Geometry, string License, string[] Upstream, string[] Credits, string[] Centers);

    public sealed record Refusal(string Record, string Name, string Start, string End, string Reason);

    private sealed record Way(Coordinate[] Line, Coordinate[] Full, string? License, string? Refusal, string[] Sources, string Credit);

    public static (List<Shape> Shapes, List<Refusal> Refused, string Version) ReadBorders(
        string path, CommonsLicenses commons, int firstYear, int lastYear)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var elements = doc.RootElement.GetProperty("elements").EnumerateArray().ToLookup(e => e.GetProperty("type").GetString());
        var ways = elements["way"].AsParallel().Select(e => ReadWay(e, commons)).ToDictionary(w => w.Id, w => w.Way);

        var results = elements["relation"].AsParallel().AsOrdered()
            .Select(r => ReadRelation(r, ways, commons, firstYear, lastYear)).ToList();
        var shapes = results.Where(r => r.Shape is not null).Select(r => r.Shape!).ToList();
        return (TrimOverlaps(shapes), results.Where(r => r.Refusal is not null).Select(r => r.Refusal!).ToList(), Version(doc));
    }

    private static (long Id, Way Way) ReadWay(JsonElement e, CommonsLicenses commons)
    {
        var tags = Tags(e);
        var points = e.GetProperty("geometry").EnumerateArray().ToList();
        bool incomplete = points.Any(p => p.ValueKind == JsonValueKind.Null); // a point was deleted from the database
        var full = points.Where(p => p.ValueKind != JsonValueKind.Null)
            .Select(p => new Coordinate(p.GetProperty("lon").GetDouble(), p.GetProperty("lat").GetDouble())).ToArray();
        // Neighbors share the same line, so simplifying each line once cannot open gaps between them.
        var line = Simplify(full);
        var (license, refusal) = OhmLicense.Resolve(tags, commons);
        if (incomplete) (license, refusal) = (null, "has missing points");
        long id = e.GetProperty("id").GetInt64();
        string source = tags.GetValueOrDefault("source", "").Trim();
        string credit = tags.GetValueOrDefault("attribution", source);
        return (id, new Way(line, full, license, refusal, source == "" ? [] : [source],
            credit == "" ? "OpenHistoricalMap contributors (source not named)" : credit));
    }

    /// <summary>Keeps both ends fixed. A closed line is split in two, because its ends are the same point.</summary>
    private static Coordinate[] Simplify(Coordinate[] line)
    {
        if (line.Length <= 2) return line;
        if (!line[0].Equals2D(line[^1])) return DouglasPeuckerLineSimplifier.Simplify(line, Tolerance);
        int middle = line.Length / 2;
        return [.. DouglasPeuckerLineSimplifier.Simplify(line[..(middle + 1)], Tolerance),
            .. DouglasPeuckerLineSimplifier.Simplify(line[middle..], Tolerance).Skip(1)];
    }

    private static (Shape? Shape, Refusal? Refusal) ReadRelation(
        JsonElement e, Dictionary<long, Way> ways, CommonsLicenses commons, int firstYear, int lastYear)
    {
        var tags = Tags(e);
        long id = e.GetProperty("id").GetInt64();
        string local = tags.GetValueOrDefault("name", "").Trim();
        string name = tags.GetValueOrDefault("name:en", local).Trim();
        string? start = tags.GetValueOrDefault("start_date"), end = tags.GetValueOrDefault("end_date");
        string type = tags.GetValueOrDefault("border_type", "");
        (Shape?, Refusal?) Refuse(string reason) =>
            (null, new Refusal($"relation/{id}", name, start ?? "", end ?? "", reason));

        bool country = tags["admin_level"] == "2";
        if (!country && (AdministrativeTypes.Contains(type) || name.EndsWith(" Circle"))) return (null, null); // not a state
        if (name == "" || !OhmDate.IsValid(start) || end is not null && !OhmDate.IsValid(end)) return Refuse("no usable name or date");
        int from = Math.Max(firstYear, OhmDate.FirstYear(start!));
        int to = OhmDate.LastYear(end, country ? lastYear : LastTerritoryYear);
        if (from > to) return (null, null); // outside the shown period, or did not exist on any 1 July

        var (license, refusal) = OhmLicense.Resolve(tags, commons);
        if (license is null) return Refuse(refusal!);
        var outer = new HashSet<long>();
        var inner = new HashSet<long>();
        foreach (var m in e.GetProperty("members").EnumerateArray())
        {
            string kind = m.GetProperty("type").GetString()!, role = m.GetProperty("role").GetString()!;
            if (role is not ("outer" or "inner" or "") || kind == "node") continue;
            long member = m.GetProperty("ref").GetInt64();
            if (kind != "way" || !ways.ContainsKey(member)) return Refuse("part of the border is missing");
            (role == "inner" ? inner : outer).Add(member);
        }
        var used = outer.Concat(inner).Distinct().Select(w => ways[w]).ToList();
        if (used.FirstOrDefault(w => w.License is null) is { } bad) return Refuse($"border line {bad.Refusal}");
        string[] ownCredit = license == "CC-BY-4.0" ? [tags.GetValueOrDefault("attribution", tags.GetValueOrDefault("source", $"OpenHistoricalMap relation {id}"))] : [];
        foreach (var w in used) license = OhmLicense.Strictest(license, w.License!);

        var outers = Join(outer);
        var inners = Join(inner);
        if (outers is null || outers.Count == 0 || inners is null) return Refuse("border is not closed");
        var shape = Rings.Assemble(outers, inners);
        if (shape.IsEmpty) return Refuse("border is empty");

        string wikidata = tags.GetValueOrDefault("wikidata", "");
        // The empire is drawn as an outline, so its member states (or Cliopatria's) show inside it.
        string category = !country ? "territory" : wikidata == "Q12548" || name == "Holy Roman Empire" ? "umbrella" : "country";
        var upstream = used.SelectMany(w => w.Sources).Concat(tags.TryGetValue("source", out var s) ? [s.Trim()] : [])
            .Distinct().Order().ToArray();
        return (new Shape(name, local, from, to, category, wikidata, id, shape, license, upstream,
            used.Where(w => w.License == "CC-BY-4.0").Select(w => w.Credit).Concat(ownCredit).Distinct().ToArray(),
            e.GetProperty("members").EnumerateArray().Where(m => m.GetProperty("role").GetString() == "admin_centre" && m.GetProperty("type").GetString() == "node")
                .Select(m => $"node/{m.GetProperty("ref").GetInt64()}").ToArray()), null);

        List<Coordinate[]>? Join(HashSet<long> ids)
        {
            var rings = Rings.Join(ids.Select(i => ways[i].Line));
            // A tiny enclave can vanish when simplified, so use the full lines for those.
            return rings is not null && rings.Any(r => r.Length < 4) ? Rings.Join(ids.Select(i => ways[i].Full)) : rings;
        }
    }

    /// <summary>When a border's last year is also its successor's first year, the successor wins.</summary>
    private static List<Shape> TrimOverlaps(List<Shape> shapes) =>
        shapes.GroupBy(s => (s.Name, s.Kind)).SelectMany(g =>
        {
            var list = g.OrderBy(s => s.From).ThenBy(s => s.To).ToList();
            for (int i = 0; i + 1 < list.Count; i++)
                if (list[i].To == list[i + 1].From && list[i].From < list[i].To)
                    list[i] = list[i] with { To = Timeline.Previous(list[i].To) };
            return list;
        }).OrderBy(s => s.From).ThenBy(s => s.Relation).ToList();

    /// <summary>The Wikipedia page of a state, such as "en:Duchy of Carinthia", and its Wikidata id. Both are empty if the id is a person's.</summary>
    public static (string Wikipedia, string Wikidata) Links(string wikidata, IReadOnlyDictionary<string, string> pages) =>
        pages.GetValueOrDefault(wikidata, "") is var page && page == Wikidata.Person ? ("", "") : (page, wikidata);

    /// <summary>Writes the border index and geometry, and returns the credits that CC BY lines require.</summary>
    public static void WriteBorders(
        List<Shape> shapes, List<Refusal> refused, string version, string[] colors, IReadOnlyDictionary<string, string> pages, string output)
    {
        var source = Sources.OpenHistoricalMap;
        Sources.Require(source);
        Directory.CreateDirectory(output);
        var upstream = shapes.SelectMany(s => s.Upstream).Distinct().Order().ToList();
        var upstreamIndex = upstream.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i);
        var borders = shapes.AsParallel().AsOrdered().Select((s, i) =>
        {
            var label = GeoJson.LabelPoint(s.Geometry);
            var box = s.Geometry.EnvelopeInternal;
            var (wikipedia, wikidata) = Links(s.Wikidata, pages);
            return new OhmBorder(i, s.Name, s.LocalName, s.From, s.To, s.Kind, colors[i],
                [Math.Round(label.X, 3), Math.Round(label.Y, 3)],
                [Math.Round(box.MinX, 3), Math.Round(box.MinY, 3), Math.Round(box.MaxX, 3), Math.Round(box.MaxY, 3)],
                Math.Round(Rings.SquareKilometers(s.Geometry), 1), wikipedia, wikidata, i / ChunkSize, $"relation/{s.Relation}",
                s.Upstream.Select(u => upstreamIndex[u]).ToArray(), source.Id, version, s.License);
        }).ToArray();

        int chunks = (shapes.Count + ChunkSize - 1) / ChunkSize;
        Parallel.For(0, chunks, c =>
        {
            using var file = File.Create(Path.Combine(output, $"{c}.json"));
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            for (int i = c * ChunkSize; i < Math.Min(shapes.Count, (c + 1) * ChunkSize); i++)
            {
                w.WritePropertyName(i.ToString());
                GeoJson.Write(w, shapes[i].Geometry, Decimals);
            }
            w.WriteEndObject();
        });
        Save(Path.Combine(output, "index.json"), new
        {
            ChangeYears = Timeline.ChangeYears(shapes.Select(s => (s.From, s.To))),
            Upstream = upstream,
            Credits = shapes.SelectMany(s => s.Credits).Distinct().Order(),
            Borders = borders,
        });
        Save(Path.Combine(output, "refused.json"), refused);
        Console.WriteLine($"openhistoricalmap borders: {shapes.Count} imported ({string.Join(", ", shapes.GroupBy(s => s.Kind).Select(g => $"{g.Count()} {g.Key}"))}; "
            + $"{string.Join(", ", shapes.GroupBy(s => s.License).Select(g => $"{g.Count()} {g.Key}"))}), {refused.Count} refused");
        foreach (var g in refused.GroupBy(r => r.Reason).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Count()} refused: {g.Key}");
    }

    /// <summary>
    /// OpenHistoricalMap's volunteers try things out with made-up cities, mostly on the empty ice sheet in the middle of Greenland.
    /// </summary>
    public static bool IsTestEntry(string record, double lon, double lat, IReadOnlyDictionary<string, string> tags) =>
        tags.ContainsKey("testbed") || lat is > 69.5 and < 70.5 && lon is > -44 and < -41
        || record == "node/2137014745"; // "Test City" in Ontario

    /// <summary>Reads the cities that pass the license check, and writes the credits they need and the list of refusals.</summary>
    public static List<City> ReadCities(
        string input, CommonsLicenses commons, IReadOnlyDictionary<string, string> labels, IReadOnlyDictionary<string, RomanName> romanNames,
        string output, int firstYear, int lastYear)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(input));
        string version = Version(doc);
        var refused = new List<Refusal>();
        var cities = new List<City>();
        var noRoman = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var e in doc.RootElement.GetProperty("elements").EnumerateArray())
        {
            var tags = Tags(e);
            string record = $"node/{e.GetProperty("id").GetInt64()}";
            string local = tags.GetValueOrDefault("name", "").Trim(), name = tags.GetValueOrDefault("name:en", local).Trim();
            string? start = tags.GetValueOrDefault("start_date"), end = tags.GetValueOrDefault("end_date");
            var (license, refusal) = OhmLicense.Resolve(tags, commons);
            if (name == "" || !OhmDate.IsValid(start) || end is not null && !OhmDate.IsValid(end)) refusal = "no usable name or date";
            if (IsTestEntry(record, e.GetProperty("lon").GetDouble(), e.GetProperty("lat").GetDouble(), tags)) refusal = "test entry, not a real city";
            if (refusal is not null) { refused.Add(new Refusal(record, name, start ?? "", end ?? "", refusal)); continue; }
            int from = Math.Max(firstYear, OhmDate.FirstYear(start!)), to = OhmDate.LastYear(end, lastYear);
            if (from > to) continue;
            string upstream = tags.GetValueOrDefault("source", "");
            string credit = license != "CC-BY-4.0" ? "" : tags.GetValueOrDefault("attribution",
                upstream == "" ? "OpenHistoricalMap contributors (source not named)" : upstream);
            string wikidata = tags.GetValueOrDefault("wikidata", "").Trim();
            // Without an English name, a name in another script is replaced by the English one from Wikidata.
            if (CityTables.IsForeignScript(name) && !tags.ContainsKey("name:en") && labels.TryGetValue(wikidata, out var label)) name = label;
            // Failing that, data/roman-names.csv has the spelling.
            if (CityTables.IsForeignScript(name))
                if (romanNames.TryGetValue(name, out var roman)) (name, local) = (roman.Roman, roman.Original);
                else noRoman.Add(name);
            cities.Add(new City(name, local, tags["place"] == "city" ? 1 : 2, from, to,
                e.GetProperty("lon").GetDouble(), e.GetProperty("lat").GetDouble(), Wikidata.IsId(wikidata) ? wikidata : "",
                tags.Where(t => t.Key == "name" || t.Key.StartsWith("name:")).Select(t => CityTables.Fold(t.Value)).Where(n => n.Length > 1).ToHashSet(),
                upstream, credit, record, version, license!));
        }
        Directory.CreateDirectory(output);
        Save(Path.Combine(output, "city-credits.json"), cities.Select(c => c.Credit).Where(c => c != "").Distinct().Order(StringComparer.Ordinal));
        Save(Path.Combine(output, "refused-cities.json"), refused);
        Console.WriteLine($"openhistoricalmap cities: {cities.Count} imported, {refused.Count} refused");
        foreach (var g in refused.GroupBy(r => r.Reason).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Count()} refused: {g.Key}");
        if (noRoman.Count > 0) Console.WriteLine($"  WARNING: add a Roman spelling to data/roman-names.csv for: {string.Join(", ", noRoman)}");
        return cities;
    }

    private static string Version(JsonDocument doc) =>
        doc.RootElement.GetProperty("osm3s").GetProperty("timestamp_osm_base").GetString()![..10];

    private static Dictionary<string, string> Tags(JsonElement e) => e.TryGetProperty("tags", out var tags)
        ? tags.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!) : [];

    private static void Save<T>(string path, T value) =>
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(value, BorderImporter.Json));
}
