using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using Xunit;

namespace HistoryVisualized.Tests;

public class OceanTests
{
    [Fact]
    public void CutsTheOceanIntoSmallValidPiecesWithTheSameArea()
    {
        var factory = new GeometryFactory();
        // A sea of 60 by 40 degrees with 600 round islands.
        var islands = Enumerable.Range(0, 600).Select(i => (LinearRing)((Polygon)factory.CreatePoint(new Coordinate(1 + i % 30 * 2, 1 + i / 30 * 2)).Buffer(0.7)).ExteriorRing);
        var box = (Polygon)factory.ToGeometry(new Envelope(0, 60, 0, 40));
        var sea = factory.CreatePolygon((LinearRing)box.ExteriorRing, islands.ToArray());

        var pieces = OceanCutter.Cut(sea);

        Assert.True(pieces.Count > 10);
        Assert.All(pieces, p => Assert.True(p.IsValid && p.NumPoints <= OceanCutter.MaxPoints));
        var joined = NetTopologySuite.Operation.OverlayNG.OverlayNGRobust.Union(pieces);
        var rounded = NetTopologySuite.Precision.GeometryPrecisionReducer.Reduce(sea, new PrecisionModel(Math.Pow(10, GeoJson.Decimals)));
        Assert.Equal(rounded.Area, joined.Area, 0.05);
        Assert.False(joined.Contains(factory.CreatePoint(new Coordinate(31, 21)))); // the middle of an island stays land
    }
}
