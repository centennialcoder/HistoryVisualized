using NetTopologySuite.Geometries;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// The outline of an empire, made from the lands that belong to it, so that it follows the borders on the map. The Holy Roman Empire needs
/// this: the source outlines only its small members after 1458. A state that also has lands outside the empire, such as Prussia, has a
/// line in data/added-shapes.csv that starts with "outline:" and gives the part inside.
/// </summary>
public static class Outlines
{
    private const string Mark = "outline:";
    private const double Gap = 0.02;         // degrees; shapes from two sources do not meet exactly
    private const double SmallestHole = 700; // km²

    public static bool IsOutline(AddedShapes.Line line) => line.Land.StartsWith(Mark);

    /// <param name="shapeOf">Gives the shape of a line in the list.</param>
    /// <returns>The outline and its years. Years without a change share one outline.</returns>
    public static List<(int From, int To, Geometry Geometry)> Build(string empire, int from, int to, IReadOnlyList<Dependencies.Part> parts, IReadOnlyList<Dependencies.Line> dependencies,
        IReadOnlyList<AddedShapes.Line> lines, Func<AddedShapes.Line, Geometry> shapeOf)
    {
        var lands = parts.Where(p => p.Line >= 0 ? dependencies[p.Line] is { } d && d.Overlord == empire && Dependencies.IsMember(d.Class) : p.Piece.Name == empire || p.Piece.Name == $"{empire} Minor States")
            .Select(p => (p.Piece.From, p.Piece.To, p.Piece.Geometry)).ToList();
        foreach (var line in lines.Where(l => l.Land == Mark + empire))
        {
            var shape = shapeOf(line);
            lands.AddRange(parts.Select(p => p.Piece).Where(p => line.Holders.Contains(p.Name) && Timeline.Overlaps(p.From, p.To, line.From, line.To) && p.Geometry.EnvelopeInternal.Intersects(shape.EnvelopeInternal))
                .AsParallel().AsOrdered().Select(p => (Math.Max(p.From, line.From), Math.Min(p.To, line.To), TreatyZones.And(Shapes.Clean(p.Geometry), shape))).ToList().Where(p => !p.Item3.IsEmpty));
        }
        lands = lands.Where(l => Timeline.Overlaps(l.From, l.To, from, to)).ToList();
        var starts = lands.SelectMany(l => new[] { l.From, Timeline.Next(l.To) }).Append(from).Append(Timeline.Next(to)).Where(y => y >= from && y <= Timeline.Next(to)).Distinct().Order().ToList();
        // One shape is in the outline of many years, so each is prepared once.
        var wide = lands.Select(l => l.Geometry).Distinct(ReferenceEqualityComparer.Instance).Cast<Geometry>().AsParallel().Select(g => (g, Wide: (Geometry)Shapes.Clean(g).Buffer(Gap, 2)))
            .ToDictionary(x => (object)x.g, x => x.Wide, ReferenceEqualityComparer.Instance);
        return starts.Zip(starts.Skip(1)).AsParallel().AsOrdered().Select(s => (s.First, Timeline.Previous(s.Second), Join(lands.Where(l => l.From <= s.First && s.First <= l.To).Select(l => wide[l.Geometry]))))
            .Where(o => !o.Item3.IsEmpty).ToList();
    }

    private static Geometry Join(IEnumerable<Geometry> wide)
    {
        var joined = TreatyZones.Union(wide).Buffer(-Gap, 2);
        var parts = TreatyZones.Parts(joined).OfType<Polygon>().Select(p => p.Factory.CreatePolygon(p.Shell, [.. p.Holes.Where(h => TreatyZones.Km2(p.Factory.CreatePolygon(h)) >= SmallestHole)])).ToArray();
        return Shapes.Clean(TopologyPreservingSimplifier.Simplify(GeometryFactory.Default.CreateMultiPolygon(parts), 0.004));
    }
}
