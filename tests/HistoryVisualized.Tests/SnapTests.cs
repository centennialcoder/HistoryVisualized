using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using Xunit;

namespace HistoryVisualized.Tests;

/// <summary>Near the equator, 0.1 degrees is about 11 km.</summary>
public class SnapTests
{
    private static readonly GeometryFactory Factory = GeometryFactory.Default;
    private static LineString Line(params (double X, double Y)[] p) => Factory.CreateLineString(p.Select(c => new Coordinate(c.X, c.Y)).ToArray());
    private static Geometry Area(params (double X, double Y)[] p) =>
        Factory.CreatePolygon(p.Append(p[0]).Select(c => new Coordinate(c.X, c.Y)).ToArray());
    private static Geometry Box(double x1, double x2, double y1, double y2) => Area((x1, y1), (x1, y2), (x2, y2), (x2, y1));
    private static bool Has(Geometry g, double x, double y) => g.Contains(Factory.CreatePoint(new Coordinate(x, y)));

    // A river with a bend, beside the rough straight border at y = 0.
    private static readonly LineString River = Line((-1, 0.05), (1, 0.05), (1.5, -0.08), (2, 0.05), (4, 0.05));

    [Fact]
    public void BothNeighborsMoveOntoTheExactLine()
    {
        var north = Area((0, 0), (0, 2), (3, 2), (3, 0), (1.5, 0));
        var south = Area((0, 0), (1.5, 0), (3, 0), (3, -2), (0, -2));
        var moved = new BorderSnapper([River]).Snap([north, south]);
        Assert.All(moved, g => Assert.True(g.IsValid));
        Assert.True(Has(moved[0], 1.5, -0.04));
        Assert.False(Has(moved[0], 0.5, 0.03));
        Assert.True(Has(moved[1], 0.5, 0.03));
        Assert.True(moved[0].Intersection(moved[1]).Area < 1e-6);
        Assert.Equal(north.Area + south.Area, moved[0].Union(moved[1]).Area, 1e-6);
    }

    [Fact]
    public void FarBordersAndCrossingBordersStayTheSame()
    {
        var far = Box(0, 3, 0.3, 2);
        var crossing = Box(0.5, 9, -3, 3);
        var moved = new BorderSnapper([Line((-1, 0), (2, 0))]).Snap([far, crossing]);
        Assert.Same(far, moved[0]);
        Assert.Same(crossing, moved[1]);
    }

    [Fact]
    public void ASmallStateIsNotFlattenedOntoTheLine()
    {
        var state = Box(0, 0.5, -0.05, 0.05);
        var moved = new BorderSnapper([Line((-1, 0), (2, 0))]).Snap([state]);
        Assert.Same(state, moved[0]);
    }

    private static TwinFitter.State State(string name, Geometry g, int from = 100, int to = 200) => new(name, "", from, to, g);

    [Fact]
    public void AStripBesideTheDetailedBorderGoesToTheNeighbor()
    {
        var pieces = TwinFitter.Fit(
            [State("A", Box(0, 3, 0, 2)), State("B", Box(0, 3, -2, 0))],
            [State("A", Box(0, 3, 0.1, 2))]);
        Assert.Equal(2, pieces.Count);
        Assert.False(Has(pieces[0].Geometry, 1.5, 0.05));
        Assert.True(Has(pieces[0].Geometry, 1.5, 0.2));
        Assert.True(Has(pieces[1].Geometry, 1.5, 0.05));
        Assert.True(Has(pieces[1].Geometry, 1.5, 0));
    }

    [Fact]
    public void AWideAreaStaysWithTheRoughState()
    {
        var a = Box(0, 3, 0, 2);
        var pieces = TwinFitter.Fit([State("A", a), State("B", Box(0, 3, -2, 0))], [State("A", Box(0, 3, 1, 2))]);
        Assert.True(Has(pieces[0].Geometry, 1.5, 0.05));
        Assert.True(Has(pieces[0].Geometry, 1.5, 0.95));
    }

    [Fact]
    public void AStripWithoutANeighborStays()
    {
        var a = Box(0, 3, 0, 2);
        Assert.Same(a, Assert.Single(TwinFitter.Fit([State("A", a)], [State("A", Box(0, 3, 0.1, 2))])).Geometry);
    }

    [Fact]
    public void OnlyTheYearsOfTheDetailedBorderChange()
    {
        var pieces = TwinFitter.Fit(
            [State("A", Box(0, 3, 0, 2)), State("B", Box(0, 3, -2, 0), 50, 170)],
            [State("A", Box(0, 3, 0.1, 2), 150, 300)]);
        Assert.Equal([(0, 100, 149), (0, 150, 170), (0, 171, 200), (1, 50, 149), (1, 150, 170)], pieces.Select(p => (p.Index, p.From, p.To)));
        Assert.True(Has(pieces[0].Geometry, 1.5, 0.05));
        Assert.False(Has(pieces[1].Geometry, 1.5, 0.05));
        Assert.True(Has(pieces[2].Geometry, 1.5, 0.05));
    }
}
