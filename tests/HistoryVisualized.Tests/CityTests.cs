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
        tables.AddListedCities([new("Istanbul", ["istanbul", "constantinople"], 28.95, 41.02, [new(1500, 200000, false, "buringh", ""), new(2000, 8803000, false, "buringh", "")])], "buringh");
        var facts = new WikidataFacts("v", [new("Q12560", "Q16869", "Constantinople", 28.95, 41.01, 1453, 1922), new("Q12560", "Q9", "Far away", 60, 10, null, null)], [],
            new() { ["Q406"] = new() { [1700] = 700000, [1950] = 90000000, [1990] = 6620241, [1995] = 7000000, [2020] = 15462452 } });
        tables.AddPopulations(facts.Populations);
        var square = new Envelope(25, 35, 35, 45);
        tables.AddCapitals([new("Ottoman Empire", "Q12560", 1300, 1922, 1e6, GeometryFactory.Default.ToGeometry(square), [], "Q12560")], facts);

        var place = Assert.Single(tables.Places); // the capital outside the border is not used
        Assert.Equal(2, place.Cities.Count);
        Assert.Equal([1500, 1990, 2000, 2020], place.Figures.Select(f => f.Year)); // Wikidata continues Buringh's series, and since 1800 fills it where it fits
        Assert.Equal((1453, 1922, 1, true), Assert.Single(place.Capitals.Select(c => (c.From, c.To, c.Tier, c.Dated))));
    }

    [Fact]
    public void ListedCapitalJoinsTheRecordsOfItsOldAndNewName()
    {
        var tables = new CityTables([Record("York", 1794, 1833, -79.37, 43.65, ""), Record("Toronto", 1834, 2026, -79.38, 43.65, "Q172", "node/2")]);
        var listed = CityTables.ReadCapitals(["header", "Upper Canada,York,Q172,-79.38,43.653,1796,1840,2,https://example.org,", "Province of Canada,Toronto,Q172,-79.38,43.653,1850,1851,1,https://example.org,"]);
        tables.AddCapitals([], new WikidataFacts("v", [], [], []), listed);
        tables.LinkSuccessors();
        var place = Assert.Single(tables.Places);
        Assert.Equal(["Toronto", "York"], place.Cities.Select(c => c.Name).Order());
        Assert.Equal([(1796, 1840, "Upper Canada"), (1850, 1851, "Province of Canada")], place.Capitals.Select(c => (c.From, c.To, c.State)));
        Assert.Throws<InvalidDataException>(() => CityTables.ReadCapitals(["header", "Upper Canada,York,Q172,-79.38,43.653,1840,1796,2,https://example.org,"]));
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
        tables.AddListedCities([new("Pest", ["pest"], 19.05, 47.5, [new(1500, 5000, false, "buringh", "")]), new("Buda", ["buda"], 19.03, 47.5, [new(1500, 8000, false, "buringh", "")])], "buringh");
        tables.AddCapitals([new("Hungary", "Q1", 1400, 1500, 2e5, GeometryFactory.Default.ToGeometry(new Envelope(16, 24, 45, 49)), [], "Q1")],
            new WikidataFacts("v", [new("Q1", "Q2", "Buda", 19.05, 47.5, null, null)], [], []));
        Assert.Equal("Buda", tables.Places.Single(p => p.Capitals.Count > 0).Name);
    }

    [Fact]
    public void TwinCitiesOnOneListStayApart()
    {
        var tables = new CityTables([]);
        tables.AddListedCities(CityTables.ReadList([ListHeader, "Kansas City,,-94.74,39.12,1900,51418,count,Census,", "Kansas City,,-94.62,39.1,1900,163752,count,Census,"], "us-census"), "us-census");
        Assert.Equal([51418, 163752], tables.Places.Select(p => Assert.Single(p.Figures).People));
    }

    private const string TableHeader = "city,aliases,longitude,latitude,1890,1900,1950";
    private static (string, string, bool) Cite(int year) => ($"Census of {year}", "", false);

    [Fact]
    public void TableReadsOneColumnPerYearAndTheEndOfATown()
    {
        var city = Assert.Single(CityTables.ReadTable([TableHeader, "Brooklyn,Breuckelen,-73.95,40.65,806343,0,"], "us-census", Cite));
        Assert.Equal([(1890, 806343L, false), (1900, 0L, true)], city.Figures.Select(f => (f.Year, f.People, f.IsEnd)));
        Assert.Contains("breuckelen", city.Names);
        Assert.Equal("Census of 1890", city.Figures[0].Upstream);
    }

    [Theory]
    [InlineData("Brooklyn,,-73.95,40.65,806343,0")] // a column short
    [InlineData("Brooklyn,,-73.95,40.65,many,0,")]
    [InlineData("Brooklyn,,-73.95,40.65,806343,0,900000")] // has figures after its end
    public void BrokenTableLinesStopTheImport(string line) =>
        Assert.Throws<InvalidDataException>(() => CityTables.ReadTable([TableHeader, line], "us-census", Cite));

    [Fact]
    public void ALaterListFillsOnlyYearsFarFromTheEarlierOnes()
    {
        var tables = new CityTables([]);
        tables.AddListedCities([new("Cairo", ["cairo"], 31.24, 30.04, [new(1897, 570062, false, "yearbooks", ""), new(1927, 1064567, false, "yearbooks", "")])], "yearbooks");
        tables.AddListedCities([new("Cairo", ["cairo"], 31.26, 30.05, [new(1300, 400000, true, "cited", ""), new(1900, 1, false, "cited", ""), new(1910, 700000, false, "cited", "")])], "cited");
        tables.AddListedCities([new("Cairo", ["cairo"], 31.24, 30.04, [new(1950, 2493514, true, "un-cities", "")])], "un-cities");
        tables.AddListedCities(CityTables.ReadWikidataCities(["header", "Q85,Cairo,31.24,30.04,1937:1312000;1996:6800000"]), "wikidata");
        tables.AddPopulations(new Dictionary<string, SortedDictionary<int, long>> { ["Q85"] = new() { [1937] = 1312000, [1996] = 6800000 } });
        // The city proper of 1996 would not fit the United Nations' urban area.
        Assert.Equal([1300, 1897, 1910, 1927, 1937, 1950], Assert.Single(tables.Places).Figures.Select(f => f.Year));
    }

    [Fact]
    public void WikidataAddsNothingAfterATownHasJoinedAnother()
    {
        var tables = new CityTables([Record("Brooklyn", 1834, 2026, -73.95, 40.65, "Q18419")]);
        tables.AddListedCities(CityTables.ReadTable([TableHeader, "Brooklyn,,-73.95,40.65,806343,0,"], "us-census", Cite), "us-census");
        tables.AddPopulations(new Dictionary<string, SortedDictionary<int, long>> { ["Q18419"] = new() { [1860] = 266661, [2020] = 2736074 } });
        Assert.Equal([1860, 1890, 1900], Assert.Single(tables.Places).Figures.Select(f => f.Year));
    }

    [Fact]
    public void WikidataDistrictBesideItsCityIsLeftOut()
    {
        var tables = new CityTables([]);
        tables.AddListedCities([new("Karachi", ["karachi"], 67.01, 24.86, [new(1950, 1055000, true, "un-cities", "")])], "un-cities");
        tables.AddListedCities(CityTables.ReadWikidataCities(["header", "Q1,Saddar Town,67.02,24.86,1998:616151", "Q2,Thatta,67.92,24.75,1998:220000"]), "wikidata");
        Assert.Equal(["Karachi", "Thatta"], tables.Places.Select(p => p.Name));
    }

    /// <summary>The committed lists must load, and hold no double entries that would draw a city twice.</summary>
    [Theory]
    [InlineData("us-census.csv", 5000)]
    [InlineData("canada-census.csv", 100)]
    [InlineData("un-cities.csv", 1000)]
    public void CommittedTablesAreSound(string file, int atLeast)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "data", "buringh-corrections.csv"))) root = Path.GetDirectoryName(root)!;
        var list = CityTables.ReadTable(File.ReadLines(Path.Combine(root, "data", "populations", file)), "x", Cite);
        Assert.InRange(list.Count, atLeast, 10000);
        Assert.All(list, c => Assert.True(Math.Abs(c.Lon) <= 180 && Math.Abs(c.Lat) <= 90 && c.Figures.Count > 0, c.Name));
        Assert.Equal(list.Count, list.Select(c => (c.Name, c.Lon, c.Lat)).Distinct().Count());
        if (file.EndsWith("census.csv")) Assert.All(list, c => Assert.True(c.Figures.Max(f => f.People) >= 5000, c.Name));
    }

    [Theory]
    [InlineData("Beijing", "北京", "Beijing (北京)")]
    [InlineData("Seoul", "서울", "Seoul (서울)")]
    [InlineData("Moscow", "Москва", "Moscow (Москва)")]
    [InlineData("Cairo", "القاهرة", "Cairo (القاهرة)")]
    [InlineData("Macau", "澳門 Macau", "Macau (澳門)")]
    [InlineData("Vienna", "Wien", null)] // the same letters need no second name on the map
    [InlineData("Ur", "𒌶", null)] // most computers have no font for cuneiform
    [InlineData("Paris", "", null)]
    public void LabelHasTheOriginalScriptInParentheses(string name, string original, string? expected) => Assert.Equal(expected, CityTables.LabelOf(name, original));

    [Fact]
    public void RomanNamesMustBeInRomanLetters()
    {
        var names = CityTables.ReadRomanNames(["header", "洛阳市,Luoyang,", "القلعة - Alcalà,Alcalà,القلعة"]);
        Assert.Equal(new RomanName("Luoyang", "洛阳市"), names["洛阳市"]);
        Assert.Equal(new RomanName("Alcalà", "القلعة"), names["القلعة - Alcalà"]);
        Assert.Throws<InvalidDataException>(() => CityTables.ReadRomanNames(["header", "洛阳市,洛阳,"]));
    }

    [Fact]
    public void NativeNameNeedsTheSameCity()
    {
        var find = CityTables.ReadNativeNames(["header", "Harkov,36.25,50,Харків,Kharkiv", "Belgorod,30.22,50.38,Білогородка,Bilogorodka", "Belgorod,36.6,50.6,Белгород,"]);
        var tables = new CityTables([]);
        tables.AddListedCities([.. new[] { ("Harkov", 36.25, 50.0), ("Belgorod", 36.6, 50.6), ("Belgorod", -80.0, 40.0) }
            .Select(c => new CityTables.ListedCity(c.Item1, [CityTables.Fold(c.Item1)], c.Item2, c.Item3, [new(1950, 50000, true, "cited", "")]))], "cited");
        Assert.Equal([("Харків", "Kharkiv"), ("Белгород", ""), ("", "")], tables.Places.Select(find));
    }

    /// <summary>No city may show only in a script that most readers cannot read.</summary>
    [Fact]
    public void CommittedNamesAreInRomanLetters()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "data", "buringh-corrections.csv"))) root = Path.GetDirectoryName(root)!;
        Assert.InRange(CityTables.ReadRomanNames(File.ReadLines(Path.Combine(root, "data", "roman-names.csv"))).Count, 400, 5000);
        Assert.All(File.ReadLines(Path.Combine(root, "data", "native-names.csv")).Skip(1).Select(CityTables.SplitCsv), c =>
        {
            Assert.Equal(5, c.Length);
            Assert.False(CityTables.IsForeignScript(c[4] == "" ? c[0] : c[4]), c[0]);
            Assert.True(c[3] != "" || c[4] != "", c[0]);
        });
    }

    [Fact]
    public void KyotoDoesNotGetThePopulationOfItsPrefecture()
    {
        var tables = new CityTables([Record("Kyoto", 1869, 1888, 135.76, 35.02, "Q120730")]);
        tables.AddPopulations(new Dictionary<string, SortedDictionary<int, long>> { ["Q120730"] = new() { [1885] = 846761 } });
        Assert.Empty(Assert.Single(tables.Places).Figures);
    }

    private const string ListHeader = "city,aliases,longitude,latitude,year,population,kind,citation,url";

    [Fact]
    public void ListReadsAliasesAndCitations()
    {
        var city = Assert.Single(CityTables.ReadList([ListHeader, "New York,Nieuw Amsterdam;New Orange,-74.006,40.713,1850,515547,count,\"Census of 1850, table 8\",https://x"], "us-census"));
        Assert.Contains("nieuwamsterdam", city.Names);
        Assert.Equal(new Figure(1850, 515547, false, "us-census", "Census of 1850, table 8", "https://x"), Assert.Single(city.Figures));
    }

    [Theory]
    [InlineData("A,,1,2,1850,5000,count,,")] // no citation
    [InlineData("A,,1,2,0,5000,count,Book,")] // there is no year 0
    [InlineData("A,,1,2,1850,5000,guess,Book,")]
    public void ListRefusesBadLines(string line) =>
        Assert.Throws<InvalidDataException>(() => CityTables.ReadList([ListHeader, line], "cited"));

    [Fact]
    public void LaterRecordsWithoutAnIdStayWithTheirCity()
    {
        var tables = new CityTables([Record("Nieuw Amsterdam", 1653, 1664, -74.01, 40.7, "Q60"), Record("New York", 1810, 2024, -74, 40.71, "", "node/2"),
            Record("Boston", 1630, 1849, -71.06, 42.36, "Q100", "node/3"), Record("Boston", 1850, 2024, -71.06, 42.36, "", "node/4")]);
        tables.AddListedCities(CityTables.ReadList([ListHeader, "New York,Nieuw Amsterdam,-73.94,40.66,1850,515547,count,Census,"], "us-census"), "us-census");
        tables.AddPopulations(new Dictionary<string, SortedDictionary<int, long>> { ["Q60"] = new() { [1850] = 696115, [2020] = 8804190 }, ["Q100"] = new() { [1850] = 136881 } });
        tables.LinkSuccessors();
        Assert.Equal(["New York", "Boston"], tables.Places.Select(p => p.Name));
        Assert.All(tables.Places, p => Assert.Equal(2, p.Cities.Count));
        Assert.Equal([515547, 8804190], tables.Places[0].Figures.Select(f => f.People)); // the census wins over Wikidata for 1850
        Assert.Equal((-74, 40.71), (tables.Places[0].Lon, tables.Places[0].Lat));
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
