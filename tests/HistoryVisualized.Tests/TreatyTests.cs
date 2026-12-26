using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

/// <summary>The rules, on made-up shapes, and the years in the real lists.</summary>
public class TreatyTests
{
    private static Geometry Box(double west, double south, double east, double north) => GeometryFactory.Default.ToGeometry(new Envelope(west, east, south, north));
    private static LineString[] Line(params double[] c) => [GeometryFactory.Default.CreateLineString(Enumerable.Range(0, c.Length / 2).Select(i => new Coordinate(c[2 * i], c[2 * i + 1])).ToArray())];
    private static TreatyBorders.State State(string name, int from, int to, Geometry g, params string[] members) => new(name, from, to, g, members.Length > 0 ? members.ToHashSet() : null);
    private static TreatyBorders.Piece? At(IEnumerable<TreatyBorders.Piece> pieces, string name, int year) => pieces.SingleOrDefault(p => p.Name == name && p.From <= year && year <= p.To);

    private static readonly List<TreatyBorders.Treaty> Treaties = TreatyBorders.ReadTreaties(File.ReadLines(Repository.File("data", "treaties", "treaties.csv")));
    private static readonly List<TreatyBorders.Added> Added = TreatyBorders.ReadStates(File.ReadLines(Repository.File("data", "treaties", "states.csv")));
    private static readonly List<TreatyBorders.Holding> Owners = TreatyBorders.ReadOwners(File.ReadLines(Repository.File("data", "treaties", "owners.csv")), Treaties, Added);

    private static readonly Dictionary<string, Geometry> TwoZones = new() { ["a"] = Box(0, 0, 10, 10), ["b"] = Box(10, 0, 20, 10) };
    private static List<TreatyBorders.Piece> Apply(params TreatyBorders.State[] states) => TreatyBorders.Apply(states, TwoZones,
        [new("a", 1783, 2026, "United States", 0), new("b", 1783, 1820, "Spain", 1), new("b", 1821, 2026, "United States", 2)], g => g.Area);

    [Theory]
    [InlineData("paris-1783", 1783)]
    [InlineData("san-lorenzo", 1796)]
    [InlineData("louisiana", 1804)]          // ratified in October 1803
    [InlineData("convention-1818", 1819)]
    [InlineData("adams-onis", 1821)]
    [InlineData("texas", 1836)]
    [InlineData("webster-ashburton", 1843)]  // ratified in October 1842
    [InlineData("texas-joins", 1846)]        // 29 December 1845
    [InlineData("oregon", 1847)]             // ratified on 17 July 1846
    [InlineData("guadalupe-hidalgo", 1848)]
    [InlineData("gadsden", 1854)]
    [InlineData("alaska", 1867)]
    [InlineData("paris-1898", 1899)]
    [InlineData("constitutional-act", 1792)] // 26 December 1791
    [InlineData("union-1840", 1841)]
    [InlineData("confederation", 1867)]      // on 1 July itself
    [InlineData("rupert-joins", 1871)]       // 15 July 1870
    [InlineData("british-columbia-joins", 1872)] // 20 July 1871
    [InlineData("prince-edward-joins", 1873)]
    [InlineData("arctic-joins", 1881)]       // 1 September 1880
    [InlineData("newfoundland", 1949)]
    public void ATreatyCountsFromTheFirstYearItWasInForceOnTheFirstOfJuly(string id, int year) => Assert.Equal(year, Treaties.Single(t => t.Id == id).FirstYear);

    [Fact]
    public void EveryZoneAlwaysHasExactlyOneOwner() => Assert.All(Owners.GroupBy(o => o.Zone), zone =>
    {
        Assert.Equal(Timeline.LastShown, zone.Last().To);
        Assert.All(zone.Zip(zone.Skip(1)), p => Assert.Equal(p.First.To + 1, p.Second.From));
    });

    [Fact]
    public void ForAFortTheLandGoesToTheOwnerOfTheZone()
    {
        var pieces = Apply(State("United States of America", 1783, 2026, Box(0, 0, 4, 4)), State("Spanish Empire", 1783, 1900, Box(-30, -30, -20, -20)),
            State("North West Company", 1788, 1821, Box(5, 5, 5.1, 5.1)));
        Assert.DoesNotContain(pieces, p => p.Name == "North West Company");
        Assert.Equal(100, At(pieces, "United States of America", 1800)!.Geometry.Area, 3);
        Assert.Equal(200, At(pieces, "United States of America", 1821)!.Geometry.Area, 3);
        Assert.Equal(200, At(pieces, "Spanish Empire", 1820)!.Geometry.Area, 3); // the land outside the zones stays
        Assert.Equal(100, At(pieces, "Spanish Empire", 1821)!.Geometry.Area, 3);
    }

    [Fact]
    public void LandOutsideTheZonesAndEarlierYearsStay()
    {
        var town = Box(30, 0, 30.1, 0.1);
        var pieces = Apply(State("United States of America", 1776, 2026, Box(0, 0, 4, 4)), State("Small state", 1700, 1900, town));
        Assert.Same(town, Assert.Single(pieces, p => p.Name == "Small state").Geometry);
        Assert.Null(At(pieces, "United States of America", 1782)!.Treaties);
        Assert.Equal(16, At(pieces, "United States of America", 1782)!.Geometry.Area, 3);
    }

    [Fact]
    public void AnEmpireGetsTheLandOfItsMembers()
    {
        var pieces = Apply(State("United States of America", 1783, 2026, Box(0, 0, 4, 4)), State("Spanish Empire", 1783, 1900, Box(11, 1, 12, 2)),
            State("(Spanish Empire)", 1783, 1900, Box(11, 1, 12, 2), "Spanish Empire"));
        Assert.Equal(100, At(pieces, "(Spanish Empire)", 1800)!.Geometry.Area, 3);
        Assert.Null(At(pieces, "(Spanish Empire)", 1821)); // nothing is left, so nothing is shown
    }

    [Fact]
    public void AStateThatTheSourceLacksIsInTheEmpireUntilItsLastYearThere()
    {
        var pieces = TreatyBorders.Apply([State("British Colonial Empire", 1783, 1950, Box(0, 0, 10, 10)), State("(British Empire)", 1783, 1950, Box(0, 0, 10, 10), "British Colonial Empire")],
            new Dictionary<string, Geometry> { ["a"] = Box(0, 0, 4, 10) }, [new("a", 1783, 1866, "Lower Canada", 0), new("a", 1867, 2026, "Canada", 0)], g => g.Area,
            [new("Lower Canada", "", "", "", 2026), new("Canada", "", "", "", 1931)]);
        Assert.Equal(40, At(pieces, "Lower Canada", 1800)!.Geometry.Area, 3);
        Assert.Null(At(pieces, "Lower Canada", 1867));
        Assert.Equal(60, At(pieces, "British Colonial Empire", 1900)!.Geometry.Area, 3);
        Assert.Equal(100, At(pieces, "(British Empire)", 1931)!.Geometry.Area, 3);
        Assert.Equal(60, At(pieces, "(British Empire)", 1932)!.Geometry.Area, 3);
        Assert.Equal(40, At(pieces, "Canada", 1932)!.Geometry.Area, 3);
    }

    [Fact]
    public void TheConfederacyKeepsItsLandButNotItsForts()
    {
        var held = GeometryFactory.Default.CreateMultiPolygon([(Polygon)Box(0, 0, 5, 5), (Polygon)Box(8, 8, 8.1, 8.1)]);
        var pieces = Apply(State("United States of America", 1783, 2026, Box(0, 0, 4, 4)), State("Confederate States of America", 1861, 1865, held));
        Assert.Equal(25, At(pieces, "Confederate States of America", 1862)!.Geometry.Area, 3);
        Assert.Equal(175, At(pieces, "United States of America", 1862)!.Geometry.Area, 3);
        Assert.Equal(200, At(pieces, "United States of America", 1866)!.Geometry.Area, 3);
    }

    [Fact]
    public void ZonesFillTheAreaWithoutGapsAndIslandsGoToTheNearestZone()
    {
        var area = GeometryFactory.Default.CreateMultiPolygon([(Polygon)Box(0, 0, 10, 10), (Polygon)Box(10.5, 1, 11, 2)]);
        var lines = new Dictionary<string, LineString[]> { ["border"] = Line(4, -1, 4, 12), ["stub"] = Line(6, 5, 7, 5) };
        var zones = TreatyZones.Cut(area, lines, new Dictionary<string, Coordinate[]> { ["west"] = [new(1, 1)], ["east"] = [new(9, 9)] });
        Assert.Equal(40, zones["west"].Area, 6);
        Assert.Equal(60.5, zones["east"].Area, 6);
    }

    [Fact]
    public void ABrokenLineStopsTheImport() => Assert.Throws<InvalidDataException>(() => TreatyZones.Cut(Box(0, 0, 10, 10),
        new Dictionary<string, LineString[]> { ["border"] = Line(4, -1, 4, 9) }, new Dictionary<string, Coordinate[]> { ["west"] = [new(1, 1)], ["east"] = [new(9, 9)] }));

    [Fact]
    public void AreaIsMeasuredOnTheGlobe() => Assert.Equal(12364, TreatyZones.Km2(Box(0, 0, 1, 1)), 1.0); // one degree by one degree at the equator
}

internal static class Repository
{
    public static string File(params string[] path)
    {
        string root = AppContext.BaseDirectory;
        while (!System.IO.File.Exists(Path.Combine(root, "HistoryVisualized.slnx"))) root = Path.GetDirectoryName(root)!;
        return Path.Combine([root, .. path]);
    }
}
