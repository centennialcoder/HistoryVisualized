using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Operation.Polygonize;

namespace HistoryVisualized.Import;

/// <summary>
/// The outline of a lake as it was from one year to another. Natural Earth has the old outlines, but not their years.
/// FitBorders is set where Cliopatria leaves the lake out of the states around it.
/// </summary>
public sealed record DatedLake(string Name, int? From, int To, bool FitBorders, Geometry Shape)
{
    private sealed record Period(string Lake, int? From, int To, bool FitBorders = false);

    // There are no free outlines for the years in which a lake shrank, so each one changes in a single step.
    private static readonly Period[] Periods =
    [
        // 68,000 km² in 1960, 60,200 in 1971, 55,700 in 1976, 41,000 in 1987, and under 10,000 today (P. Micklin, Desiccation of the
        // Aral Sea, Science 241, 1988). It split in two in 1987; until then, the full sea is closer than today's remnants.
        new("Aral Sea", null, 1986, FitBorders: true),
        // 15,400 km² and still one lake in January 1973, 4,398 km² in 1975
        // (https://en.wikipedia.org/wiki/Lake_Chad, https://earthobservatory.nasa.gov/features/LakeChad).
        new("Lake Chad", null, 1973),
        // The water level fell from 360 to 470 (https://link.springer.com/article/10.1007/s40333-021-0099-9). Later the river ended in other
        // basins, returned in 1921, and the lake was dry again by 1964 (https://en.wikipedia.org/wiki/Lop_Nur).
        new("Lop Nur", null, 470),
        new("Lop Nur", 1921, 1963),
        // The outline includes the lakes joined to it, from Zumpango to Chalco. Drained step by step from 1608; 417 to 536 km² were left in the
        // 1860s (https://www.mdpi.com/2073-445X/11/4/542). The great drainage canal opened in 1900 (https://en.wikipedia.org/wiki/Desagüe).
        new("Lake Texcoco", null, 1899),
    ];

    public static List<DatedLake> Read(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        var shapes = doc.RootElement.GetProperty("features").EnumerateArray()
            .ToDictionary(f => f.GetProperty("properties").GetProperty("name").GetString() ?? "", f => GeoJson.ToGeometry(f.GetProperty("geometry")));
        if (Periods.FirstOrDefault(p => !shapes.ContainsKey(p.Lake)) is { } missing) throw new InvalidDataException($"{file} lacks {missing.Lake}.");
        return Periods.Select(p => new DatedLake(p.Lake, p.From, p.To, p.FitBorders, shapes[p.Lake])).ToList();
    }

    /// <summary>The years in which a lake appears, disappears or changes.</summary>
    public static IEnumerable<int> ChangeYears(IEnumerable<DatedLake> dated) =>
        dated.SelectMany(d => d.From is { } from ? new[] { from, Timeline.Next(d.To) } : [Timeline.Next(d.To)]).Distinct().Order();

    /// <summary>The first year of a lake of today, if it is what an older and larger lake left behind.</summary>
    public static int? FirstYear(Geometry lake, IEnumerable<DatedLake> dated) =>
        dated.LastOrDefault(d => d.Shape.EnvelopeInternal.Intersects(lake.EnvelopeInternal)
            && d.Shape.Intersection(lake).Area > lake.Area / 2) is { } old ? Timeline.Next(old.To) : null;

    /// <summary>Extends the borders of the years before the change to the old shore.</summary>
    public static Geometry[] ExtendToOldShores(IReadOnlyList<CoastFitter.Shape> shapes, IEnumerable<DatedLake> dated)
    {
        var result = shapes.Select(s => s.Geometry).ToArray();
        foreach (var lake in dated.Where(d => d.FitBorders))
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
        foreach (var lake in dated.Where(d => d.FitBorders))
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
