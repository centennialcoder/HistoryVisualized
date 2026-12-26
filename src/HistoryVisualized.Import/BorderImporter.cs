using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

public sealed record Border(
    int Id, string Name, int From, int To, bool Umbrella, string Color, double[] Label, double Area,
    string Wikipedia, string Wikidata, int Chunk, string Source, string SourceVersion, string License, int[]? Rivers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Treaties = null);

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

    public static void Run(string input, string ohmInput, CommonsLicenses commons, string wikipediaPages, string ocean, string lakes, string oldLakes, string modernBorders, string riverList, string riverLines,
        TreatyZones.Files treatyFiles, string treatyList, string treatyOwners, string treatyStates, string output, string ohmOutput)
    {
        var source = Sources.Cliopatria;
        Sources.Require(source);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(input));
        var features = doc.RootElement.GetProperty("features").EnumerateArray()
            .OrderBy(f => f.GetProperty("properties").GetProperty("FromYear").GetInt32()).ToArray();
        var props = features.Select(f => f.GetProperty("properties")).ToArray();
        int sourceLastYear = props.Max(p => p.GetProperty("ToYear").GetInt32());
        var raw = props.Select(p => new Raw(Text(p, "Name"), p.GetProperty("FromYear").GetInt32(),
            Timeline.Continue(p.GetProperty("ToYear").GetInt32(), sourceLastYear), Split(p, "Components"), Split(p, "MemberOf"))).ToArray();
        var umbrella = FindUmbrellas(raw);

        var shapes = new (Envelope Box, Coordinate Label)[features.Length];
        var geometries = new Geometry[features.Length];
        Parallel.For(0, features.Length, i =>
        {
            var g = geometries[i] = GeoJson.ToGeometry(features[i].GetProperty("geometry"));
            shapes[i] = (g.EnvelopeInternal, GeoJson.LabelPoint(g));
        });
        var modernLines = BorderSnapper.ReadLines(modernBorders);
        var rivers = RiverBorders.ReadList(File.ReadLines(riverList));
        var (onRivers, riverPoints, riversOf) = RiverBorders.Fit(geometries, raw.Select(r => (r.From, r.To)).ToList(), rivers, RiverBorders.Trace(rivers, BorderSnapper.ReadLines(riverLines)));
        var snapped = new BorderSnapper(modernLines).Snap(onRivers, riverPoints);
        var land = raw.Select((r, i) => new CoastFitter.Shape(snapped[i], r.From, r.To, shapes[i].Label)).ToArray();
        var fitted = CoastFitter.Extend(land, [.. ReadOcean(ocean), .. ReadLakes(lakes)]);
        var dated = DatedLake.Read(oldLakes);
        fitted = DatedLake.ExtendToOldShores(land.Select((s, i) => s with { Geometry = fitted[i] }).ToArray(), dated);
        fitted = DatedLake.FillDriedBeds(land.Select((s, i) => s with { Geometry = fitted[i] }).ToArray(), dated, modernLines);

        int firstYear = raw.Min(r => r.From), lastYear = raw.Max(r => r.To);
        var ohm = OhmImporter.ReadBorders(ohmInput, commons, firstYear, lastYear);

        // The same state gets the same color in both sources, matched by Wikidata id and then by name.
        var keys = raw.Select(r => DisplayName(r.Name)).Distinct().Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        // Several records can have the same id, such as a state before and after it became independent.
        var byWikidata = raw.Select((r, i) => (Record: r, Id: Text(props[i], "Wikidata"))).Where(x => x.Id != "").ToLookup(x => x.Id, x => x.Record);
        var ohmKeys = ohm.Shapes.Select(s =>
        {
            var same = byWikidata[s.Wikidata].OrderByDescending(r => DisplayName(r.Name) == s.Name)
                .ThenByDescending(r => Math.Min(r.To, s.To) - Math.Max(r.From, s.From)).FirstOrDefault();
            if (same is not null) return keys[DisplayName(same.Name)];
            if (!keys.TryGetValue(s.Name, out int key)) keys[s.Name] = key = keys.Count;
            return key;
        }).ToArray();
        var areas = raw.Select((r, i) => new Palette.Area(keys[DisplayName(r.Name)], r.From, r.To,
                shapes[i].Box.MinX, shapes[i].Box.MinY, shapes[i].Box.MaxX, shapes[i].Box.MaxY))
            .Concat(ohm.Shapes.Select((s, i) => (Box: s.Geometry.EnvelopeInternal, Shape: s, Key: ohmKeys[i]))
                .Select(x => new Palette.Area(x.Key, x.Shape.From, x.Shape.To, x.Box.MinX, x.Box.MinY, x.Box.MaxX, x.Box.MaxY)));
        var colors = Palette.Assign(keys.Count, areas.ToArray());
        OhmImporter.WriteBorders(ohm.Shapes, ohm.Refused, ohm.Version, ohmKeys.Select(k => colors[k]).ToArray(),
            JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(wikipediaPages))!, ohmOutput);

        var rough = TwinFitter.Fit(
            raw.Select((r, i) => new TwinFitter.State(DisplayName(r.Name), Text(props[i], "Wikidata"), r.From, r.To, fitted[i], !umbrella[i], snapped[i])).ToList(),
            ohm.Shapes.Where(s => s.Kind == "country").Select(s => new TwinFitter.State(s.Name, s.Wikidata, s.From, s.To, s.Geometry)).ToList())
            .ToList();

        // North America since 1783 follows the treaties instead of settlement and forts.
        Sources.Require(Sources.Treaties);
        Sources.Require(Sources.Watersheds);
        Sources.Require(Sources.Etopo);
        var treaties = TreatyBorders.ReadTreaties(File.ReadLines(treatyList));
        var added = TreatyBorders.ReadStates(File.ReadLines(treatyStates));
        var holdings = TreatyBorders.ReadOwners(File.ReadLines(treatyOwners), treaties, added);
        var members = TreatyBorders.Members(raw);
        var pieces = TreatyBorders.Apply(rough.Select(p => new TreatyBorders.State(raw[p.Index].Name, p.From, p.To, p.Geometry, umbrella[p.Index] ? members[p.Index] : null)).ToList(),
                TreatyZones.Build(treatyFiles), holdings, new LandArea([.. ReadOcean(ocean), .. ReadLakes(lakes)]).Km2, added)
            .OrderBy(p => p.From).ThenBy(p => p.Index < 0 ? int.MaxValue : p.Index).ToArray();

        var borders = pieces.Select((p, id) =>
        {
            // A state that the source does not have in these years is described by its own record of other years, if there is one.
            int i = p.Index >= 0 ? rough[p.Index].Index : Array.FindIndex(raw, r => r.Name == p.Name);
            var own = i < 0 ? added.FirstOrDefault(a => a.Name == p.Name) : null;
            bool made = p.Index < 0, changed = p.Treaties is not null;
            var label = changed ? GeoJson.LabelPoint(p.Geometry) : shapes[i].Label;
            var by = made ? Sources.Treaties : source;
            return new Border(id, DisplayName(p.Name), p.From, p.To, !made && umbrella[i],
            own is not null ? own.Color : i < 0 ? TreatyBorders.OpenColor : colors[keys[DisplayName(p.Name)]],
            [Math.Round(label.X, 3), Math.Round(label.Y, 3)],
            Math.Round((made ? 0 : props[i].GetProperty("Area").GetDouble()) + p.AddedKm2),
            own?.Wikipedia ?? (i < 0 ? "" : Text(props[i], "Wikipedia")), own?.Wikidata ?? (i < 0 ? "" : Text(props[i], "Wikidata")), id / ChunkSize,
            by.Id, by.Version, by.License,
            made ? null : riversOf[i].Where(n => rivers[n].From <= p.To && rivers[n].To >= p.From).ToArray() is { Length: > 0 } list ? list : null,
            p.Treaties?.Where(t => treaties[t].Url != "").ToArray() is { Length: > 0 } some ? some : null);
        }).ToArray();

        Directory.CreateDirectory(output);
        int chunks = (pieces.Length + ChunkSize - 1) / ChunkSize;
        Parallel.For(0, chunks, c =>
        {
            using var file = File.Create(Path.Combine(output, $"{c}.json"));
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            for (int i = c * ChunkSize; i < Math.Min(pieces.Length, (c + 1) * ChunkSize); i++)
            {
                w.WritePropertyName(i.ToString());
                var geometry = pieces[i].Geometry;
                int index = pieces[i].Index < 0 ? -1 : rough[pieces[i].Index].Index;
                if (index >= 0 && geometry == geometries[index]) GeoJson.WriteRounded(w, features[index].GetProperty("geometry"));
                else GeoJson.Write(w, Shapes.Areas(geometry), GeoJson.Decimals);
            }
            w.WriteEndObject();
        });
        File.WriteAllBytes(Path.Combine(output, "index.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            FirstYear = firstYear,
            LastYear = lastYear,
            SourceLastYear = sourceLastYear,
            ChangeYears = Timeline.ChangeYears(pieces.Select(p => (p.From, p.To))),
            Rivers = rivers.Select(r => new { r.Name, r.From, r.To, r.Citation, r.Url }),
            Treaties = treaties.Select(t => new { t.Name, t.Note, t.Url }),
            Borders = borders,
        }, Json));
        Console.WriteLine($"borders: {borders.Length} records, {umbrella.Count(u => u)} umbrellas, {chunks} chunks, {onRivers.Where((g, i) => g != geometries[i]).Count()} moved onto listed rivers, {snapped.Where((g, i) => g != onRivers[i]).Count()} aligned with modern borders, {fitted.Where((g, i) => g != snapped[i]).Count()} extended to the coast, {rough.Count - raw.Length} split beside detailed borders, {pieces.Count(p => p.Treaties is not null)} with borders by treaty");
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
