using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class RiverTests
{
    private static readonly RiverBorders.River Listed = new("Test", 1800, 1850, [new(0, 0.1), new(1, 0.1)], "Treaty", "https://example.org");
    private static readonly LineString Course = Line((-0.5, 0.1), (0, 0.1), (0.5, 0.15), (1, 0.1), (1.5, 0.1));

    private static LineString Line(params (double X, double Y)[] points) =>
        GeometryFactory.Default.CreateLineString(points.Select(p => new Coordinate(p.X, p.Y)).ToArray());

    private static Polygon Box(double south, double north) => GeometryFactory.Default.CreatePolygon(
        [new(0, south), new(1, south), new(1, north), new(0, north), new(0, south)]);

    [Fact]
    public void MovesOnlyBordersOfTheListedYears()
    {
        var (shapes, _, rivers) = RiverBorders.Fit([Box(0, 1), Box(-1, 0), Box(0, 1)], [(1790, 1820), (1790, 1820), (1900, 1950)], [Listed], [Course]);
        Assert.True(shapes[1].Covers(new Point(0.5, 0.13)));
        Assert.False(shapes[0].Covers(new Point(0.5, 0.13)));
        Assert.True(shapes[2].EqualsTopologically(Box(0, 1)));
        Assert.Equal([0], rivers[0]);
        Assert.Empty(rivers[2]);
    }

    [Fact]
    public void MovesANeighborThatOnlyStartsAfterTheListedYears()
    {
        // The northern state changes in 1860; the southern one stays, so the new northern shape must keep fitting to it.
        var (shapes, _, _) = RiverBorders.Fit([Box(0, 1), Box(-1, 0), Box(0, 1)], [(1790, 1859), (1790, 1900), (1860, 1900)], [Listed], [Course]);
        Assert.Equal(0, shapes[1].Intersection(shapes[2]).Area, 6);
        Assert.True(shapes[2].EqualsTopologically(shapes[0]));
    }

    [Fact]
    public void TracesARiverAcrossASmallBreak()
    {
        var course = RiverBorders.Trace([Listed], [Line((-0.5, 0.1), (0, 0.1), (0.5, 0.1)), Line((0.51, 0.1), (1, 0.1), (1.5, 0.1))])[0];
        Assert.Equal((0, 1), (course.StartPoint.X, course.EndPoint.X));
        Assert.Throws<InvalidDataException>(() => RiverBorders.Trace([Listed], [Line((-0.5, 0.1), (0, 0.1)), Line((1, 0.1), (1.5, 0.1))]));
    }

    [Theory]
    [InlineData("Po,1815,1859,9 45;10 45,,https://example.org")] // no source
    [InlineData("Po,1859,1815,9 45;10 45,Treaty,https://example.org")]
    [InlineData("Po,1815,1859,9 45;10 45,Treaty,")]
    public void RefusesARiverWithoutSourceOrYears(string line) =>
        Assert.Throws<InvalidDataException>(() => RiverBorders.ReadList(["header", line]));

    [Fact]
    public void ExactPointsStayWhereTheyAre()
    {
        var modern = new BorderSnapper([Line((-1, 0.05), (2, 0.05))]);
        var box = Box(0, 1);
        Assert.NotSame(box, modern.Snap([box])[0]);
        Assert.Same(box, modern.Snap([box], box.Coordinates.ToHashSet())[0]);
    }
}
