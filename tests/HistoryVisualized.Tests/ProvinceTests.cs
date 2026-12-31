using System.Text.Json;
using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class ProvinceTests
{
    private static Geometry Box(double west, double south, double east, double north) => TreatyZones.OnGrid(GeometryFactory.Default.ToGeometry(new Envelope(west, east, south, north)));
    private static Provinces.Province Province(Geometry g, int from = 1800, int to = 1900, params string[] inside) =>
        new("P", from, to, g, inside, "natural-earth", "", "Public-Domain", "", "", "", "", []);
    private static Provinces.Land Land(string name, int from, int to, Geometry g) => new(name, from, to, g);

    [Fact]
    public void OnlyTheBorderInsideTheCountryIsDrawn()
    {
        // The west half of a country: of its four sides, only the one in the middle is a border of a province.
        var shown = Assert.Single(Provinces.Fit(Province(Box(0, 0, 7, 10)), [Land("A", 1700, 2000, Box(0, 0, 14, 10))]));
        Assert.Equal(("A", 1800, 1900), (shown.Country, shown.From, shown.To));
        Assert.Equal(10, shown.Lines.Length, 0.05);
        Assert.All(shown.Lines.Coordinates, c => Assert.Equal(7, c.X, 0.01));
    }

    [Fact]
    public void ALandOfItsOwnIsNotAProvince()
    {
        var p = Province(Box(0, 0, 7, 10));
        var shown = Assert.Single(Provinces.Fit(p, [Land("P", 1700, 1849, Box(0, 0, 7, 10)), Land("A", 1700, 1849, Box(7, 0, 14, 10)), Land("A", 1850, 2000, Box(0, 0, 14, 10))]));
        Assert.Equal((1850, 1900), (shown.From, shown.To));
    }

    [Fact]
    public void ALandOfTheSameNameIsNotItsOwnProvince() =>
        Assert.Empty(Provinces.Fit(Province(Box(0, 0, 7, 10)), [Land("P", 1700, 2000, Box(0, 0, 11, 10))]));

    [Fact]
    public void HidesWhereItsCountryDoesNotHoldIt()
    {
        List<Provinces.Land> map = [Land("A", 1700, 1849, Box(0, 0, 14, 10)), Land("B", 1850, 2000, Box(0, 0, 14, 10))];
        Assert.Equal(["A", "B"], Provinces.Fit(Province(Box(0, 0, 7, 10)), map).Select(s => s.Country));
        Assert.Equal((1800, 1849), Assert.Single(Provinces.Fit(Province(Box(0, 0, 7, 10), 1800, 1900, "A"), map)) is var only ? (only.From, only.To) : default);
    }

    [Fact]
    public void AChangeFarAwayMakesNoNewRecord()
    {
        var shown = Provinces.Fit(Province(Box(0, 0, 7, 10)), [Land("A", 1700, 1849, Box(0, 0, 40, 10)), Land("A", 1850, 2000, Box(0, 0, 60, 10))]);
        Assert.Equal((1800, 1900), Assert.Single(shown) is var one ? (one.From, one.To) : default);
    }

    [Fact]
    public void AnIslandThatIsMostlySeaStillShows() =>
        Assert.Single(Provinces.Fit(Province(Box(0, 0, 4, 4)), [Land("A", 1700, 2000, TreatyZones.Union([Box(1, 1, 2, 2), Box(9, 0, 14, 10)]))]));

    [Fact]
    public void TheSameProvinceOfAnotherSourceIsDrawnOnce()
    {
        List<Provinces.Land> map = [Land("A", 1700, 2000, Box(0, 0, 14, 10))];
        var better = Province(Box(0, 0, 7.1, 10), 1850, 1900);
        Assert.Equal((1800, 1849), Assert.Single(Provinces.Fit(Province(Box(0, 0, 7, 10)), map, [better])) is var one ? (one.From, one.To) : default);
    }

    [Theory]
    [InlineData("P,1800,1900,ne:US-VA,,,Book,http://a.b")] // not https
    [InlineData("P,1800,1900,,,,Book,https://a.b")]
    [InlineData("P,1900,1800,ne:US-VA,,,Book,https://a.b")]
    [InlineData("P,0,1800,ne:US-VA,,,Book,https://a.b")]
    [InlineData("-P,1800,1900,,,,,")] // no reason why it is left out
    public void RefusesABadLine(string line) => Assert.Throws<InvalidDataException>(() => Provinces.Read(["head", line]));

    [Fact]
    public void AProvinceThatIsThereTwiceShowsOnce()
    {
        var once = Provinces.Once([Province(Box(0, 0, 7, 10), 1890, 1910), Province(Box(0, 0, 7, 10), 1800, 1900), Province(Box(0, 0, 7, 10), 1850, 1860), Province(Box(20, 0, 27, 10), 1850, 1860)]);
        Assert.Equal([(1800, 1900), (1850, 1860), (1901, 1910)], once.Select(p => (p.From, p.To)).Order());
    }

    [Fact]
    public void LeftOutYearsAreCutOut()
    {
        var gap = Provinces.Read(["head", "-P,1850,1860,,,wrong,,"]);
        Assert.Equal([(1800, 1849), (1861, 1900)], Provinces.Without(1800, 1900, gap));
        Assert.Equal([(1861, 1900)], Provinces.Without(1850, 1900, gap));
        Assert.Empty(Provinces.Without(1851, 1859, gap));
    }

    [Fact]
    public void TheListIsReadable() => Assert.NotEmpty(Provinces.Read(File.ReadLines(Repository.File("data", "provinces.csv"))));

    [MapTheory]
    [InlineData("Virginia", 1800, "United States of America"), InlineData("Kentucky", 1791, ""), InlineData("Kentucky", 1792, "United States of America")]
    [InlineData("West Virginia", 1862, ""), InlineData("West Virginia", 1870, "United States of America"), InlineData("Hawaii", 1961, "United States of America")]
    [InlineData("Ontario", 1870, "Canada"), InlineData("Nunavut", 1998, ""), InlineData("Nunavut", 1999, "Canada")]
    [InlineData("Gallia Narbonensis", -100, "Roman Republic"), InlineData("Sicilia", -100, "Roman Republic"), InlineData("Aegyptus", 100, "Roman Empire"), InlineData("Dacia", 150, "Roman Empire"), InlineData("Dacia", 300, "")]
    [InlineData("Neustria (Lombard)", 700, "Kingdom of the Lombards"), InlineData("Austria (Lombard)", 700, "Kingdom of the Lombards")]
    [InlineData("Jura", 1978, ""), InlineData("Jura", 1979, "Swiss Confederation"), InlineData("Bavaria", 1960, "Federal Republic of Germany"), InlineData("Saxony", 2000, "Federated Republic of Germany")]
    [InlineData("Saxe-Altenburg", 1880, "German Empire"), InlineData("Province of Hesse-Nassau", 1905, "German Empire"), InlineData("Province of Hesse-Nassau", 1911, "German Empire"), InlineData("Province of Hesse-Nassau", 1915, "German Empire")]
    public void FinishedLayerHasTheProvince(string name, int year, string country)
    {
        using var index = JsonDocument.Parse(File.ReadAllBytes(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "provinces", "index.json")));
        Assert.Equal(country, string.Join(" + ", index.RootElement.GetProperty("provinces").EnumerateArray()
            .Where(p => p.GetProperty("name").GetString() == name && p.GetProperty("from").GetInt32() <= year && year <= p.GetProperty("to").GetInt32()).Select(p => p.GetProperty("country").GetString())));
    }
}
