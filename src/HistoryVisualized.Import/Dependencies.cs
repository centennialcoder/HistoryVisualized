using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// Lands that ran their own affairs under an overlord. A tributary or a fief keeps its own color and gets a band in its overlord's.
/// So does an imperial state, a member of the Holy Roman Empire after 1648, but without a band: the outline of the Empire shows it.
/// All others have the overlord's color and a band in their own. See autonomous-province-rule.md.
/// </summary>
public static class Dependencies
{
    private const string Tributary = "tributary", Fief = "fief", Member = "member", Imperial = "imperial state";
    public static bool KeepsColor(string kind) => kind is Tributary or Fief or Imperial;
    public static bool HasBand(string kind) => kind != Imperial;
    public static bool IsMember(string kind) => kind is Member or Imperial;
    private static readonly HashSet<string> Classes = [Tributary, Fief, Member, Imperial, "vassal", "occupied", "mandate", "protectorate", "colony", "dominion"];
    private const double SmallestKm2 = 20;     // smaller islands get no band
    private const double Tolerance = 0.004;    // degrees; the band is much wider than this
    private const double SameBorder = 0.03;    // degrees; the rough shapes of two neighbors do not meet exactly

    public sealed record Line(string Land, string Overlord, string Class, int From, int To, string Note, string Citation, string Url);
    /// <param name="Line">The number of the line that applies to this piece, or -1.</param>
    public sealed record Part(TreatyBorders.Piece Piece, int Line);

    public static List<Line> Read(IEnumerable<string> lines)
    {
        var list = lines.Skip(1).Where(l => l != "").Select(line =>
            CityTables.SplitCsv(line) is [var land, var overlord, var kind, var from, var to, var note, var citation, var url]
                && land != "" && overlord != "" && land != overlord && Classes.Contains(kind) && citation != "" && url.StartsWith("https://")
                && int.TryParse(from, out int first) && int.TryParse(to, out int last) && first != 0 && last != 0 && first <= last
                ? new Line(land, overlord, kind, first, last, note, citation, url)
                : throw new InvalidDataException($"Bad line in dependencies.csv: {line}")).ToList();
        foreach (var land in list.GroupBy(l => l.Land))
            foreach (var (a, b) in land.OrderBy(l => l.From).Zip(land.OrderBy(l => l.From).Skip(1)))
                if (a.To >= b.From) throw new InvalidDataException($"dependencies.csv: two lines for {land.Key} in {b.From}.");
        return list;
    }

    /// <summary>Cuts each listed land where its status changes, because one record can span several.</summary>
    public static List<Part> Split(IEnumerable<TreatyBorders.Piece> pieces, IReadOnlyList<Line> list, Func<TreatyBorders.Piece, bool> isLand)
    {
        var byLand = list.Select((l, i) => (Line: l, Index: i)).ToLookup(x => x.Line.Land);
        var parts = pieces.SelectMany(p =>
        {
            if (!isLand(p)) return [new Part(p, -1)];
            var result = new List<Part>();
            int from = p.From;
            foreach (var (line, index) in byLand[p.Name].Where(x => Timeline.Overlaps(p.From, p.To, x.Line.From, x.Line.To)).OrderBy(x => x.Line.From))
            {
                int first = Math.Max(from, line.From), last = Math.Min(p.To, line.To);
                if (from < first) result.Add(new Part(p with { From = from, To = Timeline.Previous(first) }, -1));
                result.Add(new Part(p with { From = first, To = last }, index));
                from = Timeline.Next(last);
            }
            if (from <= p.To) result.Add(new Part(p with { From = from }, -1));
            return result;
        }).ToList();
        var used = parts.Select(p => p.Line).ToHashSet();
        var absent = list.Where((_, i) => !used.Contains(i)).Select(l => $"dependencies.csv: {l.Land} is not on the map from {l.From} to {l.To}.").ToList();
        if (absent.Count > 0) throw new InvalidDataException(string.Join("\n", absent));
        return parts;
    }

    /// <summary>The years of a line in which the source has no shape for the land, such as "1828-1833".</summary>
    public static List<string> Missing(Line line, IEnumerable<(int From, int To)> shown)
    {
        var gaps = new List<string>();
        int next = line.From;
        void Gap(int last) { if (next <= last) gaps.Add(next == last ? $"{next}" : $"{next}-{last}"); }
        foreach (var (from, to) in shown.OrderBy(s => s.From))
        {
            Gap(Timeline.Previous(from));
            if (to >= next) next = Timeline.Next(to);
        }
        Gap(line.To);
        return gaps;
    }

    /// <summary>The shape without the sea. The other shapes reach out to sea, which would hide a band along the coast.</summary>
    public static Geometry ToShore(Geometry shape, STRtree<Polygon> sea)
    {
        var land = Shapes.Clean(shape);
        var water = sea.Query(land.EnvelopeInternal).Select(p => (Geometry)p).ToList();
        var cut = water.Count == 0 ? land : Shapes.Areas(OverlayNGRobust.Overlay(land, OverlayNGRobust.Union(water), SpatialFunction.Difference));
        var parts = TreatyZones.Parts(cut).ToList();
        var large = parts.Where(p => TreatyZones.Km2(p) >= SmallestKm2).ToArray();
        return Shapes.Clean(TopologyPreservingSimplifier.Simplify(GeometryFactory.Default.CreateMultiPolygon(large.Length > 0 ? large : [.. parts]), Tolerance));
    }

    /// <summary>The part of a land's border that it shares with a neighbor. With the layer off it is painted over, so both look like one state.</summary>
    /// <param name="land">Clean, like the neighbor.</param>
    public static Geometry Shared(Geometry land, Geometry neighbor)
    {
        var box = land.EnvelopeInternal.Copy();
        box.ExpandBy(5 * SameBorder);
        var near = OverlayNGRobust.Overlay(neighbor, GeometryFactory.Default.ToGeometry(box), SpatialFunction.Intersection).Buffer(SameBorder, 2);
        var lines = OverlayNGRobust.Overlay(land.Boundary, near, SpatialFunction.Intersection);
        return GeometryFactory.Default.CreateMultiLineString(Enumerable.Range(0, lines.NumGeometries).Select(lines.GetGeometryN).OfType<LineString>().Where(l => l.Length > SameBorder).ToArray());
    }
}
