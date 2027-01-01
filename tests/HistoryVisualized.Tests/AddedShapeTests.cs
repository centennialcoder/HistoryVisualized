using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class AddedShapeTests
{
    private const string Header = "land,from,to,shape,taken from,wikipedia,wikidata,note";
    private static Geometry Box(double west, double south, double east, double north) => GeometryFactory.Default.ToGeometry(new Envelope(west, east, south, north));
    private static TreatyBorders.Piece Piece(int index, string name, int from, int to, Geometry g) => new(index, name, from, to, g, null, 0);
    private static List<TreatyBorders.Piece> Apply(string line, params TreatyBorders.Piece[] pieces) => AddedShapes.Apply(pieces, AddedShapes.Read([Header, line]), g => g.Area, _ => 0);

    [Fact]
    public void AnOccupiedLandComesBackAndItsOccupierLosesIt()
    {
        var map = Apply("Wallachia,5,6,Wallachia 4,Russia,,,Occupied", Piece(0, "Wallachia", 1, 4, Box(0, 0, 2, 2)), Piece(1, "Russia", 1, 9, Box(0, 0, 6, 6)));
        var land = Assert.Single(map, p => p.Name == "Wallachia" && p.From == 5);
        Assert.Equal((0, 6), (land.Index, land.To));
        Assert.True(land.Geometry.EqualsTopologically(Box(0, 0, 2, 2)));
        Assert.Equal([(1, 4, 36.0), (5, 6, 32.0), (7, 9, 36.0)], map.Where(p => p.Name == "Russia").OrderBy(p => p.From).Select(p => (p.From, p.To, Math.Round(p.Geometry.Area, 6))));
    }

    [Fact]
    public void TheOutlineOfAnEmpireFollowsTheLandsThatMoved()
    {
        TreatyBorders.Piece[] lands = [Piece(0, "Golden Horde", 1, 9, Box(2, 0, 6, 2)), Piece(1, "Hungary", 1, 9, Box(0, 0, 2, 2)), Piece(2, "Yuan", 1, 9, Box(8, 0, 9, 2))];
        var now = AddedShapes.Apply(lands, AddedShapes.Read([Header, "+Hungary,4,5,in 2 0 3 2,Golden Horde,,,Note", "+Golden Horde,8,9,in 6 0 7 2,,,,Note"]), g => g.Area, _ => 0);
        var outline = AddedShapes.FitUmbrellas([Piece(3, "Mongols", 1, 9, Box(2, 0, 6, 2))], lands, now, (_, land, _) => land != "Hungary", g => g.Area);
        Assert.Equal([(1, 8.0), (4, 6.0), (6, 8.0), (8, 10.0)], outline.OrderBy(p => p.From).Select(p => (p.From, Math.Round(p.Geometry.Area, 6))));
    }

    [Theory]
    [InlineData(1, 4, true, 40)] // partly inside: all of it
    [InlineData(-1, 4, true, 40)] // also when the source does not have the vassal
    [InlineData(1, 4, false, 36)] // not a vassal: stays as it is
    [InlineData(-1, 4, false, 36)]
    [InlineData(-1, 6, true, 36)] // only touches
    public void TheOutlineOfAnEmpireDoesNotRunThroughAVassal(int index, double west, bool vassal, double area)
    {
        var alamannia = Piece(index, "Alamannia", 1, 9, Box(west, 0, west + 4, 2));
        var outline = Assert.Single(AddedShapes.FitUmbrellas([Piece(2, "Franks", 1, 9, Box(0, 0, 6, 6))], [], [alamannia], (_, _, _) => null, g => g.Area, (_, _) => vassal));
        Assert.Equal(area, outline.Geometry.Area, 6);
    }

    [Fact]
    public void WithoutHoldersALandGetsOnlyWhatNobodyHolds()
    {
        var map = Apply("+Hungary,2,8,in 0 0 4 2,,,,Note", Piece(0, "Hungary", 1, 9, Box(0, 0, 1, 2)), Piece(1, "Venice", 4, 5, Box(3, 0, 6, 2)));
        Assert.Equal([(1, 1, 2.0), (2, 3, 8.0), (4, 5, 6.0), (6, 8, 8.0), (9, 9, 2.0)], map.Where(p => p.Name == "Hungary").OrderBy(p => p.From).Select(p => (p.From, p.To, Math.Round(p.Geometry.Area, 6))));
        Assert.Equal(6, Assert.Single(map, p => p.Name == "Venice").Geometry.Area, 6);
    }

    [Fact]
    public void ALandCanBeTheDifferenceOfTwoYearsOrTheInsideOfABox()
    {
        TreatyBorders.Piece[] map = [Piece(0, "Bulgaria", 1, 4, Box(0, 2, 4, 4)), Piece(0, "Bulgaria", 5, 9, Box(0, 0, 4, 4)), Piece(1, "Turkey", 1, 4, Box(0, -4, 4, 2))];
        var rumelia = Assert.Single(Apply("Rumelia,2,4,Bulgaria 5 - Bulgaria 4,Turkey,,,Note", map), p => p.Name == "Rumelia");
        Assert.True(rumelia.Geometry.EqualsTopologically(Box(0, 0, 4, 2)));
        Assert.Equal(-1, rumelia.Index);
        var south = Assert.Single(Apply("South,2,4,in 0 -4 1 -3 + in 1 -4 2 -3,Turkey,,,Note", map), p => p.Name == "South");
        Assert.True(south.Geometry.EqualsTopologically(Box(0, -4, 2, -3)));
        Assert.True(Assert.Single(Apply("Island,2,4,Bulgaria 5 in 0 0 1 1,,,,Note", map[..2]), p => p.Name == "Island").Geometry.EqualsTopologically(Box(0, 0, 1, 1)));
    }

    [Fact]
    public void HoldersCanFollowEachOther()
    {
        var map = Apply("Wallachia,5,8,Wallachia 4,Russia;Austria,,,Occupied", Piece(0, "Wallachia", 1, 4, Box(0, 0, 2, 2)), Piece(1, "Russia", 5, 6, Box(0, 0, 6, 6)), Piece(2, "Austria", 7, 8, Box(0, 0, 3, 6)));
        Assert.Equal([5, 6, 7, 8], map.Where(p => p.Name == "Wallachia" && p.From > 4).SelectMany(p => Enumerable.Range(p.From, p.To - p.From + 1)).Order());
    }

    [Fact]
    public void APlusAddsToTheLandThatIsAlreadyThere()
    {
        var map = Apply("+Hungary,3,8,in 2 0 4 2,Austria,,,Note", Piece(0, "Hungary", 1, 6, Box(0, 0, 2, 2)), Piece(1, "Austria", 1, 9, Box(2, 0, 6, 2)));
        Assert.Equal([(1, 2, 4.0), (3, 6, 8.0), (7, 8, 4.0)], map.Where(p => p.Name == "Hungary").OrderBy(p => p.From).Select(p => (p.From, p.To, Math.Round(p.Geometry.Area, 6))));
        Assert.Equal([8.0, 4.0, 8.0], map.Where(p => p.Name == "Austria").OrderBy(p => p.From).Select(p => Math.Round(p.Geometry.Area, 6)));
    }

    [Fact]
    public void FillingAGapDoesNotCountTheLandThatWasThereTwice()
    {
        var map = Apply("+Hungary,1,9,in 0 0 4 2,,,,Note", Piece(0, "Hungary", 1, 9, Box(0, 0, 3, 2)));
        var land = Assert.Single(map);
        Assert.Equal((8.0, 2.0), (Math.Round(land.Geometry.Area, 6), Math.Round(land.AddedKm2, 6)));
    }

    [Fact]
    public void AShapeCanBeTracedFromAMap()
    {
        using var file = System.Text.Json.JsonDocument.Parse("""{"features":[{"properties":{"name":"Trier","year":1789},"geometry":{"type":"Polygon","coordinates":[[[1,0],[3,0],[3,2],[1,2],[1,0]]]}}]}""");
        var map = AddedShapes.Apply([Piece(0, "Empire", 1, 9, Box(0, 0, 6, 2))], AddedShapes.Read([Header, "+Trier,3,4,drawn:Trier 1789,Empire,,,Note"]), g => g.Area, _ => 0, AddedShapes.ReadTraced(file, Sources.EmpireMaps.Url));
        var land = Assert.Single(map, p => p.Name == "Trier");
        Assert.True(land.Geometry.EqualsTopologically(Box(1, 0, 3, 2)));
        Assert.Same(Sources.EmpireMaps, Sources.DrawnFrom(land.Drawn!));
        Assert.Same(Sources.UnDistricts, Sources.DrawnFrom(Sources.TracedFrom("districts").Url));
    }

    [Fact]
    public void AShapeCanBeDrawnByHand()
    {
        Assert.Null(Sources.DrawnFrom("https://en.wikipedia.org/wiki/Banate_of_Bosnia"));
        Assert.Same(Sources.Shepherd, Sources.DrawnFrom("https://commons.wikimedia.org/wiki/File:Italy_1494_shepherd.jpg"));
        var drawn = AddedShapes.ReadDrawn(["name,year,points,source,url", "Rome,-500,1 0;3 0;3 2;1 2,An atlas,https://example.org/"]);
        var map = AddedShapes.Apply([Piece(0, "Etruscans", 1, 9, Box(0, 0, 6, 2))], AddedShapes.Read([Header, "Rome,3,4,drawn:Rome -500,Etruscans,,,Note"]), g => g.Area, _ => 0, drawn);
        var land = Assert.Single(map, p => p.Name == "Rome");
        Assert.True(land.Geometry.EqualsTopologically(Box(1, 0, 3, 2)));
        Assert.Equal("https://example.org/", land.Drawn);
        Assert.Empty(land.Detailed);
        Assert.All(map.Where(p => p.Name == "Etruscans"), p => Assert.Null(p.Drawn));
        Assert.Throws<InvalidDataException>(() => AddedShapes.ReadDrawn(["", "Rome,-500,0 0;2 2;2 0;0 2,An atlas,https://example.org/"]));
        Assert.Throws<InvalidDataException>(() => AddedShapes.ReadDrawn(["", "Rome,-500,1 0;3 0;3 2,,https://example.org/"]));
    }

    [Fact]
    public void AProvinceOfTodayCanBeAShape()
    {
        static string Feature(string code, double west, double east) =>
            $$"""{"properties":{"iso_3166_2":"{{code}}"},"geometry":{"type":"Polygon","coordinates":[[[{{west}},0],[{{east}},0],[{{east}},2],[{{west}},2],[{{west}},0]]] } }""";
        using var provinces = System.Text.Json.JsonDocument.Parse($$"""{"features":[{{Feature("US-VA", 0, 2)}},{{Feature("US-NC", 2, 4)}}]}""");
        var lines = AddedShapes.Read([Header, "Virginia,3,4,ne:US-VA,Britain,,,Note"]);
        var shapes = AddedShapes.ReadProvinces(provinces, lines);
        var map = AddedShapes.Apply([Piece(0, "Britain", 1, 9, Box(-3, 0, 6, 2))], lines, g => g.Area, _ => 0, shapes);
        var land = Assert.Single(map, p => p.Name == "Virginia");
        Assert.True(land.Provinces);
        Assert.True(land.Geometry.EnvelopeInternal.MinX < -0.3); // out to sea
        Assert.Equal(2, land.Geometry.EnvelopeInternal.MaxX, 6); // but not into North Carolina
        Assert.Throws<InvalidDataException>(() => AddedShapes.ReadProvinces(provinces, AddedShapes.Read([Header, "Nowhere,3,4,ne:US-XX,Britain,,,Note"])));
    }

    [Fact]
    public void LandCanBeTakenAwayForNobody()
    {
        var map = Apply("nobody,3,4,in 0 0 2 2,Rome,,,Note", Piece(0, "Rome", 1, 9, Box(0, 0, 6, 2)));
        Assert.Equal([(1, 2, 12.0), (3, 4, 8.0), (5, 9, 12.0)], map.OrderBy(p => p.From).Select(p => (p.From, p.To, p.Geometry.Area)));
    }

    [Fact]
    public void ADetailedShapeCanBeBorrowedAndIsRemembered()
    {
        var map = AddedShapes.Apply([Piece(0, "Austria", 1, 9, Box(0, 0, 6, 2))], AddedShapes.Read([Header, "Hungary,3,4,ohm:Hungary 7,Austria,,,Note"]),
            g => g.Area, _ => 0, [new AddedShapes.Detailed("Hungary", 6, 8, Box(1, 0, 3, 2), 42)]);
        var land = Assert.Single(map, p => p.Name == "Hungary");
        Assert.True(land.Geometry.EqualsTopologically(Box(1, 0, 3, 2)));
        Assert.Equal([42L], land.Detailed);
        Assert.All(map.Where(p => p.Name == "Austria"), p => Assert.Empty(p.Detailed));
    }

    [Theory]
    [InlineData("Wallachia,5,6,Wallachia 4,Russia,,,")]          // no note
    [InlineData("Wallachia,5,6,Wallachia,Russia,,,Note")]        // no year
    [InlineData("Wallachia,5,6,in 1 2 3,Russia,,,Note")]         // half a box
    [InlineData("Wallachia,5,6,Moldavia 4,Russia,,,Note")]       // not on the map
    [InlineData("Wallachia,5,6,Wallachia 4,Austria,,,Note")]     // held by somebody else
    [InlineData("Wallachia,4,6,Wallachia 4,Russia,,,Note")]      // already there
    public void ALineThatCannotBeRightStopsTheImport(string line) =>
        Assert.Throws<InvalidDataException>(() => Apply(line, Piece(0, "Wallachia", 1, 4, Box(0, 0, 2, 2)), Piece(1, "Russia", 1, 9, Box(0, 0, 6, 6))));
}
