using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.Precision;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// Many old borders ran where a border runs today, often along a river. Where a rough border stays within
/// <see cref="NearKm"/> of today's exact line for at least <see cref="RunKm"/>, it is moved onto that line.
/// Neighbors in Cliopatria share the same points, and every shared edge is decided once, so no gaps or overlaps open.
/// </summary>
public sealed class BorderSnapper
{
    public const double NearKm = 12, RunKm = 20;
    private const double StepKm = 10;             // long edges are looked at in steps of about this length
    private const double MinRatio = 0.5, MaxRatio = 2; // length along the exact line, compared with the rough border
    private const double MaxAreaChange = 0.4;     // a small area that would change more than this keeps its outline
    private const double SameLineKm = 3;
    private const double Tolerance = 0.01;        // degrees, about 1 km
    private const double KmPerDegree = 111.2;

    private sealed record Spot(Coordinate Point, int A, int B, double Km);
    private sealed record Trace(Coordinate[] Between, double Km);
    private readonly record struct Edge(Coordinate A, Coordinate B);

    private readonly double near;
    private double DetourKm => near * 1.25; // the exact line may not stray farther than this from the edge it replaces
    private readonly List<Coordinate> nodes = [];
    private readonly List<List<(int To, double Km)>> links = [];
    private readonly STRtree<(int A, int B)> tree = new();

    /// <param name="lines">Exact borders. Lines that meet must share the point where they meet.</param>
    public BorderSnapper(IEnumerable<LineString> lines, double nearKm = NearKm)
    {
        near = nearKm;
        var ids = new Dictionary<Coordinate, int>();
        int Node(Coordinate c)
        {
            if (ids.TryGetValue(c, out int id)) return id;
            nodes.Add(c);
            links.Add([]);
            return ids[c] = nodes.Count - 1;
        }
        foreach (var line in lines)
        {
            var points = DouglasPeuckerSimplifier.Simplify(line, Tolerance).Coordinates;
            for (int i = 1; i < points.Length; i++)
            {
                int a = Node(points[i - 1]), b = Node(points[i]);
                if (a == b) continue;
                double km = Km(points[i - 1], points[i]);
                links[a].Add((b, km));
                links[b].Add((a, km));
                tree.Insert(new Envelope(points[i - 1], points[i]), (a, b));
            }
        }
        tree.Build();
    }

    public static List<LineString> ReadLines(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        static LineString Line(JsonElement c) => GeometryFactory.Default.CreateLineString(
            c.EnumerateArray().Select(p => new Coordinate(p[0].GetDouble(), p[1].GetDouble())).ToArray());
        return doc.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("geometry"))
            .Where(g => !GeoJson.IsEmpty(g))
            .SelectMany(g => g.GetProperty("type").GetString() == "LineString"
                ? [Line(g.GetProperty("coordinates"))] : g.GetProperty("coordinates").EnumerateArray().Select(Line).ToArray()).ToList();
    }

    /// <summary>Returns the moved shapes. A shape that needs no change comes back as the same object.</summary>
    /// <param name="settled">Points that are already exact. They move only if they lie on nearly the same line.</param>
    public Geometry[] Snap(IReadOnlyList<Geometry> shapes, IReadOnlySet<Coordinate>? settled = null)
    {
        // Every ring as points at most StepKm apart. The points added here depend only on the edge, not on whose border it is.
        var rings = shapes.AsParallel().AsOrdered().Select(g => Polygons(g)
            .Select(p => p.InteriorRings.Prepend(p.ExteriorRing).Select(r => Split(r.Coordinates)).ToArray()).ToArray()).ToArray();
        var fixedPoints = new HashSet<Coordinate>(settled ?? new HashSet<Coordinate>());
        if (settled is not null)
            foreach (var (points, added) in rings.SelectMany(p => p).SelectMany(p => p))
                for (int i = 1, last = 0; i < points.Length; i++)
                {
                    if (added[i]) continue;
                    // The points added between two settled ones are settled too.
                    if (i > last + 1 && settled.Contains(points[last]) && settled.Contains(points[i])) fixedPoints.UnionWith(points[(last + 1)..i]);
                    last = i;
                }
        var spots = rings.SelectMany(p => p).SelectMany(p => p).SelectMany(r => r.Points).Distinct().AsParallel()
            .Select(c => (c, Spot: Nearest(c))).Where(x => x.Spot is not null && (x.Spot.Km <= SameLineKm || !fixedPoints.Contains(x.c))).ToDictionary(x => x.c, x => x.Spot!);
        var traces = rings.SelectMany(p => p).SelectMany(p => p).SelectMany(r => Edges(r.Points)).Distinct()
            .Where(e => spots.ContainsKey(e.A) && spots.ContainsKey(e.B)).AsParallel()
            .Select(e => (e, Trace: Follow(e, spots[e.A], spots[e.B]))).Where(x => x.Trace is not null).ToDictionary(x => x.e, x => x.Trace!);

        var banned = new HashSet<Edge>();
        while (true)
        {
            var used = rings.AsParallel().SelectMany(p => p).SelectMany(p => p).SelectMany(r => Runs(r.Points, traces, banned)).ToHashSet();
            var moved = used.SelectMany(e => new[] { e.A, e.B }).ToHashSet();
            var bad = new System.Collections.Concurrent.ConcurrentBag<Edge>();
            var result = new Geometry[shapes.Count];
            Parallel.For(0, result.Length, i =>
            {
                if (!rings[i].Any(p => p.Any(r => r.Points.Any(moved.Contains)))) { result[i] = shapes[i]; return; }
                var parts = new List<Geometry>();
                foreach (var polygon in rings[i])
                {
                    var built = polygon.Select(r => Build(r, spots, traces, used, moved)).ToArray();
                    double before = Area(polygon[0].Points), after = Area(built[0]);
                    if (Math.Abs(after - before) > MaxAreaChange * before)
                        foreach (var e in Edges(polygon[0].Points).Where(used.Contains)) bad.Add(e);
                    for (int h = 1; h < polygon.Length; h++)
                        if (Math.Abs(Area(built[h]) - Area(polygon[h].Points)) > MaxAreaChange * Area(polygon[h].Points))
                            foreach (var e in Edges(polygon[h].Points).Where(used.Contains)) bad.Add(e);
                    if (built[0].Length < 4) continue;
                    var factory = GeometryFactory.Default;
                    parts.Add(factory.CreatePolygon(factory.CreateLinearRing(built[0]),
                        built.Skip(1).Where(h => h.Length >= 4).Select(factory.CreateLinearRing).ToArray()));
                }
                result[i] = parts.Count == 0 ? shapes[i] : GeometryFactory.Default.CreateMultiPolygon(parts.Cast<Polygon>().ToArray());
            });
            if (bad.IsEmpty)
            {
                Parallel.For(0, result.Length, i => { if (!ReferenceEquals(result[i], shapes[i])) result[i] = Shapes.Clean(result[i]); });
                return result;
            }
            banned.UnionWith(bad); // both sides of these edges stay as they were
        }
    }

    private static Coordinate[] Build((Coordinate[] Points, bool[] Added) ring, Dictionary<Coordinate, Spot> spots,
        Dictionary<Edge, Trace> traces, HashSet<Edge> used, HashSet<Coordinate> moved)
    {
        var line = new List<Coordinate>();
        void Add(Coordinate c)
        {
            if (line.Count > 0 && line[^1].Equals2D(c)) return;
            if (line.Count > 1 && line[^2].Equals2D(c)) line.RemoveAt(line.Count - 1); // forth and back along the exact line
            else line.Add(c);
        }
        for (int i = 0; i < ring.Points.Length; i++)
        {
            var c = ring.Points[i];
            if (i > 0 && Key(ring.Points[i - 1], c) is var e && used.Contains(e))
                foreach (var p in e.A.Equals2D(c) ? traces[e].Between.Reverse() : traces[e].Between) Add(p);
            if (moved.Contains(c)) Add(spots[c].Point);
            else if (!ring.Added[i]) Add(c);
        }
        if (line.Count > 0 && !line[0].Equals2D(line[^1])) line.Add(line[0].Copy());
        return line.ToArray();
    }

    /// <summary>The edges of one ring that belong to a long enough stretch beside an exact line.</summary>
    private static IEnumerable<Edge> Runs(Coordinate[] ring, Dictionary<Edge, Trace> traces, HashSet<Edge> banned)
    {
        var edges = Edges(ring).ToArray();
        bool Fits(Edge e) => traces.ContainsKey(e) && !banned.Contains(e);
        int start = Array.FindIndex(edges, e => !Fits(e)); // so that no stretch is cut where the ring happens to begin
        if (start > 0) edges = [.. edges[start..], .. edges[..start]];
        for (int i = 0; i < edges.Length; i++)
        {
            if (!Fits(edges[i])) continue;
            int from = i, to = i;
            while (to + 1 < edges.Length && Fits(edges[to + 1])) to++;
            i = to;
            // Where the border turns away, or follows the coast, its last edges no longer go along the line.
            while (from <= to && traces[edges[from]].Km < 0.3 * Length(edges[from])) from++;
            while (to >= from && traces[edges[to]].Km < 0.3 * Length(edges[to])) to--;
            if (to < from) continue;
            var run = edges[from..(to + 1)];
            double rough = run.Sum(Length), exact = run.Sum(e => traces[e].Km);
            if (rough >= RunKm && exact >= MinRatio * rough && exact <= MaxRatio * rough)
                foreach (var e in run) yield return e;
        }
    }

    private Spot? Nearest(Coordinate c)
    {
        double lon = near / KmPerDegree / Squeeze(c.Y), lat = near / KmPerDegree;
        Spot? best = null;
        foreach (var (a, b) in tree.Query(new Envelope(c.X - lon, c.X + lon, c.Y - lat, c.Y + lat)))
        {
            Coordinate p = nodes[a], q = nodes[b];
            double s = Squeeze(c.Y), dx = (q.X - p.X) * s, dy = q.Y - p.Y;
            double t = Math.Clamp(((c.X - p.X) * s * dx + (c.Y - p.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            var on = t == 0 ? p : t == 1 ? q : new Coordinate(p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y));
            double km = Km(c, on);
            if (km <= near && (best is null || km < best.Km)) best = new Spot(on, a, b, km);
        }
        return best;
    }

    /// <summary>The way along the exact lines between the places nearest to the two ends of an edge.</summary>
    private Trace? Follow(Edge edge, Spot a, Spot b)
    {
        if ((a.A, a.B) == (b.A, b.B)) return new Trace([], Km(a.Point, b.Point));
        double limit = MaxRatio * Length(edge) + 2 * near;
        var cost = new Dictionary<int, double>();
        var previous = new Dictionary<int, int>();
        var queue = new PriorityQueue<int, double>();
        void Reach(int node, double km, int from)
        {
            if (km > limit || cost.TryGetValue(node, out double old) && old <= km || FromEdge(nodes[node], edge) > DetourKm) return;
            cost[node] = km;
            previous[node] = from;
            queue.Enqueue(node, km);
        }
        Reach(a.A, Km(a.Point, nodes[a.A]), -1);
        Reach(a.B, Km(a.Point, nodes[a.B]), -1);
        (double Km, int Node) end = (double.MaxValue, -1);
        while (queue.TryDequeue(out int node, out double km))
        {
            if (km >= end.Km) break;
            if (km > cost[node]) continue;
            if (node == b.A || node == b.B) { double all = km + Km(nodes[node], b.Point); if (all < end.Km) end = (all, node); }
            foreach (var (to, step) in links[node]) Reach(to, km + step, node);
        }
        if (end.Node < 0) return null;
        var path = new List<Coordinate>();
        for (int n = end.Node; n >= 0; n = previous[n]) path.Add(nodes[n]);
        path.Reverse();
        return new Trace(path.ToArray(), end.Km);
    }

    private static (Coordinate[] Points, bool[] Added) Split(Coordinate[] ring)
    {
        var points = new List<Coordinate> { ring[0] };
        var added = new List<bool> { false };
        for (int i = 1; i < ring.Length; i++)
        {
            var e = Key(ring[i - 1], ring[i]);
            int parts = Math.Max(1, (int)Math.Ceiling(Length(e) / StepKm));
            bool forward = e.A.Equals2D(ring[i - 1]);
            for (int k = 1; k < parts; k++)
            {
                double t = (double)(forward ? k : parts - k) / parts; // measured from the same end for both neighbors
                points.Add(new Coordinate(e.A.X + t * (e.B.X - e.A.X), e.A.Y + t * (e.B.Y - e.A.Y)));
                added.Add(true);
            }
            points.Add(ring[i]);
            added.Add(false);
        }
        return (points.ToArray(), added.ToArray());
    }

    private static IEnumerable<Edge> Edges(Coordinate[] ring) => ring.Skip(1).Select((c, i) => Key(ring[i], c)).Where(e => !e.A.Equals2D(e.B));
    private static Edge Key(Coordinate a, Coordinate b) => a.CompareTo(b) <= 0 ? new(a, b) : new(b, a);
    private static double Length(Edge e) => Km(e.A, e.B);
    private static double Area(Coordinate[] ring) => ring.Length < 4 ? 0 : Math.Abs(NetTopologySuite.Algorithm.Area.OfRing(ring));
    private static double Squeeze(double lat) => Math.Max(0.1, Math.Cos(lat * Math.PI / 180));
    public static double Km(Coordinate a, Coordinate b) =>
        KmPerDegree * Math.Sqrt(Math.Pow((a.X - b.X) * Squeeze((a.Y + b.Y) / 2), 2) + Math.Pow(a.Y - b.Y, 2));

    private static double FromEdge(Coordinate c, Edge e)
    {
        double s = Squeeze(c.Y), dx = (e.B.X - e.A.X) * s, dy = e.B.Y - e.A.Y;
        double t = Math.Clamp(((c.X - e.A.X) * s * dx + (c.Y - e.A.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        return Km(c, new Coordinate(e.A.X + t * (e.B.X - e.A.X), e.A.Y + t * (e.B.Y - e.A.Y)));
    }

    private static IEnumerable<Polygon> Polygons(Geometry g) => Enumerable.Range(0, g.NumGeometries).Select(g.GetGeometryN).OfType<Polygon>();
}

public static class Shapes
{
    private static readonly PrecisionModel Grid = new(Math.Pow(10, GeoJson.Decimals));

    /// <summary>Rounds to the precision that is written out, and mends an outline that crosses itself.</summary>
    public static MultiPolygon Clean(Geometry g)
    {
        var rounded = GeometryPrecisionReducer.ReducePointwise(g, Grid);
        if (!rounded.IsValid) rounded = GeometryFixer.Fix(rounded);
        return Areas(rounded.IsValid ? rounded : rounded.Buffer(0));
    }

    /// <summary>Drops the lines and points that an overlay leaves where two shapes just touch.</summary>
    public static MultiPolygon Areas(Geometry g) => g as MultiPolygon
        ?? g.Factory.CreateMultiPolygon(Enumerable.Range(0, g.NumGeometries).Select(g.GetGeometryN).OfType<Polygon>().Where(p => !p.IsEmpty).ToArray());
}
