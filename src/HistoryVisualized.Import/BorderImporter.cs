using System.Text.Encodings.Web;
using System.Text.Json;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

public sealed record Border(
    int Id, string Name, int From, int To, bool Umbrella, string Color, double[] Label, double Area,
    string Wikipedia, string Wikidata, int Chunk, string Source, string SourceVersion, string License);

/// <summary>Turns the Cliopatria file into an index of records plus geometry chunks ordered by start year.</summary>
public static class BorderImporter
{
    private const int ChunkSize = 120;

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public sealed record Raw(string Name, int From, int To, string[] Components, string[] MemberOf);

    /// <summary>
    /// An umbrella such as "(Holy Roman Empire)" covers members that are drawn separately.
    /// A parenthesized record with no members on the map at the time is drawn as an ordinary polity.
    /// </summary>
    public static bool[] FindUmbrellas(IReadOnlyList<Raw> records)
    {
        var byName = records.ToLookup(r => r.Name);
        var byGroup = records.SelectMany(r => r.MemberOf.Select(g => (Group: g, Record: r)))
            .ToLookup(x => x.Group, x => x.Record);
        return records.Select(r => r.Name.StartsWith('(')
            && r.Components.SelectMany(c => byName[c]).Concat(byGroup[r.Name])
                .Any(m => m.Name != r.Name && Timeline.Overlaps(r.From, r.To, m.From, m.To))).ToArray();
    }

    public static string DisplayName(string name) =>
        name.StartsWith('(') && name.EndsWith(')') ? name[1..^1] : name;

    public static void Run(string input, string ohmInput, CommonsLicenses commons, string ocean, string lakes, string output, string ohmOutput)
    {
        var source = Sources.Cliopatria;
        Sources.Require(source);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(input));
        var features = doc.RootElement.GetProperty("features").EnumerateArray()
            .OrderBy(f => f.GetProperty("properties").GetProperty("FromYear").GetInt32()).ToArray();
        var props = features.Select(f => f.GetProperty("properties")).ToArray();
        var raw = props.Select(p => new Raw(Text(p, "Name"), p.GetProperty("FromYear").GetInt32(),
            p.GetProperty("ToYear").GetInt32(), Split(p, "Components"), Split(p, "MemberOf"))).ToArray();
        var umbrella = FindUmbrellas(raw);

        var shapes = new (Envelope Box, Coordinate Label)[features.Length];
        var geometries = new Geometry[features.Length];
        Parallel.For(0, features.Length, i =>
        {
            var g = geometries[i] = GeoJson.ToGeometry(features[i].GetProperty("geometry"));
            shapes[i] = (g.EnvelopeInternal, GeoJson.LabelPoint(g));
        });
        var fitted = CoastFitter.Extend(raw.Select((r, i) => new CoastFitter.Shape(geometries[i], r.From, r.To, shapes[i].Label)).ToArray(), [.. ReadOcean(ocean), .. ReadLakes(lakes)]);

        int firstYear = raw.Min(r => r.From), lastYear = raw.Max(r => r.To);
        var ohm = OhmImporter.ReadBorders(ohmInput, commons, firstYear, lastYear);

        // The same state gets the same color in both sources, matched by Wikidata id and then by name.
        var keys = raw.Select(r => DisplayName(r.Name)).Distinct().Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        var byWikidata = new Dictionary<string, int>();
        for (int i = 0; i < raw.Length; i++)
            if (Text(props[i], "Wikidata") is { Length: > 0 } q) byWikidata.TryAdd(q, keys[DisplayName(raw[i].Name)]);
        var ohmKeys = ohm.Shapes.Select(s =>
        {
            if (byWikidata.TryGetValue(s.Wikidata, out int key)) return key;
            if (!keys.TryGetValue(s.Name, out key)) keys[s.Name] = key = keys.Count;
            return key;
        }).ToArray();
        var areas = raw.Select((r, i) => new Palette.Area(keys[DisplayName(r.Name)], r.From, r.To,
                shapes[i].Box.MinX, shapes[i].Box.MinY, shapes[i].Box.MaxX, shapes[i].Box.MaxY))
            .Concat(ohm.Shapes.Select((s, i) => (Box: s.Geometry.EnvelopeInternal, Shape: s, Key: ohmKeys[i]))
                .Select(x => new Palette.Area(x.Key, x.Shape.From, x.Shape.To, x.Box.MinX, x.Box.MinY, x.Box.MaxX, x.Box.MaxY)));
        var colors = Palette.Assign(keys.Count, areas.ToArray());
        OhmImporter.WriteBorders(ohm.Shapes, ohm.Refused, ohm.Version, ohmKeys.Select(k => colors[k]).ToArray(), ohmOutput);

        var borders = raw.Select((r, i) => new Border(i, DisplayName(r.Name), r.From, r.To, umbrella[i],
            colors[keys[DisplayName(r.Name)]],
            [Math.Round(shapes[i].Label.X, 3), Math.Round(shapes[i].Label.Y, 3)],
            Math.Round(props[i].GetProperty("Area").GetDouble()),
            Text(props[i], "Wikipedia"), Text(props[i], "Wikidata"), i / ChunkSize,
            source.Id, source.Version, source.License)).ToArray();

        Directory.CreateDirectory(output);
        int chunks = (features.Length + ChunkSize - 1) / ChunkSize;
        Parallel.For(0, chunks, c =>
        {
            using var file = File.Create(Path.Combine(output, $"{c}.json"));
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            for (int i = c * ChunkSize; i < Math.Min(features.Length, (c + 1) * ChunkSize); i++)
            {
                w.WritePropertyName(i.ToString());
                if (fitted[i] == geometries[i]) GeoJson.WriteRounded(w, features[i].GetProperty("geometry"));
                else GeoJson.Write(w, fitted[i], GeoJson.Decimals);
            }
            w.WriteEndObject();
        });
        File.WriteAllBytes(Path.Combine(output, "index.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            FirstYear = firstYear,
            LastYear = lastYear,
            ChangeYears = Timeline.ChangeYears(raw.Select(r => (r.From, r.To))),
            Borders = borders,
        }, Json));
        Console.WriteLine($"borders: {borders.Length} records, {umbrella.Count(u => u)} umbrellas, {chunks} chunks, {fitted.Where((g, i) => g != geometries[i]).Count()} extended to the coast");
    }

    public static List<Polygon> ReadOcean(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.GetProperty("features").EnumerateArray().SelectMany(f => OceanCutter.Cut(GeoJson.ToGeometry(f.GetProperty("geometry")))).ToList();
    }

    /// <summary>Lakes the size of Lake St. Clair and larger. Reservoirs are left out, because most of history never had them.</summary>
    public static List<Polygon> ReadLakes(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.GetProperty("features").EnumerateArray()
            .Where(f => !GeoJson.IsEmpty(f.GetProperty("geometry")) && Text(f.GetProperty("properties"), "featurecla") != "Reservoir")
            .Select(f => NetTopologySuite.Geometries.Utilities.GeometryFixer.Fix(GeoJson.ToGeometry(f.GetProperty("geometry"))))
            .Where(g => g.Area * Math.Cos(g.Centroid.Y * Math.PI / 180) * 111.2 * 111.2 > 1000)
            .SelectMany(OceanCutter.Cut).ToList();
    }

    private static string Text(JsonElement p, string name) =>
        p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static string[] Split(JsonElement p, string name) =>
        Text(p, name).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
