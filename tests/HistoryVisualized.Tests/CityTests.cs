using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class CityTests
{
    private const string Header = "city\tsynonyms\tiso\tcountry\ttransport\tlat\tlon\televation\tyear\tinhabitants\tsource\tnature";
    private const string FixHeader = "city,country,longitude,latitude,reason";

    private static string Row(string name, string synonyms, string lat, string lon, int year, string people, string nature = "") =>
        $"\"{name}\"\t\"{synonyms}\"\t1.0\t\"X\"\t\"\"\t\"{lat}\"\t\"{lon}\"\t1.0\t{year}.0\t{people}\t\"Bai -  -\"\t\"{nature}\"";

    private static City Record(string name, int from, int to, double lon, double lat, string wikidata = "", string record = "node/1") =>
        new(name, name, 1, from, to, lon, lat, wikidata, [CityTables.Fold(name)], "", "", record, "v", "CC0-1.0");

    private static CapitalClaim Claim(string city, int? from, int? to, double lon = 0, double lat = 0) => new("Q1", city, city, lon, lat, from, to);

    [Fact]
    public void ReadsFiguresAndLeavesOutEmptyOnes()
    {
        var city = Assert.Single(CityTables.ReadEuropeanCities(
            [Header, Row("Zürich", "Turicum, Zurich", "47,37", "8,54", 1500, "5.0", "imputed"), Row("Zürich", "Turicum, Zurich", "47,37", "8,54", 700, "0.0")], [FixHeader]));
        Assert.Equal((8.54, 47.37), (city.Lon, city.Lat));
        Assert.Contains("turicum", city.Names);
        Assert.Contains("zurich", city.Names);
        Assert.Equal(new Figure(1500, 5000, true, "buringh", "Bai"), Assert.Single(city.Figures));
    }

    [Fact]
    public void RepairsOrLeavesOutListedCities()
    {
        string[] rows = [Header, Row("Riga", "", "56,95", "21,1", 1500, "8.0"), Row("Copy", "", "50", "8", 1500, "8.0")];
        var city = Assert.Single(CityTables.ReadEuropeanCities(rows, [FixHeader, "Riga,X,24.11,56.95,typo", "Copy,X,,,copy"]));
        Assert.Equal((24.11, 56.95), (city.Lon, city.Lat));
    }

    [Fact]
    public void RefusesImpossibleCoordinatesAndUnusedCorrections()
    {
        string[] rows = [Header, Row("Sheffield", "", "53383", "-1467", 1800, "46.0")];
        Assert.Throws<InvalidDataException>(() => CityTables.ReadEuropeanCities(rows, [FixHeader]));
        Assert.Throws<InvalidDataException>(() => CityTables.ReadEuropeanCities(rows, [FixHeader, "Sheffield,X,-1.47,53.38,x", "Nowhere,X,1,1,x"]));
    }

    [Theory]
    [InlineData("-0026-01-01T00:00:00Z", false, -27)] // the export has a year 0
    [InlineData("1453-01-01T00:00:00Z", true, 1453)]
    [InlineData("1453-06-07T00:00:00Z", true, 1452)]
    [InlineData("1949-10-01T00:00:00Z", false, 1950)]
    [InlineData("http://www.wikidata.org/.well-known/genid/1", false, null)]
    public void ReadsWikidataYears(string date, bool isEnd, int? expected) => Assert.Equal(expected, Wikidata.Year(date, isEnd));

    [Fact]
    public void NewCapitalWinsTheYearOfTheMove()
    {
        var periods = CityTables.Periods([Claim("Edirne", 1365, 1453), Claim("Istanbul", 1453, 1922)], 1300, 2000).ToList();
        Assert.Equal([(1365, 1452), (1453, 1922)], periods.Select(p => (p.From, p.To)));
    }

    [Fact]
    public void UndatedCapitalFillsOnlyTheGaps()
    {
        var periods = CityTables.Periods([Claim("Paris", null, null), Claim("Vichy", 1940, 1944)], 1900, 2000).ToList();
        Assert.Equal([("Paris", 1900, 1939), ("Vichy", 1940, 1944), ("Paris", 1945, 2000)],
            periods.OrderBy(p => p.From).Select(p => (p.Claim.City, p.From, p.To)));
        Assert.All(periods, p => Assert.Equal(p.Claim.City == "Vichy", p.Dated));
    }

    [Fact]
    public void JoinsRecordsPopulationsAndCapitalsIntoOnePlace()
    {
        var tables = new CityTables([Record("Constantinople", 330, 1929, 28.95, 41.01, "Q16869"), Record("Istanbul", 1930, 2024, 28.98, 41.01, "Q406", "node/2")]);
        tables.AddEuropeanCities([new("Istanbul", ["istanbul", "constantinople"], 28.95, 41.02, [new(1500, 200000, false, "buringh", ""), new(2000, 8803000, false, "buringh", "")])]);
        var facts = new WikidataFacts("v", [new("Q12560", "Q16869", "Constantinople", 28.95, 41.01, 1453, 1922), new("Q12560", "Q9", "Far away", 60, 10, null, null)], [],
            new() { ["Q406"] = new() { [1990] = 6620241, [2020] = 15462452 } });
        tables.AddPopulations(facts.Populations);
        var square = new Envelope(25, 35, 35, 45);
        tables.AddCapitals([new("Ottoman Empire", "Q12560", 1300, 1922, 1e6, GeometryFactory.Default.ToGeometry(square), [], "Q12560")], facts);

        var place = Assert.Single(tables.Places); // the capital outside the border is not used
        Assert.Equal(2, place.Cities.Count);
        Assert.Equal([1500, 2000, 2020], place.Figures.Select(f => f.Year)); // Wikidata only continues Buringh's series
        Assert.Equal((1453, 1922, 1, true), Assert.Single(place.Capitals.Select(c => (c.From, c.To, c.Tier, c.Dated))));
    }

    [Theory]
    [InlineData("洛阳市", true)]
    [InlineData("Θεσσαλονίκη", true)]
    [InlineData("Đà Nẵng", false)]
    [InlineData("Łódź", false)]
    public void DetectsOtherScripts(string name, bool expected) => Assert.Equal(expected, CityTables.IsForeignScript(name));

    [Fact]
    public void PrefersTheNamedCityAmongNeighbors()
    {
        var tables = new CityTables([]);
        tables.AddEuropeanCities([new("Pest", ["pest"], 19.05, 47.5, [new(1500, 5000, false, "buringh", "")]), new("Buda", ["buda"], 19.03, 47.5, [new(1500, 8000, false, "buringh", "")])]);
        tables.AddCapitals([new("Hungary", "Q1", 1400, 1500, 2e5, GeometryFactory.Default.ToGeometry(new Envelope(16, 24, 45, 49)), [], "Q1")],
            new WikidataFacts("v", [new("Q1", "Q2", "Buda", 19.05, 47.5, null, null)], [], []));
        Assert.Equal("Buda", tables.Places.Single(p => p.Capitals.Count > 0).Name);
    }

    [Fact]
    public void MergesOnlyPeriodsThatFollowEachOther()
    {
        Capital Cap(int from, int to) => new(from, to, 1, "Rome", true, "wikidata", "Q2277");
        Assert.Equal([(-27, 100), (150, 200)], CityTables.Merge([Cap(1, 100), Cap(-27, -1), Cap(150, 200)]).Select(c => (c.From, c.To)));
    }

    [Fact]
    public void ThinningKeepsTheFirstAndLastFigure()
    {
        var years = CityImporter.Thin([.. new[] { 1990, 1991, 1996, 2000, 2001, 2003 }.Select(y => new Figure(y, y, false, "wikidata", ""))]).Select(f => f.Year);
        Assert.Equal([1990, 1996, 2003], years);
    }
}
