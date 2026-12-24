using System.Collections.Concurrent;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Precision;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// A state that both sources know is drawn twice, the detailed border over the rough one. Where the rough one sticks out
/// in a strip, the strip goes to the rough neighbor on the other side. Wider areas stay: only the rough source may have them.
/// </summary>
public static class TwinFitter
{
    public const double StripKm = 25;
    private const double SmallestKm2 = 5;
    private const double StepKm = 3;
    private const double KmPerDegree = 111.2;
    private static readonly PrecisionModel Fine = new(1e6); // overlays on a fixed grid do not fail on lines that almost touch

    /// <param name="Traced">The outline before it was extended to the coast. Strips outside it lie at sea.</param>
    public sealed record State(string Name, string Wikidata, int From, int To, Geometry Geometry, bool CanGain = true, Geometry? Traced = null);
    /// <summary>A rough state for part of its time. The outline changes only where a detailed border changes beside it.</summary>
    public sealed record Piece(int Index, int From, int To, Geometry Geometry);

    private sealed record Change(int From, int To, bool Add, Geometry Area);

    public static bool AreTwins(string nameA, string wikidataA, string nameB, string wikidataB) =>
        nameA == nameB || (wikidataA != "" && wikidataA == wikidataB);

    public static List<Piece> Fit(IReadOnlyList<State> rough, IReadOnlyList<State> detailed)
    {
        var tree = new STRtree<int>();
        for (int i = 0; i < rough.Count; i++) tree.Insert(rough[i].Geometry.EnvelopeInternal, i);
        tree.Build();
        var changes = new ConcurrentBag<(int Index, Change Change)>();
        var pairs = from i in Enumerable.Range(0, rough.Count)
                    from d in detailed
                    let r = rough[i]
                    where r.CanGain && Timeline.Overlaps(r.From, r.To, d.From, d.To) && AreTwins(r.Name, r.Wikidata, d.Name, d.Wikidata)
                    select (Index: i, Detailed: d);
        Parallel.ForEach(Partitioner.Create(pairs.OrderByDescending(p => p.Detailed.Geometry.NumPoints), EnumerablePartitionerOptions.NoBuffering), p => { foreach (var c in FitPair(p.Index, p.Detailed, rough, tree)) changes.Add(c); });

        var byIndex = changes.ToLookup(c => c.Index, c => c.Change);
        return Enumerable.Range(0, rough.Count).AsParallel().AsOrdered().SelectMany(i => Cut(i, rough[i], byIndex[i].ToList())).ToList();
    }

    private static List<(int, Change)> FitPair(int index, State twin, IReadOnlyList<State> rough, STRtree<int> tree)
    {
        var state = rough[index];
        int from = Math.Max(state.From, twin.From), to = Math.Min(state.To, twin.To);
        var result = new List<(int, Change)>();

        // Longitudes are squeezed so that a buffer is about round.
        var window = twin.Geometry.EnvelopeInternal.Copy();
        double squeeze = Math.Max(0.1, Math.Cos(window.Centre.Y * Math.PI / 180));
        window.ExpandBy(1 / squeeze, 1);
        var frame = GeometryFactory.Default.ToGeometry(window);
        var toLocal = AffineTransformation.ScaleInstance(squeeze, 1);
        var toMap = AffineTransformation.ScaleInstance(1 / squeeze, 1);
        Geometry Local(Geometry g) => toLocal.Transform(And(g.IsValid ? g : GeometryFixer.Fix(g), frame));

        var detailed = Local(twin.Geometry);
        var outside = Minus(Local(state.Geometry), detailed);
        const double half = StripKm / 2 / KmPerDegree;
        var plain = Shapes.Areas(DouglasPeuckerSimplifier.Simplify(outside, 0.01)); // enough to tell how wide it is
        var wide = plain.Buffer(-half, 2).Buffer(half * 1.4, 2); // the extra reaches into the corners of a wide area
        var beside = PreparedGeometryFactory.Prepare(DouglasPeuckerSimplifier.Simplify(detailed, 0.005).Buffer(1.5 / KmPerDegree, 2));
        var strips = Shapes.Areas(GeometryFactory.Default.CreateMultiPolygon(Minus(outside, wide).Geometries.Cast<Polygon>()
            .Where(s => Km2(s) >= SmallestKm2 && beside.Intersects(s)).ToArray()));
        if (!strips.IsEmpty && state.Traced is not null)
        {
            var onLand = And(strips, Local(state.Traced)).Geometries.Where(p => Km2(p) >= SmallestKm2).Select(p => p.InteriorPoint).ToList();
            strips = Shapes.Areas(strips.Factory.CreateMultiPolygon(strips.Geometries.Cast<Polygon>()
                .Where(s => onLand.Any(p => s.EnvelopeInternal.Contains(p.Coordinate) && s.Contains(p))).ToArray()));
        }
        if (strips.IsEmpty) return result;

        // Only the ground around the strips matters.
        var around = strips.Buffer(StepKm / KmPerDegree, 2);
        var aroundFrame = around.EnvelopeInternal.Copy();
        Geometry Near(Geometry g) => And(toLocal.Transform(And(g.IsValid ? g : GeometryFixer.Fix(g), toMap.Transform(GeometryFactory.Default.ToGeometry(aroundFrame)))), around);

        var near = tree.Query(toMap.Transform(strips).EnvelopeInternal).Where(i => i != index && rough[i].CanGain
            && Timeline.Overlaps(rough[i].From, rough[i].To, from, to)
            && !AreTwins(rough[i].Name, rough[i].Wikidata, state.Name, state.Wikidata)).Order()
            .Select(i => (Index: i, Shape: Near(rough[i].Geometry)))
            // A state that already covers the strip is an empire or a member, not a neighbor.
            .Where(n => !n.Shape.IsEmpty && Km2(And(n.Shape, strips)) < 0.3 * Km2(strips)).ToList();

        // Neighbors come and go, so each stretch of years with the same neighbors is worked out by itself.
        var starts = near.SelectMany(n => new[] { rough[n.Index].From, rough[n.Index].To + 1 }).Append(from).Where(y => y >= from && y <= to).Distinct().Order().ToList();
        var shared = new Dictionary<string, Geometry?[]>();
        for (int k = 0; k < starts.Count; k++)
        {
            int first = starts[k], last = k + 1 < starts.Count ? starts[k + 1] - 1 : to;
            var now = near.Where(n => rough[n.Index].From <= first && rough[n.Index].To >= last).ToList();
            if (now.Count == 0) continue;
            string key = string.Join('|', now.Select(n => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(n.Shape.AsBinary()))));
            if (!shared.TryGetValue(key, out var gained)) shared[key] = gained = Share(strips, now.Select(n => n.Shape).ToList())
                .Select(g => g is null || Km2(g) < SmallestKm2 ? null : toMap.Transform(g)).ToArray();
            for (int n = 0; n < now.Count; n++)
            {
                if (gained[n] is not { } area) continue;
                result.Add((now[n].Index, new Change(first, last, true, area)));
                result.Add((index, new Change(first, last, false, area)));
            }
        }
        return result;
    }

    /// <summary>All neighbors grow into the strips at the same speed, so each place goes to the nearest one.</summary>
    private static Geometry?[] Share(Geometry strips, List<Geometry> neighbors)
    {
        var gained = new Geometry?[neighbors.Count];
        var front = neighbors.ToArray();
        var left = strips;
        for (double grown = 0; grown < 2 * StripKm && !left.IsEmpty; grown += StepKm)
            for (int n = 0; n < front.Length; n++)
            {
                if (front[n].IsEmpty) continue;
                var part = And(front[n].Buffer(StepKm / KmPerDegree, 2), left);
                front[n] = part; // only the new ground can lead to more
                if (part.IsEmpty) continue;
                gained[n] = gained[n] is { } old ? Overlay(old, part, SpatialFunction.Union) : part;
                left = Minus(left, part);
            }
        return gained;
    }

    private static IEnumerable<Piece> Cut(int index, State state, List<Change> changes)
    {
        var starts = changes.SelectMany(c => new[] { c.From, c.To + 1 }).Append(state.From).Where(y => y <= state.To).Distinct().Order().ToList();
        var pieces = new List<(int From, int To, List<Change> Changes)>();
        for (int k = 0; k < starts.Count; k++)
        {
            int last = k + 1 < starts.Count ? starts[k + 1] - 1 : state.To;
            var now = changes.Where(c => c.From <= starts[k] && c.To >= last).ToList();
            // Another neighbor may have come or gone without any effect on this outline.
            if (pieces.Count > 0 && pieces[^1].Changes.Select(c => (c.Add, c.Area)).ToHashSet().SetEquals(now.Select(c => (c.Add, c.Area))))
                pieces[^1] = pieces[^1] with { To = last };
            else pieces.Add((starts[k], last, now));
        }
        foreach (var (from, to, now) in pieces)
        {
            if (now.Count == 0) { yield return new Piece(index, from, to, state.Geometry); continue; }
            Geometry g = Shapes.Clean(state.Geometry);
            if (now.Where(c => c.Add).Select(c => (Geometry)Shapes.Clean(c.Area.Buffer(0.002, 1))).ToList() is { Count: > 0 } add) g = UnaryUnionNG.Union(add.Prepend(g), Fine);
            foreach (var c in now.Where(c => !c.Add)) g = Minus(g, c.Area);
            g = Shapes.Clean(g);
            yield return new Piece(index, from, to, g.IsEmpty ? state.Geometry : g);
        }
    }

    private static MultiPolygon And(Geometry a, Geometry b) => Overlay(a, b, SpatialFunction.Intersection);
    private static MultiPolygon Minus(Geometry a, Geometry b) => Overlay(a, b, SpatialFunction.Difference);
    private static MultiPolygon Overlay(Geometry a, Geometry b, SpatialFunction what)
    {
        try { return Shapes.Areas(OverlayNGRobust.Overlay(a, b, what)); }
        catch (TopologyException) { return Shapes.Areas(OverlayNG.Overlay(Mend(a), Mend(b), what, Fine)); }
        static Geometry Mend(Geometry g) => GeometryFixer.Fix(GeometryPrecisionReducer.ReducePointwise(g, Fine));
    }
    private static double Km2(Geometry local) => local.Area * KmPerDegree * KmPerDegree;
}
