using System.Text;
using System.Text.Json;
using HistoryVisualized.Import;

namespace HistoryVisualized.Tests;

public class ImportTests
{
    [Fact]
    public void ThereIsNoYearZero()
    {
        Assert.Equal(1, Timeline.Next(-1));
        Assert.Equal([-10, 1, 5], Timeline.ChangeYears([(-10, -1), (1, 4), (5, 9)]));
    }

    [Theory]
    [InlineData("CC0-1.0", true)]
    [InlineData("CC-BY-4.0", true)]
    [InlineData("CC-BY-2.5", true)]
    [InlineData("MIT", true)]
    [InlineData("GPL-3.0", false)]
    [InlineData("CC-BY-NC-4.0", false)]
    [InlineData("CC-BY-SA-4.0", false)]
    [InlineData("CC-BY-SA-2.5", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyLicensesThatAllowSellingAreAccepted(string? license, bool ok) =>
        Assert.Equal(ok, Sources.IsAllowed(license));

    [Fact]
    public void EveryConfiguredSourceIsAllowed() => Assert.All(Sources.All, Sources.Require);

    [Fact]
    public void UmbrellaNeedsAMemberAtTheSameTime()
    {
        BorderImporter.Raw R(string n, int a, int b, string[]? comps = null, string[]? of = null) => new(n, a, b, comps ?? [], of ?? []);
        var result = BorderImporter.FindUmbrellas([
            R("(Empire)", 100, 200, ["Duchy"]), R("(Empire)", 300, 400, ["Duchy"]), R("Duchy", 150, 250),
            R("(League)", 1, 9), R("City", 5, 6, of: ["(League)"])]);
        Assert.Equal([true, false, false, true, false], result);
    }

    [Fact]
    public void NeighborsGetDifferentColors()
    {
        var c = Palette.Assign(3, [new(0, 1, 9, 0, 0, 5, 5), new(1, 5, 20, 5, 0, 9, 5), new(2, 5, 20, 2, 5, 8, 9)]);
        Assert.Equal(3, c.Distinct().Count());
    }

    [Fact]
    public void LongTermNeighborsAreKeptApartEvenWithManyBriefOnes()
    {
        var areas = new List<Palette.Area> { new(0, 1, 1000, 0, 0, 9, 9), new(1, 1, 1000, 8, 0, 9, 9) };
        for (int i = 2; i < 80; i++) areas.Add(new(i, i * 10, i * 10 + 1, 1, 1, 8, 8));
        var c = Palette.Assign(80, areas);
        Assert.NotEqual(c[0], c[1]);
    }

    [Fact]
    public void RoundingKeepsRingsClosedAndValid()
    {
        using var doc = JsonDocument.Parse("""{"type":"Polygon","coordinates":[[[0,0],[1.23456,0],[1.23457,0.00001],[1,1],[0,0]]]}""");
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) GeoJson.WriteRounded(w, doc.RootElement);
        Assert.Equal("""{"type":"Polygon","coordinates":[[[0,0],[1.235,0],[1,1],[0,0]]]}""", Encoding.UTF8.GetString(ms.ToArray()));
    }

    [Theory]
    [InlineData("null", true)]
    [InlineData("""{"type":"MultiLineString","coordinates":[]}""", true)]
    [InlineData("""{"type":"Point","coordinates":[1,2]}""", false)]
    public void EmptyShapesAreRecognized(string json, bool empty)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(empty, GeoJson.IsEmpty(doc.RootElement));
    }

    [Fact]
    public void LabelLandsInTheLargestPart()
    {
        using var doc = JsonDocument.Parse("""{"type":"MultiPolygon","coordinates":[[[[0,0],[1,0],[1,1],[0,1],[0,0]]],[[[10,10],[20,10],[20,20],[10,20],[10,10]]]]}""");
        var p = GeoJson.LabelPoint(GeoJson.ToGeometry(doc.RootElement));
        Assert.InRange(p.X, 13, 17);
        Assert.InRange(p.Y, 13, 17);
    }

    [Fact]
    public void TileGridLatitudes()
    {
        Assert.Equal(0, ReliefTiler.Latitude(0.5), 6);
        Assert.Equal(85.0511, ReliefTiler.Latitude(0), 3);
        Assert.Equal(-85.0511, ReliefTiler.Latitude(1), 3);
    }

    [Theory]
    [InlineData(2024, 2024, Timeline.LastShown)] // still there in the source's last year
    [InlineData(2023, 2024, 2023)]
    [InlineData(2030, 2030, 2030)] // a newer source is never cut short
    public void OnlyStatesOfTheLastYearContinue(int to, int sourceLastYear, int expected) =>
        Assert.Equal(expected, Timeline.Continue(to, sourceLastYear));
}
