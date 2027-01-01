using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

/// <summary>
/// Lands that the source does not have in some years, such as Wallachia while Russia occupied it. They get a shape that the source has
/// in another year, or a part of one, and the states that hold the land in the source lose it. The shape can also come from
/// OpenHistoricalMap ("ohm:"), be a province of today ("ne:US-VA", from Natural Earth), or be drawn by hand from an old atlas ("drawn:", in data/drawn-shapes.csv, or traced by a program, in data/empire). A land with a plus in front gets
/// the shape on top of what it has. Without holders a land gets only what no other land holds. Land for "nobody" is only taken away. The list is data/added-shapes.csv.
/// </summary>
public static partial class AddedShapes
{
    public const string Nobody = "nobody";
    private const double SliverKm2 = 30; // what is left of the old holder beside the new border goes to the land

    /// <summary>One part of a shape: a state in a year, a box of west, south, east and north, or a state inside a box.</summary>
    public sealed record Term(bool Minus, string State, int Year, Envelope? Box);
    public sealed record Detailed(string Name, int From, int To, Geometry Geometry, long Relation, string? Atlas = null);
    /// <param name="Extends">The land keeps the shape it has and grows by this one.</param>
    public sealed record Line(string Land, int From, int To, IReadOnlyList<Term> Shape, IReadOnlyList<string> Holders, string Wikipedia, string Wikidata, string Note, bool Extends = false);

    /// <summary>Shapes drawn by hand: a name, a year, and points of longitude and latitude. Each needs a source.</summary>
    public static List<Detailed> ReadDrawn(IEnumerable<string> lines) => lines.Skip(1).Where(l => l != "").Select(line =>
    {
        if (CityTables.SplitCsv(line) is not [var name, var year, var points, var source, var url] || name == "" || source == "" || !url.StartsWith("https://") || !int.TryParse(year, out int y) || y == 0)
            throw new InvalidDataException($"Bad line in drawn-shapes.csv: {line}");
        var ring = points.Split(';').Select(p => p.Split(' ')).Select(p => new Coordinate(double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture))).ToList();
        var shape = GeometryFactory.Default.CreatePolygon([.. ring, ring[0].Copy()]);
        return shape.IsValid ? new Detailed(Drawn + name, y, y, shape, 0, url) : throw new InvalidDataException($"drawn-shapes.csv: the outline of {name} in {y} crosses itself.");
    }).ToList();

    /// <summary>Shapes that tools/trace-empire.cs or tools/trace-scan.cs traced from a map, in the same form as those drawn by hand.</summary>
    public static List<Detailed> ReadTraced(JsonDocument traced, string url) => traced.RootElement.GetProperty("features").EnumerateArray().Select(f =>
    {
        var p = f.GetProperty("properties");
        int year = p.GetProperty("year").GetInt32();
        return new Detailed(Drawn + p.GetProperty("name").GetString(), year, year, GeoJson.ToGeometry(f.GetProperty("geometry")), 0, url);
    }).ToList();

    internal const string Drawn = "drawn:", Province = "ne:", Ohm = "ohm:";

    /// <summary>The shapes that the list wants from OpenHistoricalMap, but that are not among its states. After 1805 they can only be provinces, such as Upper Silesia.</summary>
    public static List<(string Name, int Year)> MissingFrom(IReadOnlyList<OhmImporter.Shape> states, IEnumerable<Line> list) =>
        list.SelectMany(l => l.Shape).Where(t => t.State.StartsWith(Ohm)).Select(t => (Name: t.State[Ohm.Length..], t.Year)).Distinct()
            .Where(t => !states.Any(s => s.Name == t.Name && s.From <= t.Year && t.Year <= s.To)).ToList();

    /// <summary>Provinces of today, such as Virginia. Each one reaches out to sea as the other shapes do, but not into its neighbors.</summary>
    /// <param name="provinces">Natural Earth's provinces, with their codes.</param>
    public static List<Detailed> ReadProvinces(JsonDocument provinces, IReadOnlyList<Line> list)
    {
        const double Coast = 0.4; // degrees
        var all = provinces.RootElement.GetProperty("features").EnumerateArray().Select(f => (Code: f.GetProperty("properties").GetProperty("iso_3166_2").GetString(), Json: f.GetProperty("geometry"))).ToList();
        var wanted = list.SelectMany(l => l.Shape).Where(t => t.State.StartsWith(Province)).Select(t => t.State[Province.Length..]).Distinct().ToList();
        if (wanted.Count == 0) return [];
        if (wanted.FirstOrDefault(w => !all.Any(p => p.Code == w)) is { } unknown) throw new InvalidDataException($"added-shapes.csv: there is no province {unknown}.");
        var countries = wanted.Select(w => w[..2]).ToHashSet();
        var shapes = all.Where(p => p.Json.ValueKind == JsonValueKind.Object).AsParallel().Select(p => (p.Code, Shape: Shapes.Clean(GeoJson.ToGeometry(p.Json)))).ToList();
        return wanted.AsParallel().AsOrdered().Select(w =>
        {
            Geometry own = TreatyZones.Union(shapes.Where(p => p.Code == w).Select(p => (Geometry)p.Shape));
            var wide = own.Buffer(Coast, 4);
            var others = shapes.Where(p => p.Code != w && p.Shape.EnvelopeInternal.Intersects(wide.EnvelopeInternal)).Select(p => TreatyZones.And(p.Shape, wide)).ToList();
            return new Detailed(Province + w, 0, 0, TreatyZones.Union([own, TreatyZones.Minus(wide, TreatyZones.Union(others))]), 0);
        }).ToList();
    }

    public static List<Line> Read(IEnumerable<string> lines) => lines.Skip(1).Where(l => l != "").Select(line =>
        CityTables.SplitCsv(line) is [var land, var from, var to, var shape, var holders, var wikipedia, var wikidata, var note]
            && land != "" && note != "" && int.TryParse(from, out int first) && int.TryParse(to, out int last) && first != 0 && last != 0 && first <= last
            && Terms(shape) is { } terms
            ? new Line(land.TrimStart('+'), first, last, terms, holders.Split(';', StringSplitOptions.RemoveEmptyEntries), wikipedia, wikidata, note, land[0] == '+')
            : throw new InvalidDataException($"Bad line in added-shapes.csv: {line}")).ToList();

    internal static List<Term>? Terms(string text)
    {
        var result = new List<Term>();
        bool minus = false;
        foreach (string part in Operators().Split(text))
        {
            if (part is " + " or " - ") { minus = part == " - "; continue; }
            var m = Pattern().Match(part);
            if (!m.Success || part == "") return null;
            var box = m.Groups["box"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            result.Add(new Term(minus, m.Groups["state"].Value, m.Groups["year"].Success ? int.Parse(m.Groups["year"].Value) : 0,
                box.Length == 4 ? new Envelope(box[0], box[2], box[1], box[3]) : null));
        }
        return result;
    }

    /// <param name="pieces">The map so far, without umbrellas.</param>
    /// <param name="landKm2">The land in a shape that reaches out to sea.</param>
    /// <param name="sourceKm2">The size that the source gives for the state with this index.</param>
    public static List<TreatyBorders.Piece> Apply(IReadOnlyList<TreatyBorders.Piece> pieces, IReadOnlyList<Line> list, Func<Geometry, double> landKm2, Func<int, double> sourceKm2,
        IReadOnlyList<Detailed>? detailed = null)
    {
        var result = pieces.ToList();
        var onGrid = new ConcurrentDictionary<Geometry, bool>(ReferenceEqualityComparer.Instance); // shapes cut before need no second check
        var unheld = new List<string>(); // all of them together, because the whole list takes minutes
        var built = list.AsParallel().AsOrdered().Select(l =>
        {
            try { return (Made: Build(l, pieces, detailed ?? []), Error: ""); }
            catch (InvalidDataException e) { return (Made: default, Error: e.Message); }
        }).ToList();
        if (built.Where(b => b.Error != "").Select(b => b.Error).ToList() is { Count: > 0 } errors) throw new InvalidDataException(string.Join('\n', errors));
        foreach (var (line, (made, _)) in list.Zip(built))
        {
            if (!line.Extends && result.Any(p => p.Name == line.Land && Timeline.Overlaps(p.From, p.To, line.From, line.To)))
                throw new InvalidDataException($"added-shapes.csv: {line.Land} already has a shape between {line.From} and {line.To}.");
            var (shape, relations) = made;
            string? drawn = line.Shape.Where(t => !t.Minus && t.State.StartsWith(Drawn)).Select(t => detailed!.First(d => d.Name == t.State && d.From == t.Year).Atlas).FirstOrDefault();
            bool provinces = line.Shape.Any(t => t.State.StartsWith(Province));
            int index = pieces.Where(p => p.Name == line.Land && p.Index >= 0).OrderBy(p => Math.Abs(p.From - line.From)).Select(p => p.Index).DefaultIfEmpty(-1).First();
            TreatyBorders.Piece New(int from, int to, Geometry g) => new(index, line.Land, from, to, g, [], landKm2(g) - (index < 0 ? 0 : sourceKm2(index))) { Detailed = relations, Drawn = drawn, Provinces = provinces };
            if (line.Holders.Count == 0)
            {
                foreach (var (from, to, free) in Free(result, line, shape)) Put(from, to, free);
                continue;
            }

            var holders = result.Where(p => line.Holders.Contains(p.Name) && Timeline.Overlaps(p.From, p.To, line.From, line.To)
                && p.Geometry.EnvelopeInternal.Intersects(shape.EnvelopeInternal)).ToList();
            var takes = new List<(int From, int To, Geometry Geometry)>();
            // Cutting is the slow part, and one land can be cut out of a hundred shapes of the same holder.
            var cutter = TreatyZones.OnGrid(shape);
            double least = Math.Min(SliverKm2, TreatyZones.Km2(shape) / 2); // San Marino had only 22 km²
            var cuts = holders.AsParallel().AsOrdered().Select(p =>
            {
                var whole = onGrid.ContainsKey(p.Geometry) ? p.Geometry : TreatyZones.OnGrid(p.Geometry);
                Geometry take = TreatyZones.Common(whole, cutter);
                if (TreatyZones.Km2(take) < least) return (Holder: p, Take: null, Left: null, Km2: 0);
                var left = TreatyZones.Parts(TreatyZones.Without(whole, cutter)).Select(part => (Geometry)part).ToLookup(part => TreatyZones.Km2(part) < SliverKm2 && part.IsWithinDistance(take, 0.005));
                if (left[true].Any()) take = TreatyZones.Union(left[true].Append(take));
                // The parts do not touch, so they need no union.
                Geometry? rest = left[false].Any() ? GeometryFactory.Default.CreateMultiPolygon([.. left[false].Cast<Polygon>()]) : null;
                if (rest is not null) onGrid[rest] = true;
                return (Holder: p, Take: (Geometry?)take, Left: rest, Km2: landKm2(take));
            }).Where(c => c.Take is not null).ToList();
            foreach (var (p, take, left, km2) in cuts.Select(c => (c.Holder, c.Take!, c.Left, c.Km2)))
            {
                int from = Math.Max(p.From, line.From), to = Math.Min(p.To, line.To);
                takes.Add((from, to, take));
                result.Remove(p);
                if (p.From < from) result.Add(p with { To = Timeline.Previous(from) });
                if (left is not null) result.Add(p with { From = from, To = to, Geometry = left, Treaties = p.Treaties ?? [], AddedKm2 = p.AddedKm2 - km2 });
                if (p.To > to) result.Add(p with { From = Timeline.Next(to) });
            }
            if (takes.Count == 0) { unheld.Add($"{string.Join(" and ", line.Holders)} do not hold {line.Land} from {line.From} to {line.To}."); continue; }
            // Two holders can share the land, or follow each other.
            var starts = takes.SelectMany(t => new[] { t.From, Timeline.Next(t.To) }).Distinct().Order().ToList();
            (int From, int To, Geometry Geometry)? last = null;
            foreach (var (from, next) in starts.Zip(starts.Skip(1)))
            {
                var now = takes.Where(t => t.From <= from && t.To >= from).Select(t => t.Geometry).ToList();
                var g = now.Count == 0 ? null : TreatyZones.Union(now);
                if (g is not null && last is { } same && same.Geometry.EqualsExact(g)) { last = same with { To = Timeline.Previous(next) }; continue; }
                if (last is { } done) Put(done.From, done.To, done.Geometry);
                last = g is null ? null : (from, Timeline.Previous(next), g);
            }
            if (last is { } end) Put(end.From, end.To, end.Geometry);

            void Put(int from, int to, Geometry g)
            {
                if (line.Land == Nobody) return;
                foreach (var p in result.Where(p => p.Name == line.Land && Timeline.Overlaps(p.From, p.To, from, to)).OrderBy(p => p.From).ToList())
                {
                    int first = Math.Max(p.From, from), final = Math.Min(p.To, to);
                    result.Remove(p);
                    if (p.From < first) result.Add(p with { To = Timeline.Previous(first) });
                    result.Add(p with { From = first, To = final, Geometry = TreatyZones.Union([p.Geometry, g]), Treaties = p.Treaties ?? [], AddedKm2 = p.AddedKm2 + landKm2(g), Detailed = [.. p.Detailed.Union(relations)], Drawn = p.Drawn ?? drawn, Provinces = p.Provinces || provinces });
                    if (p.To > final) result.Add(p with { From = Timeline.Next(final) });
                    if (from < first) result.Add(New(from, Timeline.Previous(first), g));
                    if (final == to) return;
                    from = Timeline.Next(final);
                }
                result.Add(New(from, to, g));
            }
        }
        if (unheld.Count > 0) throw new InvalidDataException($"added-shapes.csv: {string.Join('\n', unheld)}");
        return result;
    }

    /// <summary>The part of the shape that no land holds, for each run of years. What the land itself has counts as held, or its size would grow twice.</summary>
    private static List<(int From, int To, Geometry Geometry)> Free(IReadOnlyList<TreatyBorders.Piece> map, Line line, Geometry shape)
    {
        var cutter = TreatyZones.OnGrid(shape);
        var others = map.Where(p => Timeline.Overlaps(p.From, p.To, line.From, line.To) && p.Geometry.EnvelopeInternal.Intersects(shape.EnvelopeInternal))
            .AsParallel().AsOrdered().Select(p => (p.From, p.To, Held: TreatyZones.Common(TreatyZones.OnGrid(p.Geometry), cutter))).Where(p => !p.Held.IsEmpty).ToList();
        var starts = others.SelectMany(p => new[] { p.From, Timeline.Next(p.To) }).Where(y => y > line.From && y <= line.To).Append(line.From).Append(Timeline.Next(line.To)).Distinct().Order().ToList();
        return starts.Zip(starts.Skip(1)).AsParallel().AsOrdered().Select(run =>
        {
            var held = others.Where(p => p.From <= run.First && p.To >= run.First).Select(p => p.Held).ToList();
            return (From: run.First, To: Timeline.Previous(run.Second), Geometry: held.Count == 0 ? shape : TreatyZones.Without(cutter, TreatyZones.Union(held)));
        }).Where(r => !r.Geometry.IsEmpty).ToList();
    }

    /// <summary>The share of a vassal inside an outline below which it only touches it.</summary>
    private const double LeastInside = 0.05;

    /// <summary>The outline of an empire or league follows the lands that the list moved: it grows with its members and leaves the land that others got.</summary>
    /// <param name="before">The lands before <see cref="Apply"/>.</param>
    /// <param name="after">The lands after it.</param>
    /// <param name="isVassal">Whether a land that the umbrella must leave as it is belongs in it completely once a part of it does. Otherwise the outline would run through that land.</param>
    /// <param name="isMember">Whether a land is in the umbrella in a year, or null for a land that the umbrella must leave as it is.</param>
    public static List<TreatyBorders.Piece> FitUmbrellas(IReadOnlyList<TreatyBorders.Piece> umbrellas, IEnumerable<TreatyBorders.Piece> before, IReadOnlyList<TreatyBorders.Piece> after,
        Func<TreatyBorders.Piece, string, int, bool?> isMember, Func<Geometry, double> landKm2, Func<string, int, bool>? isVassal = null)
    {
        var old = before.Select(p => p.Geometry).ToHashSet(ReferenceEqualityComparer.Instance);
        // A land that the source does not have at all changes an outline only as a vassal.
        var moved = after.Where(p => (p.Index >= 0 || isVassal?.Invoke(p.Name, p.From) == true) && !old.Contains(p.Geometry)).AsParallel().AsOrdered().Select(p => p with { Geometry = TreatyZones.OnGrid(p.Geometry) }).ToList();
        return umbrellas.AsParallel().AsOrdered().SelectMany(u =>
        {
            var near = moved.Where(p => Timeline.Overlaps(p.From, p.To, u.From, u.To) && p.Geometry.EnvelopeInternal.Intersects(u.Geometry.EnvelopeInternal)).ToList();
            if (near.Count == 0) return [u];
            var whole = TreatyZones.OnGrid(u.Geometry);
            var starts = near.SelectMany(p => new[] { p.From, Timeline.Next(p.To) }).Where(y => y > u.From && y <= u.To).Append(u.From).Append(Timeline.Next(u.To)).Distinct().Order().ToList();
            var result = new List<TreatyBorders.Piece>();
            foreach (var (from, next) in starts.Zip(starts.Skip(1)))
            {
                var now = near.Where(p => p.Index >= 0 && p.From <= from && p.To >= from).ToLookup(p => isMember(u, p.Name, from), p => p.Geometry);
                var g = whole;
                if (now[false].Any()) g = TreatyZones.Without(g, TreatyZones.Union(now[false]));
                if (now[true].Any()) g = TreatyZones.Union(now[true].Append(g));
                var cut = near.Where(p => p.From <= from && p.To >= from && isMember(u, p.Name, from) is null && isVassal?.Invoke(p.Name, from) == true)
                    .Select(p => p.Geometry).Where(v => TreatyZones.Km2(TreatyZones.Common(v, whole)) > TreatyZones.Km2(v) * LeastInside).ToList();
                if (cut.Count > 0) g = TreatyZones.Union(cut.Append(g));
                bool same = TreatyZones.Km2(TreatyZones.Without(g, whole)) + TreatyZones.Km2(TreatyZones.Without(whole, g)) < SliverKm2;
                if (g.IsEmpty) continue;
                result.Add(same ? u with { From = from, To = Timeline.Previous(next) }
                    : u with { From = from, To = Timeline.Previous(next), Geometry = g, Treaties = u.Treaties ?? [], AddedKm2 = u.AddedKm2 + landKm2(g) - landKm2(whole) });
            }
            return result;
        }).ToList();
    }

    internal static (Geometry Shape, long[] Relations) Build(Line line, IReadOnlyList<TreatyBorders.Piece> pieces, IReadOnlyList<Detailed> detailed)
    {
        var relations = new List<long>();
        Geometry shape = GeometryFactory.Default.CreateMultiPolygon();
        foreach (var t in line.Shape)
        {
            var box = t.Box is null ? null : GeometryFactory.Default.ToGeometry(t.Box);
            Geometry part = box!;
            if (t.State != "")
            {
                string name = t.State.StartsWith("ohm:") ? t.State[4..] : t.State;
                var ohm = name != t.State || name.StartsWith(Drawn) || name.StartsWith(Province) ? detailed.Where(d => d.Name == name && d.From <= t.Year && t.Year <= d.To).ToList() : [];
                relations.AddRange(ohm.Select(d => d.Relation).Where(r => r > 0));
                var found = ohm.Count > 0 ? ohm.Select(d => (Geometry)Shapes.Clean(d.Geometry)).ToList() : pieces.Where(p => p.Name == t.State && p.From <= t.Year && t.Year <= p.To).Select(p => (Geometry)Shapes.Clean(p.Geometry)).ToList();
                if (found.Count == 0) throw new InvalidDataException($"added-shapes.csv: there is no {t.State} in {t.Year}, for {line.Land}.");
                part = box is null ? TreatyZones.Union(found) : TreatyZones.And(TreatyZones.Union(found), box);
            }
            shape = t.Minus ? TreatyZones.Minus(shape, part) : shape.IsEmpty ? part : TreatyZones.Union([shape, part]);
        }
        return shape.IsEmpty ? throw new InvalidDataException($"added-shapes.csv: the shape of {line.Land} is empty.") : (shape, [.. relations.Distinct()]);
    }

    [GeneratedRegex("( [+-] )")]
    private static partial Regex Operators();
    [GeneratedRegex(@"^(?:(?<state>ne:[A-Z]{2}-[A-Z0-9]+~?)|(?<state>(?!in -?\d)\D.*?) (?<year>-?\d+))?(?:(?:^| )in (?<box>-?[\d.]+ -?[\d.]+ -?[\d.]+ -?[\d.]+))?$")]
    private static partial Regex Pattern();
}
