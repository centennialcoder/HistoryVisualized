using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Precision;

namespace HistoryVisualized.Import;

/// <summary>
/// Cuts the ocean into small pieces. Natural Earth has it as one shape with thousands of islands as holes, and the map
/// library fills a shape that complex wrongly at some scales: strips of sea ran across India and the Amazon.
/// </summary>
public static class OceanCutter
{
    public const int MaxPoints = 1500;
    private const double Overlap = 0.01; // degrees; hides hairlines between pieces
    private const double SmallestCell = 0.5;
    private static readonly GeometryFactory Factory = new(new PrecisionModel(Math.Pow(10, GeoJson.Decimals)));

    public static List<Polygon> Cut(Geometry shape)
    {
        // Rounds to the grid of the output file without making the shape cross itself.
        var clean = GeometryPrecisionReducer.Reduce(shape, Factory.PrecisionModel);
        return Split(clean, clean.EnvelopeInternal);
    }

    private static List<Polygon> Split(Geometry shape, Envelope cell)
    {
        if (shape.NumPoints <= MaxPoints || Math.Max(cell.Width, cell.Height) <= SmallestCell)
            return Enumerable.Range(0, shape.NumGeometries).Select(shape.GetGeometryN).OfType<Polygon>().Where(p => !p.IsEmpty).ToList();
        var middle = cell.Centre;
        var halves = cell.Width >= cell.Height
            ? new[] { new Envelope(cell.MinX, middle.X, cell.MinY, cell.MaxY), new Envelope(middle.X, cell.MaxX, cell.MinY, cell.MaxY) }
            : [new Envelope(cell.MinX, cell.MaxX, cell.MinY, middle.Y), new Envelope(cell.MinX, cell.MaxX, middle.Y, cell.MaxY)];
        var parts = new List<Polygon>[2];
        Parallel.For(0, 2, i =>
        {
            var box = halves[i].Copy();
            box.ExpandBy(Overlap);
            // Strict mode keeps only areas, not the lines and points where a coast just touches the cut.
            var cut = new OverlayNG(shape, Factory.ToGeometry(box), Factory.PrecisionModel, SpatialFunction.Intersection) { StrictMode = true };
            parts[i] = Split(cut.GetResult(), halves[i]);
        });
        return [.. parts[0], .. parts[1]];
    }
}
