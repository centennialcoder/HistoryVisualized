using System.Collections.Concurrent;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// The layer of provinces and states: the internal borders of a country. data/provinces.csv says which provinces there are, when, and
/// after which source. The step reads the finished borders. A province shows only while it lies inside one country and is not a land
/// of its own on the map. Its line ends where the border of the country begins, so no border is drawn twice.
/// </summary>
public static class Provinces
{
    private const int ChunkSize = 100;
    private const double Same = 0.75;       // a province that covers this much of a land, and the land of it, is that land
    private const double LeastInside = 0.5; // the share of a province that must lie in the country
    private const double LeastHeld = 0.05;  // the share that anyone must hold. Low, because small islands are mostly sea
    private const double Beside = 0.2;      // degrees; a line this close to the border of the country is that border
    private const double BesideSmall = 0.02; // the same for the Palestinian governorates, which fit the border exactly and would vanish in the narrow Gaza Strip
    private const double Tolerance = 0.004;

    /// <param name="Name">Or "*" for every province in the shape: "ne:BR" is all of Brazil today, "ohm:" all of OpenHistoricalMap. A shape such as "ohm:Raetia", without a year, takes all records of that name. With a minus in front, a province that is left out.</param>
    /// <param name="Inside">The states that the province can belong to. Empty: whichever holds most of it.</param>
    public sealed record Line(string Name, int From, int To, string Shape, IReadOnlyList<string> Inside, string Note, string Citation, string Url);
    public sealed record Land(string Name, int From, int To, Geometry Geometry);
    public sealed record Province(string Name, int From, int To, Geometry Geometry, IReadOnlyList<string> Inside, string Source, string Record, string License, string Note, string Citation, string Url, string Wikidata, string[] Credits);
    /// <summary>A province during years in which its country does not change around it.</summary>
    public sealed record Shown(Province Province, string Country, int From, int To, Geometry Lines);

    private const string All = "*", Ohm = "ohm:", Today = "ne:";

    public static List<Line> Read(IEnumerable<string> lines) => lines.Skip(1).Where(l => l != "").Select(line =>
        CityTables.SplitCsv(line) is [var name, var from, var to, var shape, var inside, var note, var citation, var url]
            && name != "" && (name[0] == '-' ? note != "" : shape != "" && citation != "" && url.StartsWith("https://"))
            && int.TryParse(from, out int first) && int.TryParse(to, out int last) && first != 0 && last != 0 && first <= last
            ? new Line(name, first, last, shape, inside.Split(';', StringSplitOptions.RemoveEmptyEntries), note, citation, url)
            : throw new InvalidDataException($"Bad line in provinces.csv: {line}")).ToList();

    /// <summary>The years in which a province shows, each with its line. Years with the same line are one record.</summary>
    /// <param name="better">Provinces from another source. Where one of them is the same province, it is drawn instead.</param>
    public static List<Shown> Fit(Province province, IReadOnlyList<Land> map, IReadOnlyList<Province>? better = null, Tiles? tiles = null)
    {
        var shape = province.Geometry;
        var box = shape.EnvelopeInternal;
        double size = TreatyZones.Km2(shape);
        var near = map.Where(l => Timeline.Overlaps(l.From, l.To, province.From, province.To) && l.Geometry.EnvelopeInternal.Intersects(box)).ToList();
        var taken = (better ?? []).Where(b => Timeline.Overlaps(b.From, b.To, province.From, province.To) && b.Geometry.EnvelopeInternal.Intersects(box) && IsSame(b)).ToList();
        // The same shape can stand for many years, and cutting is the slow part.
        var window = box.Copy();
        window.ExpandBy(4 * Beside);
        tiles ??= new Tiles();
        var perTile = new Dictionary<Geometry, double>(ReferenceEqualityComparer.Instance);
        var numbers = new Dictionary<Geometry, int>(ReferenceEqualityComparer.Instance);
        var pieces = near.ToDictionary(l => l, l => tiles.Of(l.Geometry, window), ReferenceEqualityComparer.Instance as IEqualityComparer<Land>);
        var common = near.ToDictionary(l => l, l => pieces[l].Sum(p =>
        {
            numbers.TryAdd(p, numbers.Count);
            return perTile.TryGetValue(p, out double known) ? known : perTile[p] = TreatyZones.Km2(TreatyZones.And(shape, p));
        }), ReferenceEqualityComparer.Instance as IEqualityComparer<Land>);
        var starts = near.Select(l => (l.From, l.To)).Concat(taken.Select(b => (b.From, b.To))).SelectMany(l => new[] { l.From, Timeline.Next(l.To) }).Where(y => y > province.From && y <= province.To).Append(province.From).Distinct().Order().ToList();
        var made = new Dictionary<string, Geometry>();
        var result = new List<Shown>();
        for (int i = 0; i < starts.Count; i++)
        {
            int from = starts[i], to = i + 1 < starts.Count ? Timeline.Previous(starts[i + 1]) : province.To;
            var now = near.Where(l => l.From <= from && l.To >= from && common[l] > 0).ToList();
            if (now.Count == 0 || taken.Any(b => b.From <= from && b.To >= from)) continue;
            var holders = province.Inside.Count > 0 ? now.Where(l => province.Inside.Contains(l.Name)).ToList()
                : now.GroupBy(l => l.Name).MaxBy(g => g.Sum(l => common[l]))!.ToList();
            // The shape of a province reaches out to sea, so what counts is the land that anyone holds.
            double held = now.Sum(l => common[l]);
            if (holders.Sum(l => common[l]) < LeastInside * held || held < LeastHeld * size) continue;
            // The two sources can draw the same land differently. With the same name, half is enough.
            if (now.Any(l => l.Name == province.Name && common[l] > LeastInside * TreatyZones.Km2(l.Geometry))) continue;
            if (now.Any(l => common[l] > Same * held && common[l] > Same * TreatyZones.Km2(l.Geometry))) continue;
            string key = string.Join(',', holders.SelectMany(l => pieces[l]).Select(p => numbers[p]).Order());
            if (!made.TryGetValue(key, out var line)) made[key] = line = Inner(shape, holders.SelectMany(l => pieces[l]).ToList(), province.Source == Sources.UnDistricts.Id ? BesideSmall : Beside);
            string country = holders.MaxBy(l => common[l])!.Name;
            if (result.Count > 0 && result[^1] is var last && Timeline.Next(last.To) == from && last.Country == country && last.Lines.EqualsExact(line)) result[^1] = last with { To = to };
            else result.Add(new Shown(province, country, from, to, line));
        }
        return result;

        // Only one of the two shapes may reach out to sea, so with the same name less is enough.
        bool IsSame(Province other)
        {
            double both = TreatyZones.Km2(TreatyZones.And(shape, other.Geometry)), least = other.Name == province.Name ? 0.3 : Same;
            return both > least * size && both > least * TreatyZones.Km2(other.Geometry);
        }
    }

    public static void Run(string list, string borders, string ohm, string naturalEarth, CommonsLicenses commons, string wikipediaPages, string output, string districts)
    {
        foreach (var source in new[] { Sources.OpenHistoricalMap, Sources.NaturalEarth, Sources.Cliopatria, Sources.UnDistricts }) Sources.Require(source);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var map = ReadMap(borders);
        using var today = JsonDocument.Parse(File.ReadAllBytes(naturalEarth));
        using var drawnFile = JsonDocument.Parse(File.ReadAllBytes(districts));
        var drawn = AddedShapes.ReadTraced(drawnFile, Sources.UnDistricts.Url);
        var pages = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(wikipediaPages))!;
        var (dated, refused, _) = OhmImporter.ReadBorders(ohm, commons, Timeline.FirstShown, Timeline.LastShown, provinces: true);
        var (own, all) = Make(Read(File.ReadLines(list)), map, dated, today, drawn);
        Console.WriteLine($"  provinces read after {clock.Elapsed.TotalSeconds:0} s");
        var tiles = new Tiles();
        var shown = own.Select(p => (Province: p, Better: (IReadOnlyList<Province>?)null)).Concat(all.Select(p => (Province: p, Better: (IReadOnlyList<Province>?)own)))
            .AsParallel().AsOrdered().Select(p => (p.Province, Records: Fit(p.Province, map, p.Better, tiles))).ToList();
        if (shown.Take(own.Count).Where(s => s.Records.Count == 0).Select(s => $"{s.Province.Name} {s.Province.From} to {s.Province.To}").ToList() is { Count: > 0 } never)
            Console.WriteLine($"  never shown, because the map has them as lands or not at all: {string.Join("; ", never)}");
        Console.WriteLine($"  provinces fitted after {clock.Elapsed.TotalSeconds:0} s");
        var records = shown.SelectMany(s => s.Records).OrderBy(r => r.From).ThenBy(r => r.Province.Name, StringComparer.Ordinal).ToList();

        Directory.CreateDirectory(output);
        int chunks = (records.Count + ChunkSize - 1) / ChunkSize;
        Parallel.For(0, chunks, c =>
        {
            using var file = File.Create(Path.Combine(output, $"{c}.json"));
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            w.WriteString("import", BorderImporter.Stamp);
            for (int i = c * ChunkSize; i < Math.Min(records.Count, (c + 1) * ChunkSize); i++)
            {
                w.WritePropertyName(i.ToString());
                GeoJson.Write(w, records[i].Lines, GeoJson.Decimals);
            }
            w.WriteEndObject();
        });
        BorderImporter.RemoveOldChunks(output, chunks);
        File.WriteAllBytes(Path.Combine(output, "index.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            Import = BorderImporter.Stamp,
            Credits = records.SelectMany(r => r.Province.Credits).Distinct().Order(StringComparer.Ordinal),
            Provinces = records.Select((r, i) =>
            {
                var p = r.Province;
                var label = GeoJson.LabelPoint(p.Geometry);
                return new
                {
                    Id = i, p.Name, r.Country, r.From, r.To, Label = new[] { Math.Round(label.X, 3), Math.Round(label.Y, 3) }, Area = Math.Round(TreatyZones.Km2(p.Geometry)), Chunk = i / ChunkSize,
                    p.Source, p.Record, p.License, p.Note, p.Citation, p.Url, OhmImporter.Links(p.Wikidata, pages).Wikipedia,
                };
            }),
        }, BorderImporter.Json));
        File.WriteAllBytes(Path.Combine(output, "refused.json"), JsonSerializer.SerializeToUtf8Bytes(refused, BorderImporter.Json));
        Console.WriteLine($"provinces: {shown.Count(s => s.Records.Count > 0)} provinces in {records.Count} records, {chunks} chunks, {refused.Count} refused");
    }

    /// <summary>The finished borders, without empires and leagues.</summary>
    public static List<Land> ReadMap(string folder)
    {
        using var index = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "index.json")));
        return index.RootElement.GetProperty("borders").EnumerateArray().Where(b => !b.GetProperty("umbrella").GetBoolean()).GroupBy(b => b.GetProperty("chunk").GetInt32()).AsParallel().SelectMany(g =>
        {
            using var chunk = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, $"{g.Key}.json")));
            return g.Select(b => new Land(b.GetProperty("name").GetString()!, b.GetProperty("from").GetInt32(), b.GetProperty("to").GetInt32(),
                TreatyZones.OnGrid(GeoJson.ToGeometry(chunk.RootElement.GetProperty(b.GetProperty("id").GetInt32().ToString()))))).ToList();
        }).ToList();
    }

    /// <summary>The provinces of the list by themselves, and those that a "*" takes from OpenHistoricalMap.</summary>
    private static (List<Province> Own, List<Province> All) Make(List<Line> lines, List<Land> map, List<OhmImporter.Shape> dated, JsonDocument today, List<AddedShapes.Detailed> drawn)
    {
        var leftOut = lines.Where(l => l.Name[0] == '-').ToLookup(l => l.Name[1..]);
        if (leftOut.FirstOrDefault(l => !dated.Any(s => s.Name == l.Key)) is { } unknown) throw new InvalidDataException($"provinces.csv: OpenHistoricalMap has no {unknown.Key} to leave out.");
        bool IsDated(Line l) => l.Shape.StartsWith(Ohm) && AddedShapes.Terms(l.Shape) is null;
        // "*" for a country of today becomes one line for each of its provinces, except those with a line of their own.
        var codes = today.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("properties"))
            .Select(p => (Code: Text(p, "iso_3166_2"), Name: Text(p, "name_en") is { Length: > 0 } english ? english : Text(p, "name"))).Where(p => p.Name != "" && !p.Code.EndsWith('~')).DistinctBy(p => p.Code).ToList();
        var single = lines.Where(l => l.Name[0] != '-' && !IsDated(l)).SelectMany(l => l.Name != All ? [l]
            : codes.Where(c => c.Code.StartsWith(l.Shape[Today.Length..] + "-") && !lines.Any(o => o.Shape == Today + c.Code)).Select(c => l with { Name = c.Name, Shape = Today + c.Code }).ToArray() is { Length: > 0 } some ? some
            : throw new InvalidDataException($"provinces.csv: there are no provinces for {l.Shape}.")).ToList();
        var shapes = single.Select(l => new AddedShapes.Line(l.Name, l.From, l.To, AddedShapes.Terms(l.Shape) ?? throw new InvalidDataException($"provinces.csv: bad shape {l.Shape}."), [], "", "", l.Note)).ToList();
        var parts = dated.Select(s => new AddedShapes.Detailed(s.Name, s.From, s.To, s.Geometry, s.Relation)).Concat(AddedShapes.ReadProvinces(today, shapes)).Concat(drawn).ToList();
        var pieces = map.Select(l => new TreatyBorders.Piece(-1, l.Name, l.From, l.To, l.Geometry, null, 0)).ToList();
        var byRelation = dated.ToLookup(s => s.Relation);
        var own = single.Zip(shapes).AsParallel().AsOrdered().Select(x =>
        {
            var (l, s) = x;
            var (shape, relations) = AddedShapes.Build(s, pieces, parts);
            var from = relations.SelectMany(r => byRelation[r]).ToList();
            var source = from.Count > 0 ? Sources.OpenHistoricalMap : l.Shape.Contains(AddedShapes.Drawn) ? Sources.UnDistricts : l.Shape.Contains(Today) ? Sources.NaturalEarth : Sources.Cliopatria;
            return new Province(l.Name, l.From, l.To, shape, l.Inside, source.Id, from.Count > 0 ? $"relation/{from[0].Relation}" : "",
                from.Count > 0 ? from.Select(f => f.License).Aggregate(OhmLicense.Strictest) : source.License,
                l.Note, l.Citation, l.Url, from.Count == 1 ? from[0].Wikidata : "", [.. from.SelectMany(f => f.Credits).Distinct()]);
        }).ToList();
        if (lines.FirstOrDefault(l => l.Name[0] != '-' && IsDated(l) && l.Name != All && !dated.Any(s => Ohm + s.Name == l.Shape && Timeline.Overlaps(s.From, s.To, l.From, l.To))) is { } missing)
            throw new InvalidDataException($"provinces.csv: OpenHistoricalMap has no {missing.Shape[Ohm.Length..]} from {missing.From} to {missing.To}.");
        var all = lines.Where(l => l.Name[0] != '-' && IsDated(l)).SelectMany(l => dated.Where(s => (l.Name == All || Ohm + s.Name == l.Shape) && Timeline.Overlaps(s.From, s.To, l.From, l.To))
            .SelectMany(s => Without(Math.Max(s.From, l.From), Math.Min(s.To, l.To), (l.Name == All ? leftOut[s.Name] : []))
                .Select(y => new Province(l.Name == All ? s.Name : l.Name, y.From, y.To, TreatyZones.OnGrid(s.Geometry), l.Inside, Sources.OpenHistoricalMap.Id, $"relation/{s.Relation}", s.License, l.Note, l.Name == All ? "" : l.Citation, l.Name == All ? "" : l.Url, s.Wikidata, s.Credits)))).ToList();
        return (own, Once(all));

        static string Text(JsonElement p, string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    }

    /// <summary>OpenHistoricalMap can have the same province twice for the same years. The one with the most years stays, and the others keep only the years that it does not have.</summary>
    public static List<Province> Once(IReadOnlyList<Province> all)
    {
        var kept = new List<Province>();
        foreach (var group in all.GroupBy(p => p.Name))
        {
            var done = new List<Province>();
            foreach (var p in group.OrderByDescending(p => p.To - p.From))
                done.AddRange(Without(p.From, p.To, done.Where(d => Timeline.Overlaps(d.From, d.To, p.From, p.To) && Alike(d.Geometry, p.Geometry)).Select(d => new Line(d.Name, d.From, d.To, "", [], "", "", "")).ToList())
                    .Select(y => p with { From = y.From, To = y.To }));
            kept.AddRange(done);
        }
        return kept;

        static bool Alike(Geometry a, Geometry b) =>
            a.EnvelopeInternal.Intersects(b.EnvelopeInternal) && TreatyZones.Km2(TreatyZones.And(a, b)) > 0.95 * Math.Max(TreatyZones.Km2(a), TreatyZones.Km2(b));
    }

    /// <summary>The years that are left after the listed ones are taken out.</summary>
    public static List<(int From, int To)> Without(int from, int to, IEnumerable<Line> gaps)
    {
        List<(int From, int To)> left = [(from, to)];
        foreach (var g in gaps)
            left = left.SelectMany(y => !Timeline.Overlaps(y.From, y.To, g.From, g.To) ? [y]
                : new[] { (y.From, To: g.From > y.From ? Timeline.Previous(g.From) : int.MinValue), (From: g.To < y.To ? Timeline.Next(g.To) : int.MaxValue, y.To) }.Where(p => p.Item1 <= p.Item2)).ToList();
        return left;
    }

    /// <summary>
    /// Cuts the lands into squares of five degrees, once. Squares with the same content are one object, so that a change at one end of an
    /// empire costs nothing at the other end.
    /// </summary>
    public sealed class Tiles
    {
        private const int Size = 5;
        private readonly ConcurrentDictionary<Geometry, Lazy<List<Geometry>>> cut = new(ReferenceEqualityComparer.Instance as IEqualityComparer<Geometry>);
        private readonly ConcurrentDictionary<string, Lazy<List<Geometry>>> parts = new();
        private readonly ConcurrentDictionary<string, Geometry> same = new();

        public List<Geometry> Of(Geometry land, Envelope window) =>
            cut.GetOrAdd(land, l => new(() => TreatyZones.Parts(l).SelectMany(p => parts.GetOrAdd(Key(p), _ => new(() => Split(p))).Value).ToList())).Value
                .Where(t => t.EnvelopeInternal.Intersects(window)).ToList();

        private List<Geometry> Split(Geometry g)
        {
            if (g.IsEmpty) return [];
            var box = g.EnvelopeInternal;
            int west = (int)Math.Floor(box.MinX / Size), east = (int)Math.Ceiling(box.MaxX / Size), south = (int)Math.Floor(box.MinY / Size), north = (int)Math.Ceiling(box.MaxY / Size);
            if (east - west <= 1 && north - south <= 1) return [same.GetOrAdd(Key(g), g)];
            bool wide = east - west >= north - south;
            int middle = wide ? (west + east) / 2 : (south + north) / 2;
            var (low, high) = wide
                ? (new Envelope(west * Size, middle * Size, south * Size, north * Size), new Envelope(middle * Size, east * Size, south * Size, north * Size))
                : (new Envelope(west * Size, east * Size, south * Size, middle * Size), new Envelope(west * Size, east * Size, middle * Size, north * Size));
            return [.. new[] { low, high }.SelectMany(half => Split(TreatyZones.Common(g, GeometryFactory.Default.ToGeometry(half))))];
        }

        private static string Key(Geometry g) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(g.Normalized().AsBinary()));
    }

    /// <summary>The outline of a province without the parts that are the border of its country, or lie outside it.</summary>
    public static Geometry Inner(Geometry province, IReadOnlyList<Geometry> country, double beside = Beside)
    {
        var window = province.EnvelopeInternal.Copy();
        window.ExpandBy(4 * beside);
        var frame = GeometryFactory.Default.ToGeometry(window);
        var land = TreatyZones.Union(country.Select(c => (Geometry)TreatyZones.And(c, frame)));
        var outline = (beside < Beside ? province : Simplified(province)).Boundary; // the governorates are simple already, and alone each would get another line than its neighbor
        // The frame cuts the country, and that cut is not a border.
        var border = OverlayNGRobust.Overlay(land.Boundary, frame.Boundary.Buffer(0.001), SpatialFunction.Difference);
        var inside = Lines(OverlayNGRobust.Overlay(outline, land, SpatialFunction.Intersection));
        var strip = DouglasPeuckerSimplifier.Simplify(border, 0.01).Buffer(beside, 4);
        var kept = Lines(OverlayNGRobust.Overlay(inside, strip, SpatialFunction.Difference));
        // A short stretch between two parts that stay, where the line only comes close to the border, stays too.
        var between = Lines(OverlayNGRobust.Overlay(inside, strip, SpatialFunction.Intersection)).Geometries.Cast<LineString>()
            .Where(l => l.Length < 2.5 * beside && l.StartPoint.IsWithinDistance(kept, 1e-6) && l.EndPoint.IsWithinDistance(kept, 1e-6));
        var lines = Merge(kept.Geometries.Concat(between));
        // The strip also cut off the last bit up to the border.
        var last = lines.Geometries.Cast<LineString>().Where(l => !l.IsClosed).SelectMany(l => new[] { l.StartPoint, l.EndPoint })
            .Select(p => NetTopologySuite.Operation.Distance.DistanceOp.NearestPoints(p, border)).Where(p => p is [var end, var at] && end.Distance(at) is var far && far > 0 && far < Math.Max(1.1 * beside, beside + 0.015))
            .Select(p => (Geometry)GeometryFactory.Default.CreateLineString(p));
        return border.IsEmpty ? lines : Merge(lines.Geometries.Concat(last));

        static MultiLineString Lines(Geometry g) => Merge(Enumerable.Range(0, g.NumGeometries).Select(g.GetGeometryN).Where(p => p is LineString { IsEmpty: false }));
    }

    private static MultiLineString Merge(IEnumerable<Geometry> lines)
    {
        var merger = new NetTopologySuite.Operation.Linemerge.LineMerger();
        merger.Add(lines);
        return GeometryFactory.Default.CreateMultiLineString([.. merger.GetMergedLineStrings().Cast<LineString>()]);
    }

    private static Geometry Simplified(Geometry g) => TopologyPreservingSimplifier.Simplify(g, Tolerance);
}
