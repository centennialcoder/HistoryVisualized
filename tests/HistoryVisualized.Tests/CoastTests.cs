using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using Xunit;

namespace HistoryVisualized.Tests;

/// <summary>Land lies between 0 and 4 degrees north, with sea to the south. 0.1 degrees is about 11 km.</summary>
public class CoastTests
{
    private static readonly GeometryFactory Factory = GeometryFactory.Default;
    private static Polygon Box(double x1, double x2, double y1, double y2) => (Polygon)Factory.ToGeometry(new Envelope(x1, x2, y1, y2));
    private static CoastFitter.Shape Land(Geometry g, int from = 100, int to = 200) => new(g, from, to, g.InteriorPoint.Coordinate);
    private static bool Has(Geometry g, double x, double y) => g.Contains(Factory.CreatePoint(new Coordinate(x, y)));
    private static readonly Polygon[] South = [Box(0, 20, -4, 0)];

    [Fact]
    public void ClosesANarrowGapToTheSea()
    {
        var g = Assert.Single(CoastFitter.Extend([Land(Box(6, 9, 0.1, 3))], South));
        Assert.True(g.IsValid);
        Assert.True(Has(g, 7.5, 0.05));
        Assert.True(Has(g, 7.5, -0.03)); // a little way out to sea, so the line itself is hidden
        Assert.False(Has(g, 7.5, -0.5));
        Assert.False(Has(g, 9.2, 0.05)); // not sideways along a coast that nobody holds
        Assert.False(Has(g, 7.5, 3.05)); // inland borders stay as they are
    }

    [Fact]
    public void LeavesAWideGapAndInlandStatesAlone()
    {
        var wide = Land(Box(6, 9, 0.5, 3));
        Assert.Same(wide.Geometry, Assert.Single(CoastFitter.Extend([wide], South)));
    }

    [Fact]
    public void DoesNotCrossWaterToOtherLand()
    {
        // A strait of 0.05 degrees (5.5 km), with a large island south of it.
        Polygon[] sea = [Box(0, 20, -0.05, 0), Box(0, 20, -4, -2), Box(0, 5, -2.001, -0.049), Box(12, 20, -2.001, -0.049)];
        var g = Assert.Single(CoastFitter.Extend([Land(Box(6, 9, 0.1, 3))], sea));
        Assert.True(Has(g, 7.5, 0.05));
        Assert.False(Has(g, 7.5, -0.07));
    }

    [Fact]
    public void NeighborsKeepTheirLandAndDoNotOverlap()
    {
        var shapes = CoastFitter.Extend([Land(Box(5, 7, 0.1, 3)), Land(Box(7, 9, 0.05, 3), 150, 300)], South);
        Assert.True(Has(shapes[0], 6.7, 0.03));
        Assert.True(Has(shapes[1], 7.3, 0.03));
        Assert.False(Has(shapes[0], 7.05, 0.07));
        Assert.True(shapes[0].Intersection(shapes[1]).Area < 0.0001);
    }

    [Fact]
    public void AnEmpireAndItsMemberBothReachTheSea()
    {
        var shapes = CoastFitter.Extend([Land(Box(5, 9, 0.1, 3)), Land(Box(6, 7, 0.1, 2))], South);
        Assert.All(shapes, s => Assert.True(Has(s, 6.5, 0.05)));
    }

    [Fact]
    public void WorksAcrossTheEdgesOfItsCells()
    {
        var g = Assert.Single(CoastFitter.Extend([Land(Box(3, 13, 0.1, 3))], South));
        Assert.True(g.IsValid);
        Assert.Equal(1, g.NumGeometries);
        foreach (double x in new[] { 4.99, 5, 5.01, 9.99, 10, 10.01 }) Assert.True(Has(g, x, 0.05));
    }
}
