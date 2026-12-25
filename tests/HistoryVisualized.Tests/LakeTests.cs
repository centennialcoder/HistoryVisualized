using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using Xunit;

namespace HistoryVisualized.Tests;

public class LakeTests
{
    private static Geometry Box(double x1, double x2, double y1, double y2) =>
        GeometryFactory.Default.ToGeometry(new Envelope(x1, x2, y1, y2));

    private static readonly DatedLake Old = new("Old", null, 1986, true, Box(0, 2, 0, 2));

    [Fact]
    public void ARemnantStartsWhenTheOldLakeEnds()
    {
        Assert.Equal(1987, DatedLake.FirstYear(Box(0.5, 1, 0.5, 1), [Old]));
        Assert.Null(DatedLake.FirstYear(Box(1.9, 4, 0, 1), [Old]));
        Assert.Null(DatedLake.FirstYear(Box(8, 9, 0, 1), [Old]));
    }

    [Fact]
    public void OnlyEarlierBordersReachTheOldShore()
    {
        // The state stops 0.1 degrees (11 km) before the old shore.
        CoastFitter.Shape State(int from, int to) => new(Box(-3, -0.1, 0, 2), from, to, new Coordinate(-1.5, 1));
        var result = DatedLake.ExtendToOldShores([State(1900, 1980), State(1987, 2000)], [Old]);
        var strip = new Point(-0.05, 1);
        Assert.True(result[0].Contains(strip));
        Assert.False(result[1].Contains(strip));
    }

    [Fact]
    public void ADriedBedIsSplitAlongTheModernBorder()
    {
        // Two states around the lake, each 0.1 degrees short of the old shore, with a stray scrap of the north in the south.
        var around = Box(-3, 5, -3, 5).Difference(Box(-0.1, 2.1, -0.1, 2.1));
        var north = around.Intersection(Box(-3, 5, 1, 5)).Union(Box(0.5, 0.6, 0.2, 0.3));
        var south = around.Intersection(Box(-3, 5, -3, 1));
        var border = GeometryFactory.Default.CreateLineString([new(-3, 1), new(1, 1.2), new(5, 1)]);
        CoastFitter.Shape State(Geometry g, int from, int to) => new(g, from, to, new Coordinate(4, 4));
        var result = DatedLake.FillDriedBeds([State(north, 1991, 2024), State(south, 1991, 2024), State(north, 1900, 1950)], [Old], [border]);
        Assert.True(result[0].Contains(new Point(1, 1.5)));
        Assert.True(result[1].Contains(new Point(1, 1.1)));
        Assert.True(result[1].Contains(new Point(0.55, 0.25)));
        Assert.True(result[0].Contains(new Point(-0.05, 1.5)));
        Assert.Equal(0, result[0].Intersection(result[1]).Area, 1e-3);
        Assert.False(result[2].Contains(new Point(1, 1.5)));
    }

    [Fact]
    public void LakesChangeWhenAPeriodStartsOrEnds()
    {
        DatedLake[] lakes = [Old, new("Returns", null, -1, false, Old.Shape), new("Returns", 1921, 1963, false, Old.Shape)];
        Assert.Equal([1, 1921, 1964, 1987], DatedLake.ChangeYears(lakes));
    }

    [Fact]
    public void ReadsEveryPeriodAndRefusesAFileThatLacksALake()
    {
        string file = Path.GetTempFileName();
        void Write(params string[] names) => File.WriteAllText(file, "{\"features\":[" + string.Join(",", names.Select(n =>
            """{"properties":{"name":"NAME"},"geometry":{"type":"Polygon","coordinates":[[[0,0],[1,0],[1,1],[0,0]]]}}""".Replace("NAME", n))) + "]}");
        try
        {
            Write("Aral Sea", "Lake Chad", "Lop Nur", "Lake Texcoco");
            var lakes = DatedLake.Read(file);
            Assert.Equal([(null, 470), (1921, 1963)], lakes.Where(l => l.Name == "Lop Nur").Select(l => (l.From, l.To)));
            Assert.Equal("Aral Sea", Assert.Single(lakes, l => l.FitBorders).Name);
            Write("Aral Sea", "Lake Chad", "Lop Nur");
            Assert.Throws<InvalidDataException>(() => DatedLake.Read(file));
        }
        finally { File.Delete(file); }
    }
}
