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
/// Extends rough borders to the shore. Cliopatria's borders were traced from coarse images and often stop a few
/// kilometers inland. The map draws the sea over the borders, so it is enough to push a border a little way out to sea. Large lakes count as sea.
/// The rules: only strips up to <see cref="GapKm"/> wide between a border and the sea are filled, nothing crosses water
/// to land the polity does not hold, and no polity takes land that a neighbor holds at any time during the record.
/// </summary>
public static class CoastFitter
{
    public const double GapKm = 25;
    private const double OffshoreKm = 10;     // how far a border goes out to sea
    private const double ShoreKm = 60;
    private const double HeldKm2 = 100;       // land to hold before the coast of that land or island is filled
    private const double HeldShare = 0.2;     // or this share of a small island
    private const double SmallestGapKm2 = 3;
    private const double Cell = 5;            // degrees; the work is done in cells, each with nearly true distances
    private const double KmPerDegree = 111.2;
    private const double Gap = GapKm / KmPerDegree;
    private static readonly PrecisionModel Grid = new(Math.Pow(10, GeoJson.Decimals));

    public sealed record Shape(Geometry Geometry, int From, int To, Coordinate Label);

    private sealed record Landmass(Geometry Land, Geometry Reach);
    private sealed record Claim(int Id, Geometry Held, Geometry? Reach);

    /// <summary>Returns the extended shapes. A shape that needs no change comes back as the same object.</summary>
    public static Geometry[] Extend(IReadOnlyList<Shape> shapes, IReadOnlyList<Polygon> sea)
    {
        var seaTree = new STRtree<Polygon>();
        foreach (var piece in sea) seaTree.Insert(piece.EnvelopeInternal, piece);
        seaTree.Build();
        var shapeTree = new STRtree<int>();
        for (int i = 0; i < shapes.Count; i++) shapeTree.Insert(shapes[i].Geometry.EnvelopeInternal, i);
        shapeTree.Build();
        var valid = new Lazy<Geometry>[shapes.Count];
        for (int i = 0; i < valid.Length; i++) { var g = shapes[i].Geometry; valid[i] = new(() => g.IsValid ? g : GeometryFixer.Fix(g)); }

        var parts = new ConcurrentBag<Geometry>[shapes.Count];
        for (int i = 0; i < parts.Length; i++) parts[i] = [];
        var cells = from x in Enumerable.Range(0, (int)(360 / Cell)) from y in Enumerable.Range(0, (int)(180 / Cell)) select (X: -180 + x * Cell, Y: -90 + y * Cell);
        Parallel.ForEach(Partitioner.Create(cells, EnumerablePartitionerOptions.NoBuffering), c =>
        {
            foreach (var (id, part) in FitCell(new Envelope(c.X, c.X + Cell, c.Y, c.Y + Cell), shapes, valid, shapeTree, seaTree)) parts[id].Add(part);
        });

        var result = new Geometry[shapes.Count];
        Parallel.For(0, result.Length, i => result[i] = parts[i].IsEmpty ? shapes[i].Geometry
            : Areas(UnaryUnionNG.Union(parts[i].Prepend(valid[i].Value).Select(OnGrid), Grid)));
        return result;
    }

    private static List<(int Id, Geometry Part)> FitCell(Envelope cell, IReadOnlyList<Shape> shapes, Lazy<Geometry>[] valid, STRtree<int> shapeTree, STRtree<Polygon> seaTree)
    {
        // Longitudes are squeezed so that a buffer is about round. The window reaches past the cell, so cells fit together.
        double squeeze = Math.Max(0.1, Math.Cos(cell.Centre.Y * Math.PI / 180));
        var window = new Envelope(cell.MinX - 0.6 / squeeze, cell.MaxX + 0.6 / squeeze, cell.MinY - 0.6, cell.MaxY + 0.6);
        var pieces = seaTree.Query(window);
        if (pieces.Count == 0) return [];
        var found = shapeTree.Query(window).Order().ToList();
        if (found.Count == 0) return [];

        var factory = GeometryFactory.Default;
        var frame = factory.ToGeometry(window);
        var toLocal = AffineTransformation.ScaleInstance(squeeze, 1);
        var toMap = AffineTransformation.ScaleInstance(1 / squeeze, 1);
        var box = toLocal.Transform(frame);
        var sea = toLocal.Transform(Areas(OverlayNGRobust.Union(pieces.Select(p => (Geometry)p).Select(p => And(p, frame)))));
        if (sea.IsEmpty) return [];
        var seaReach = sea.Buffer(Gap / 2, 4);
        // Only land near the sea matters. Outlines that differ farther inland then count as the same, which saves most of the work.
        var shore = And(Areas(DouglasPeuckerSimplifier.Simplify(sea, 0.01)).Buffer(ShoreKm / KmPerDegree, 2), box);

        var lands = Parts(Minus(box, sea)).Select(p => (Land: Areas(DouglasPeuckerSimplifier.Simplify(p, 0.01)), Exact: p)).Where(l => !l.Land.IsEmpty).ToList();
        if (lands.Count == 0) return [];
        // Small islets near a shore go with that shore. Larger land across the water does not.
        var landTree = new STRtree<(Geometry Land, Geometry Exact)>();
        foreach (var l in lands.Where(l => Km2(l.Exact) >= HeldKm2)) landTree.Insert(l.Exact.EnvelopeInternal, l);
        var landmasses = new Landmass?[lands.Count];
        Parallel.For(0, lands.Count, i =>
        {
            var l = lands[i];
            if (shapeTree.Query(ToMap(l.Land.EnvelopeInternal)).Count == 0) return;
            Geometry reach = Areas(DouglasPeuckerSimplifier.Simplify(l.Exact.Buffer(OffshoreKm / KmPerDegree, 2), 0.05));
            var others = landTree.Query(reach.EnvelopeInternal).Where(o => o.Exact != l.Exact).Select(o => o.Land).ToList();
            if (others.Count > 0) reach = Minus(reach, OverlayNGRobust.Union(others));
            landmasses[i] = new Landmass(l.Land, reach);
        });
        var landmassTree = new STRtree<Landmass>();
        foreach (var l in landmasses.OfType<Landmass>()) landmassTree.Insert(l.Land.EnvelopeInternal, l);
        landmassTree.Build();

        // The same outline returns in many records, so each one is worked out once.
        var clipped = new Geometry[found.Count];
        Parallel.For(0, found.Count, i => clipped[i] = And(toLocal.Transform(And(valid[found[i]].Value, frame)), shore));
        var outlines = Enumerable.Range(0, found.Count).Where(i => !clipped[i].IsEmpty).GroupBy(i => clipped[i], i => found[i], new ExactComparer()).ToList();
        var reaches = new Geometry?[outlines.Count];
        Parallel.For(0, outlines.Count, i => reaches[i] = Reach(outlines[i].Key, seaReach, landmassTree));
        var claims = outlines.SelectMany((same, i) => same.Select(id => new Claim(id, same.Key, reaches[i]))).OrderBy(c => c.Id).ToList();

        var core = toLocal.Transform(factory.ToGeometry(cell));
        var result = new List<(int, Geometry)>();
        var cut = new Dictionary<(Geometry, string), Geometry>();
        var number = new Dictionary<Geometry, int>(ReferenceEqualityComparer.Instance);
        int Number(Geometry g) => number.TryGetValue(g, out int n) ? n : number[g] = number.Count;
        foreach (var claim in claims.Where(c => c.Reach is not null))
        {
            var a = shapes[claim.Id];
            var taken = new HashSet<Geometry>(ReferenceEqualityComparer.Instance);
            foreach (var other in claims)
            {
                var b = shapes[other.Id];
                if (other.Id == claim.Id || !Timeline.Overlaps(a.From, a.To, b.From, b.To)) continue;
                bool holds = claim.Reach!.EnvelopeInternal.Intersects(other.Held.EnvelopeInternal);
                bool rivals = other.Id < claim.Id && other.Reach is not null && claim.Reach.EnvelopeInternal.Intersects(other.Reach.EnvelopeInternal);
                if ((!holds && !rivals) || Nested(claim.Id, other.Id)) continue;
                if (holds) taken.Add(other.Held);
                if (rivals) taken.Add(other.Reach!);
            }
            string key = string.Join(',', taken.Select(Number).Order());
            if (!cut.TryGetValue((claim.Reach!, key), out var part))
            {
                part = claim.Reach!;
                foreach (var t in taken) part = Minus(part, t);
                cut[(claim.Reach!, key)] = part = toMap.Transform(And(part, core));
            }
            if (!part.IsEmpty) result.Add((claim.Id, part));
        }
        return result;

        Envelope ToMap(Envelope e) => new(e.MinX / squeeze, e.MaxX / squeeze, e.MinY, e.MaxY);

        // An empire and its members, or a disputed area drawn twice, share their coast.
        bool Nested(int a, int b) => Holds(a, shapes[b].Label) || Holds(b, shapes[a].Label);
        bool Holds(int id, Coordinate point) => shapes[id].Geometry.EnvelopeInternal.Contains(point)
            && NetTopologySuite.Algorithm.Locate.SimplePointInAreaLocator.Locate(point, shapes[id].Geometry) != Location.Exterior;
    }

    /// <summary>The area at sea and along the shore that goes to one polity, before its neighbors take their part.</summary>
    private static Geometry? Reach(Geometry g, Geometry seaReach, STRtree<Landmass> landmasses)
    {
        if (!seaReach.EnvelopeInternal.Intersects(g.EnvelopeInternal)) return null;
        var grown = g.Buffer(Gap / 2, 4);
        if (!grown.Intersects(seaReach)) return null;
        var holding = new List<Landmass>();
        foreach (var land in landmasses.Query(g.EnvelopeInternal))
        {
            double area = Km2(And(land.Land, g));
            if (area >= HeldKm2 || area >= HeldShare * Km2(land.Land)) holding.Add(land);
        }
        if (holding.Count == 0) return null;
        // Growing and shrinking the polity together with the sea closes only narrow gaps between the two.
        var closed = OverlayNGRobust.Overlay(grown, seaReach, SpatialFunction.Union).Buffer(-Gap / 2, 4);
        var reach = And(And(closed, g.Buffer(Gap, 4)), holding.Count == 1 ? holding[0].Reach : OverlayNGRobust.Union(holding.Select(h => h.Reach)));
        // Land that can only be reached over water, such as the far side of a bay, stays as it is.
        var near = PreparedGeometryFactory.Prepare(g.Buffer(0.01, 2));
        double gap = 0;
        foreach (var land in holding)
            foreach (var piece in Parts(Minus(And(land.Land, reach), g)))
                if (Km2(piece) > 5 && !near.Intersects(piece)) reach = Minus(reach, piece.Buffer(0.01, 2));
                else gap += Km2(piece);
        // The outline is out at sea or inside the polity, so it needs little detail.
        return gap < SmallestGapKm2 ? null : Areas(DouglasPeuckerSimplifier.Simplify(reach, 0.015));
    }

    private static Geometry And(Geometry a, Geometry b) => Areas(OverlayNGRobust.Overlay(a, b, SpatialFunction.Intersection));
    private static Geometry Minus(Geometry a, Geometry b) => Areas(OverlayNGRobust.Overlay(a, b, SpatialFunction.Difference));
    // Rounding can make an outline cross itself, which the final union does not accept.
    private static Geometry OnGrid(Geometry g) => GeometryFixer.Fix(GeometryPrecisionReducer.ReducePointwise(g, Grid));
    private static double Km2(Geometry local) => local.Area * KmPerDegree * KmPerDegree;

    private static IEnumerable<Polygon> Parts(Geometry g) =>
        Enumerable.Range(0, g.NumGeometries).Select(g.GetGeometryN).OfType<Polygon>().Where(p => !p.IsEmpty);

    /// <summary>Drops the lines and points that an overlay leaves where two shapes just touch.</summary>
    private static MultiPolygon Areas(Geometry g) => g as MultiPolygon ?? g.Factory.CreateMultiPolygon(Parts(g).ToArray());

    private sealed class ExactComparer : IEqualityComparer<Geometry>
    {
        public bool Equals(Geometry? a, Geometry? b) => ReferenceEquals(a, b) || (a is not null && b is not null && a.EqualsExact(b));
        public int GetHashCode(Geometry g) => HashCode.Combine(g.NumPoints, g.EnvelopeInternal.GetHashCode());
    }
}
