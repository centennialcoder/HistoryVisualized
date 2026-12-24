using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Operation.Polygonize;

namespace HistoryVisualized.Import;

/// <summary>Lakes that had another shape in the past. Natural Earth has the old outlines, but not their years.</summary>
public sealed record DatedLake(string Name, int To, Geometry Shape)
{
    /// <summary>
    /// The Aral Sea shrank step by step: 68,000 km² in 1960, 60,200 in 1971, 55,700 in 1976, 41,000 in 1987, and under 10,000 today
    /// (P. Micklin, Desiccation of the Aral Sea, Science 241, 1988). There are outlines only for the full sea and for today's
    /// remnants, so the map changes in 1987, when the sea split in two. Until then, the full sea is the closer one.
    /// </summary>
    private static readonly Dictionary<string, int> LastYears = new() { ["Aral Sea"] = 1986 };

    public static List<DatedLake> Read(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        var lakes = doc.RootElement.GetProperty("features").EnumerateArray()
            .Select(f => (Name: f.GetProperty("properties").GetProperty("name").GetString() ?? "", Shape: f.GetProperty("geometry")))
            .Where(f => LastYears.ContainsKey(f.Name)).Select(f => new DatedLake(f.Name, LastYears[f.Name], GeoJson.ToGeometry(f.Shape))).ToList();
        if (lakes.Count != LastYears.Count) throw new InvalidDataException($"{file} lacks one of these lakes: {string.Join(", ", LastYears.Keys)}");
        return lakes;
    }

    /// <summary>The first year of a lake of today, if it is what an older and larger lake left behind.</summary>
    public static int? FirstYear(Geometry lake, IEnumerable<DatedLake> dated) =>
        dated.FirstOrDefault(d => d.Shape.EnvelopeInternal.Intersects(lake.EnvelopeInternal)
            && d.Shape.Intersection(lake).Area > lake.Area / 2) is { } old ? Timeline.Next(old.To) : null;

    /// <summary>Extends the borders of the years before the change to the old shore.</summary>
    public static Geometry[] ExtendToOldShores(IReadOnlyList<CoastFitter.Shape> shapes, IEnumerable<DatedLake> dated)
    {
        var result = shapes.Select(s => s.Geometry).ToArray();
        foreach (var lake in dated)
        {
            var area = lake.Shape.EnvelopeInternal.Copy();
            area.ExpandBy(1);
            int[] near = Enumerable.Range(0, result.Length).Where(i => shapes[i].From <= lake.To && result[i].EnvelopeInternal.Intersects(area)).ToArray();
            var extended = CoastFitter.Extend(near.Select(i => shapes[i] with { Geometry = result[i] }).ToArray(), OceanCutter.Cut(lake.Shape));
            for (int k = 0; k < near.Length; k++) result[near[k]] = extended[k];
        }
        return result;
    }

    private const double ShoreWidth = 0.25; // degrees; borders end within this distance of the old shore

    /// <summary>
    /// Cliopatria leaves a hole where the old lake was. Once it has dried up, the exact modern borders divide it, and each part
    /// belongs to the state that holds most of the shore around that part.
    /// </summary>
    public static Geometry[] FillDriedBeds(IReadOnlyList<CoastFitter.Shape> shapes, IEnumerable<DatedLake> dated, IReadOnlyList<LineString> modernBorders)
    {
        var result = shapes.Select(s => s.Geometry).ToArray();
        foreach (var lake in dated)
        {
            var region = lake.Shape.Buffer(ShoreWidth);
            var polygonizer = new Polygonizer();
            polygonizer.Add(modernBorders.Where(l => l.EnvelopeInternal.Intersects(region.EnvelopeInternal))
                .Aggregate(region.Boundary, (all, line) => OverlayNGRobust.Overlay(all, line, SpatialFunction.Union)));
            var parts = polygonizer.GetPolygons().Where(p => region.Contains(p.InteriorPoint))
                .Select(p => (Bed: p, Shore: Overlay(p, lake.Shape, SpatialFunction.Difference))).Where(p => !p.Shore.IsEmpty).ToList();
            // Before the change the old lake covers its bed, so records that began earlier can be filled as well.
            int[] near = Enumerable.Range(0, result.Length).Where(i => shapes[i].To > lake.To && result[i].EnvelopeInternal.Intersects(region.EnvelopeInternal)).ToArray();
            var before = result.ToArray();
            bool Holds(int i, Geometry shore) => Overlay(before[i], shore, SpatialFunction.Intersection).Area > shore.Area / 2;
            var holders = parts.Select(p => near.Where(i => Holds(i, p.Shore)).ToHashSet()).ToList();
            foreach (int i in near)
            {
                var shape = Overlay(before[i], lake.Shape, SpatialFunction.Difference);
                for (int p = 0; p < parts.Count; p++)
                {
                    if (!holders[p].Contains(i)) continue;
                    Geometry bed = parts[p].Bed;
                    foreach (int j in near)
                        if (!holders[p].Contains(j) && shapes[j].From <= shapes[i].To && shapes[j].To >= shapes[i].From)
                            bed = Overlay(bed, Overlay(before[j], lake.Shape, SpatialFunction.Difference), SpatialFunction.Difference);
                    shape = Overlay(shape, bed, SpatialFunction.Union);
                }
                result[i] = Shapes.Clean(shape);
            }
        }
        return result;
    }

    private static Geometry Overlay(Geometry a, Geometry b, SpatialFunction how) => Shapes.Areas(OverlayNGRobust.Overlay(a, b, how));
}
