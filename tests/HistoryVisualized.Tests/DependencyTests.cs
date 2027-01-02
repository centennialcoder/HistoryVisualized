using System.Text.Json;
using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace HistoryVisualized.Tests;

public class DependencyTests
{
    private const string Header = "land,overlord,class,from,to,note,citation,url", Source = "note,Book,https://example.org";

    private static Polygon Box(double west, double south, double east, double north) => (Polygon)GeometryFactory.Default.ToGeometry(new Envelope(west, east, south, north));
    private static TreatyBorders.Piece Piece(string name, int from, int to) => new(0, name, from, to, Box(0, 0, 1, 1), null, 0);

    [Fact]
    public void ALandIsCutWhereItsStatusChanges()
    {
        var list = Dependencies.Read([Header, $"Egypt,Turkey,vassal,1805,1832,{Source}", $"Egypt,Turkey,tributary,1833,1840,{Source}"]);
        var parts = Dependencies.Split([Piece("Egypt", 1800, 1850), Piece("Turkey", 1800, 1850)], list, _ => true);
        Assert.Equal([(1800, 1804, -1), (1805, 1832, 0), (1833, 1840, 1), (1841, 1850, -1), (1800, 1850, -1)], parts.Select(p => (p.Piece.From, p.Piece.To, p.Line)));
    }

    [Fact]
    public void AStatusCanCrossTheMissingYearZero()
    {
        var list = Dependencies.Read([Header, $"Judea,Rome,vassal,-37,-1,{Source}"]);
        Assert.Equal([(-37, -1, 0), (1, 5, -1)], Dependencies.Split([Piece("Judea", -37, 5)], list, _ => true).Select(p => (p.Piece.From, p.Piece.To, p.Line)));
    }

    [Theory]
    [InlineData("A,B,vassal,1,9,note,,https://example.org")]
    [InlineData("A,B,vassal,1,9,note,Book,")]
    [InlineData("A,B,friend,1,9,note,Book,https://example.org")]
    [InlineData("A,B,vassal,9,1,note,Book,https://example.org")]
    [InlineData("A,A,vassal,1,9,note,Book,https://example.org")]
    public void ABadLineStopsTheImport(string line) => Assert.Throws<InvalidDataException>(() => Dependencies.Read([Header, line]));

    [Fact]
    public void ALandHasOneOverlordAtATimeAndMustBeOnTheMap()
    {
        Assert.Throws<InvalidDataException>(() => Dependencies.Read([Header, $"A,B,vassal,1,9,{Source}", $"A,C,vassal,9,12,{Source}"]));
        Assert.Throws<InvalidDataException>(() => Dependencies.Split([Piece("A", 20, 30)], Dependencies.Read([Header, $"A,B,vassal,1,9,{Source}"]), _ => true));
    }

    [Fact]
    public void YearsWithoutAShapeAreReported() =>
        Assert.Equal(["1716-1720", "1731", "1741-1750"], Dependencies.Missing(Dependencies.Read([Header, $"A,B,vassal,1716,1750,{Source}"])[0], [(1732, 1740), (1721, 1730)]));

    [Fact]
    public void TheBandShapeEndsAtTheShore()
    {
        var sea = new STRtree<Polygon>();
        sea.Insert(new Envelope(1, 3, 0, 1), Box(1, 0, 3, 1));
        Assert.True(Dependencies.ToShore(Box(0, 0, 2, 1), sea).EqualsTopologically(Box(0, 0, 1, 1)));
    }

    [Fact]
    public void OnlyTheBorderWithTheNeighborIsShared()
    {
        var shared = Dependencies.Shared(Box(0, 0, 1, 1), Box(1.01, -5, 9, 5));
        Assert.InRange(shared.Length, 0.95, 1.1);
        Assert.Empty(Dependencies.Shared(Box(0, 0, 1, 1), Box(2, 0, 3, 1)).Coordinates);
    }

    [Fact]
    public void ACountryKeepsItsColorAndNameIsReplacedOnlyWhereListed()
    {
        var list = Countries.Read(["state,country,shown as,color", "Kingdom of France,France,,#2f55c4", "Habsburg Monarchy,Austria,Austria,"]);
        Assert.Equal(("France", "Kingdom of France"), (list.Of("Kingdom of France"), list.Shown("Kingdom of France")));
        Assert.Equal(("Austria", "Austria"), (list.Of("Habsburg Monarchy"), list.Shown("Habsburg Monarchy")));
        Assert.Equal("Ragusa", list.Of("Ragusa"));
        Assert.Throws<InvalidDataException>(() => Countries.Read(["", "A,X,,", "A,Y,,"]));
        Assert.Throws<InvalidDataException>(() => Countries.Read(["", "A,X,,#111111", "B,X,,#222222"]));
    }

    [Fact]
    public void AVassalsColorIsFarFromItsOverlordsAndNobodyElseChanges()
    {
        Palette.Area[] areas = [.. Enumerable.Range(0, 60).Select(i => new Palette.Area(i, 1, 100, i % 8, i / 8, i % 8 + 1, i / 8 + 1))];
        var given = new Dictionary<int, string> { [0] = "#c43c3c" };
        var plain = Palette.Assign(60, areas, given);
        var pairs = Enumerable.Range(1, 59).Select(i => (Land: i, Overlord: 0)).ToArray();
        var apart = Palette.Assign(60, areas, given, pairs);
        Assert.Equal("#c43c3c", apart[0]);
        Assert.All(apart.Skip(1), c => Assert.True(Distance(c, apart[0]) >= Palette.Apart));
        Assert.All(Enumerable.Range(1, 59).Where(i => Distance(plain[i], plain[0]) >= Palette.Apart), i => Assert.Equal(plain[i], apart[i]));
    }

    [Fact]
    public void ALateColorChangesNobodyElse()
    {
        Palette.Area[] areas = [.. Enumerable.Range(0, 60).Select(i => new Palette.Area(i, 1, 100, i % 8, i / 8, i % 8 + 1, i / 8 + 1))];
        var plain = Palette.Assign(60, areas);
        var late = Palette.Assign(60, areas, late: new Dictionary<int, string> { [7] = "#b030a8" });
        Assert.Equal("#b030a8", late[7]);
        Assert.Equal(plain.Where((_, i) => i != 7), late.Where((_, i) => i != 7));
        Assert.Equal("#b030a8", Countries.Read(["", "A,X,,+#b030a8"]).LateColors["X"]);
        Assert.Empty(Countries.Read(["", "A,X,,+#b030a8"]).Aside);
        var aside = Countries.Read(["", "A,X,,++#b030a8"]);
        Assert.Equal(("#b030a8", "X"), (aside.LateColors["X"], Assert.Single(aside.Aside)));
        var recolored = Countries.Read(["", "A,X,,=+#b030a8", "B,Y,,=++#b030a8", "C,Z,,+#b030a8"]);
        Assert.Equal(["A", "B"], recolored.OnlyRecolored);
        Assert.Equal(("#b030a8", "Y"), (recolored.LateColors["X"], Assert.Single(recolored.Aside)));
        Assert.Throws<InvalidDataException>(() => Countries.Read(["", "A,X,,#111111", "B,X,,+#222222"]));
    }

    /// <summary>Egypt was an Ottoman vassal and had Sudan as its colony.</summary>
    [Fact]
    public void AVassalsVassalIsFarFromBoth()
    {
        Palette.Area[] areas = [.. Enumerable.Range(0, 60).Select(i => new Palette.Area(i, 1, 100, i % 8, i / 8, i % 8 + 1, i / 8 + 1))];
        var pairs = Enumerable.Range(1, 59).Select(i => (Land: i, Overlord: i - 1)).Reverse().ToArray();
        var c = Palette.Assign(60, areas, new Dictionary<int, string> { [0] = "#c43c3c" }, pairs);
        Assert.All(pairs, p => Assert.True(Distance(c[p.Land], c[p.Overlord]) >= Palette.Apart));
    }

    internal static double Distance(string a, string b) =>
        Math.Sqrt(new[] { 1, 3, 5 }.Sum(i => Math.Pow(Convert.ToInt32(a.Substring(i, 2), 16) - Convert.ToInt32(b.Substring(i, 2), 16), 2)));

    private static JsonElement Index(string source) =>
        JsonDocument.Parse(File.ReadAllBytes(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", source, "index.json"))).RootElement;

    [MapFact]
    public void EachCountryHasOneColor()
    {
        var list = Countries.Read(File.ReadLines(Repository.File("data", "countries.csv")));
        // A land held by another country for a time has that country's color then, such as Normandy under the English kings.
        var held = list.States.Where(s => list.Of(s) != list.Of(list.Shown(s))).Select(list.Shown).ToHashSet();
        var colors = Index("borders").GetProperty("borders").EnumerateArray()
            .Select(b => (Name: b.GetProperty("name").GetString()!, Color: b.GetProperty("color").GetString()!))
            .Where(b => !held.Contains(b.Name)).Where(b => list.Of(b.Name) != b.Name || list.States.Contains(b.Name)).GroupBy(b => list.Of(b.Name));
        Assert.All(colors, c => Assert.Single(c.Select(b => b.Color).Distinct()));
    }

    [MapFact]
    public void EveryLandUnderAnOverlordHasAReadableBandAndAShoreShape()
    {
        var index = Index("borders");
        var lines = index.GetProperty("dependencies").EnumerateArray().ToList();
        var lands = index.GetProperty("borders").EnumerateArray().Where(b => b.TryGetProperty("dependency", out _)).ToList();
        Assert.Equal(lines.Count, lands.Select(b => b.GetProperty("dependency").GetInt32()).Distinct().Count());
        // Many lands share a chunk, so each one is read only once.
        Assert.All(lands.GroupBy(b => b.GetProperty("chunk").GetInt32()), group =>
        {
            using var chunk = JsonDocument.Parse(File.ReadAllBytes(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders", $"{group.Key}.json")));
            Assert.All(group, b =>
            {
                var line = lines[b.GetProperty("dependency").GetInt32()];
                Assert.True(Distance(b.GetProperty("color").GetString()!, line.GetProperty("color").GetString()!) >= Palette.Apart, b.GetProperty("name").GetString());
                string shore = $"{b.GetProperty("id").GetInt32()}-shore";
                // A member of the Holy Roman Empire has no band after 1648.
                if (Dependencies.HasBand(line.GetProperty("class").GetString()!)) Assert.True(chunk.RootElement.GetProperty(shore).GetProperty("coordinates").GetArrayLength() > 0);
                else Assert.False(chunk.RootElement.TryGetProperty(shore, out _));
            });
        });
    }

    /// <summary>Church lands in the Empire are pink, as in most atlases, and nobody else there is.</summary>
    [MapTheory]
    [InlineData(1400, "Prince-Bishopric of Metz"), InlineData(1670, "Prince-Bishopric of Osnabrück"), InlineData(1789, "Princely Provostry of Ellwangen")]
    public void ChurchLandsInTheEmpireShareOneColor(int year, string alsoChurch)
    {
        const string Pink = "#f4a6c0";
        var index = Index("borders").GetProperty("borders").EnumerateArray()
            .Where(b => !b.GetProperty("umbrella").GetBoolean() && b.GetProperty("from").GetInt32() <= year && year <= b.GetProperty("to").GetInt32())
            .Select(b => (Name: b.GetProperty("name").GetString()!, Color: b.GetProperty("color").GetString()!)).Distinct().ToList();
        string[] church = ["Electorate of Mainz", "Electorate of Cologne", "Electorate of Trier", "Prince-Archbishopric of Salzburg", "Prince-Bishopric of Münster", alsoChurch];
        Assert.All(church, c => Assert.Equal((c, Pink), Assert.Single(index, s => s.Name == c)));
        Assert.All(index.Where(s => s.Color == Pink), s => Assert.Matches("ishopric|Abbey|Provostry|^Electorate of (Mainz|Cologne|Trier)$", s.Name));
    }

    /// <summary>England's lands in France are red with a French band. Other fiefs have their own color.</summary>
    [MapFact]
    public void EnglishLandsInFranceAreRed()
    {
        var index = Index("borders");
        string Color(string name, int year) => index.GetProperty("borders").EnumerateArray().First(b => b.GetProperty("name").GetString() == name && !b.GetProperty("umbrella").GetBoolean()
            && b.GetProperty("from").GetInt32() <= year && year <= b.GetProperty("to").GetInt32()).GetProperty("color").GetString()!;
        Assert.Equal(Color("Kingdom of England", 1400), Color("Duchy of Aquitaine", 1400));
        Assert.Equal(Color("Kingdom of England", 1180), Color("Duchy of Normandy", 1180));
        Assert.NotEqual(Color("Kingdom of England", 1400), Color("Duchy of Normandy", 1050));
        var fief = index.GetProperty("dependencies").EnumerateArray().First(d => d.GetProperty("class").GetString() == "fief");
        Assert.Equal(Color("Kingdom of France", 1400), fief.GetProperty("color").GetString());
    }

    [MapFact]
    public void EveryChunkIsFromTheSameImportAsItsIndex()
    {
        string? stamp = Index("borders").GetProperty("import").GetString();
        foreach (string file in Directory.GetFiles(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders"), "*.json").Where(f => char.IsDigit(Path.GetFileName(f)[0])))
        {
            using var chunk = JsonDocument.Parse(File.ReadAllBytes(file));
            Assert.Equal(stamp, chunk.RootElement.GetProperty("import").GetString());
        }
    }

    /// <summary>Its shape in the source is not quite where the town is, so it is looked up by name.</summary>
    [MapTheory]
    [InlineData(1700, "protectorate", "Kingdom of France")]
    [InlineData(1830, "protectorate", "Kingdom of Sardinia")]
    [InlineData(1900, "", "")]
    [InlineData(1930, "tributary", "French Third Republic")]
    [InlineData(1941, "tributary", "Vichy France")]
    [InlineData(2026, "tributary", "French Fifth Republic")]
    public void MonacoIsUnderItsProtector(int year, string kind, string overlord)
    {
        var lines = Index("borders").GetProperty("dependencies").EnumerateArray().ToList();
        var b = Assert.Single(Index("borders").GetProperty("borders").EnumerateArray(), b => b.GetProperty("name").GetString() == "Principality of Monaco" && b.GetProperty("from").GetInt32() <= year && year <= b.GetProperty("to").GetInt32());
        var line = b.TryGetProperty("dependency", out var d) ? lines[d.GetInt32()] : (JsonElement?)null;
        Assert.Equal((kind, overlord), (line?.GetProperty("class").GetString() ?? "", line?.GetProperty("overlord").GetString() ?? ""));
    }

    [MapTheory]
    [InlineData("Duchy of Mecklenburg", "Brandenburg-Prussia")]
    [InlineData("New Hampshire", "Massachusetts Bay")]
    [InlineData("Georgia", "South Carolina")]
    [InlineData("British Cameroons", "Nigeria")]
    [InlineData("Duchy of Brunswick", "Kingdom of Prussia")]
    [InlineData("Middle Francia", "Duchy of Croatia")]
    [InlineData("Kingdom of Majorca", "Kingdom of France")]
    [InlineData("Comtat Venaissin", "Kingdom of France")]
    [InlineData("Kingdom of Italy", "Papal States")]
    public void NeighborsHaveDifferentColors(string land, string neighbor)
    {
        string Color(string name) => Index("borders").GetProperty("borders").EnumerateArray().First(b => b.GetProperty("name").GetString() == name).GetProperty("color").GetString()!;
        Assert.NotEqual(Color(land), Color(neighbor));
    }

    /// <summary>Otto became emperor in 962.</summary>
    [MapFact]
    public void ThereIsNoHolyRomanEmpireBefore962() =>
        Assert.DoesNotContain(Index("borders").GetProperty("borders").EnumerateArray(), b => b.GetProperty("name").GetString() == "Holy Roman Empire" && b.GetProperty("from").GetInt32() < 962);

    [MapFact]
    public void TheCommonwealthIsNotDrawnAsAState()
    {
        var britain = Index("borders").GetProperty("borders").EnumerateArray().Where(b => b.GetProperty("to").GetInt32() == 2026 && b.GetProperty("name").GetString() is "United Kingdom" or "Commonwealth of Nations").ToList();
        Assert.All(britain, b => Assert.Equal(("United Kingdom", "#c43c3c"), (b.GetProperty("name").GetString(), b.GetProperty("color").GetString())));
        Assert.Equal(2, britain.Count);
    }

    /// <summary>Who is drawn at a place, and under whom.</summary>
    [MapTheory]
    [InlineData(26, 44.5, 1420, "Principality of Wallachia", "tributary", "Ottoman Empire")]
    [InlineData(26, 44.5, 1773, "Principality of Wallachia", "occupied", "Russian Empire")]
    [InlineData(26, 44.5, 1830, "Principality of Wallachia", "occupied", "Russian Empire")]
    [InlineData(26, 44.5, 1856, "Principality of Wallachia", "occupied", "Austrian Empire")]
    [InlineData(27.3, 47.1, 1813, "Principality of Moldavia", "vassal", "Ottoman Empire")]
    [InlineData(34, 45, 1600, "Crimean Khanate", "tributary", "Ottoman Empire")]
    [InlineData(34, 45, 1750, "Crimean Khanate", "vassal", "Ottoman Empire")]
    [InlineData(34, 45, 1778, "Crimean Khanate", "", "")]
    [InlineData(23.6, 46.8, 1650, "Principality of Transylvania", "vassal", "Ottoman Empire")]
    [InlineData(9.8, 36.4, 1800, "Beylik of Tunis", "tributary", "Ottoman Empire")]
    [InlineData(9.8, 36.4, 1883, "Beylik of Tunis", "protectorate", "French Third Republic")]
    [InlineData(13.2, 32.5, 1800, "Karamanli Dynasty", "tributary", "Ottoman Empire")]
    [InlineData(13.2, 32.5, 1835, "Ottoman Tripolitania", "", "")]
    [InlineData(31.2, 28.5, 1850, "Muhammad Ali Dynasty", "tributary", "Ottoman Empire")]
    [InlineData(32.5, 15.5, 1850, "Turco-Egyptian Sudan", "colony", "Muhammad Ali Dynasty")]
    [InlineData(39.8, 21.4, 1838, "Muhammad Ali Dynasty", "tributary", "Ottoman Empire")]
    [InlineData(31.2, 28.5, 1900, "Khedivate of Egypt", "vassal", "British Empire")]
    [InlineData(31.2, 28.5, 1918, "Sultanate of Egypt", "protectorate", "British Empire")]
    [InlineData(32.5, 15.5, 1887, "Mahdist State", "", "")]
    [InlineData(24.8, 42.1, 1882, "Eastern Rumelia", "vassal", "Ottoman Empire")]
    [InlineData(23.4, 42.6, 1882, "Principality of Bulgaria", "tributary", "Ottoman Empire")]
    [InlineData(26.8, 37.75, 1900, "Principality of Samos", "vassal", "Ottoman Empire")]
    [InlineData(19.04, 47.45, 1535, "Eastern Hungarian Kingdom", "vassal", "Ottoman Empire")]
    [InlineData(19.04, 47.45, 1555, "Ottoman Empire", "", "")]
    [InlineData(17.3, 48.3, 1535, "Kingdom of Hungary", "vassal", "Austria")]
    [InlineData(17.3, 48.3, 1778, "Kingdom of Hungary", "vassal", "Austria")]
    [InlineData(19.04, 47.45, 1720, "Kingdom of Hungary", "vassal", "Austria")]
    [InlineData(21.26, 48.72, 1555, "Kingdom of Hungary", "vassal", "Austria")]
    [InlineData(16.2, 48.3, 1530, "Austria", "member", "Holy Roman Empire")]
    [InlineData(14.4, 50, 1540, "Kingdom of Bohemia", "member", "Holy Roman Empire")]
    [InlineData(4.5, 51.0, 1540, "Burgundian Circle", "member", "Holy Roman Empire")]
    [InlineData(16.0, 45.85, 1600, "Kingdom of Croatia", "vassal", "Austria")]
    [InlineData(16.0, 45.85, 1820, "Kingdom of Croatia", "vassal", "Austrian Empire")]
    [InlineData(17.7, 45.35, 1780, "Kingdom of Slavonia", "vassal", "Austria")]
    [InlineData(23.6, 46.7, 1720, "Principality of Transylvania", "vassal", "Austria")]
    [InlineData(23.6, 46.7, 1855, "Principality of Transylvania", "vassal", "Austrian Empire")]
    [InlineData(21.23, 45.75, 1720, "Austria", "", "")]
    [InlineData(20.9, 44.1, 1720, "Austria", "", "")]
    [InlineData(21.0, 43.7, 1720, "Ottoman Empire", "", "")]
    [InlineData(20.9, 44.1, 1740, "Ottoman Empire", "", "")]
    [InlineData(19.04, 47.45, 1849, "Hungarian Nationalists", "", "")]
    [InlineData(19.04, 47.45, 1850, "Kingdom of Hungary", "vassal", "Austrian Empire")]
    [InlineData(1.0, 49.4, 1060, "Duchy of Normandy", "fief", "Kingdom of France")]
    [InlineData(1.0, 49.4, 1080, "Duchy of Normandy", "fief", "Kingdom of France")]
    [InlineData(1.0, 49.4, 1170, "Duchy of Normandy", "fief", "Kingdom of France")]
    [InlineData(1.08, 49.88, 1170, "Duchy of Normandy", "fief", "Kingdom of France")]
    [InlineData(1.0, 49.4, 1204, "Kingdom of France", "", "")]
    [InlineData(1.0, 49.4, 1420, "Kingdom of France", "occupied", "Kingdom of England")]
    [InlineData(2.1, 48.8, 1430, "Kingdom of France", "occupied", "Kingdom of England")]
    [InlineData(2.1, 48.8, 1437, "Kingdom of France", "", "")]
    [InlineData(-0.5, 47.4, 1170, "County of Anjou", "fief", "Kingdom of France")]
    [InlineData(-0.5, 44.8, 1100, "Duchy of Aquitaine", "fief", "Kingdom of France")]
    [InlineData(-0.5, 44.8, 1250, "Duchy of Aquitaine", "fief", "Kingdom of France")]
    [InlineData(-0.5, 44.8, 1350, "Duchy of Aquitaine", "fief", "Kingdom of France")]
    [InlineData(-0.5, 44.8, 1365, "Duchy of Aquitaine", "", "")]
    [InlineData(-0.5, 44.8, 1400, "Duchy of Aquitaine", "fief", "Kingdom of France")]
    [InlineData(-0.5, 44.8, 1455, "Kingdom of France", "", "")]
    [InlineData(-2.8, 47.9, 1100, "Duchy of Brittany", "fief", "Kingdom of France")]
    [InlineData(-2.8, 47.9, 1190, "Duchy of Brittany", "vassal", "Kingdom of England")]
    [InlineData(-2.8, 47.9, 1435, "Duchy of Brittany", "fief", "Kingdom of France")]
    [InlineData(-4.2, 48.3, 1350, "Duchy of Brittany", "fief", "Kingdom of France")]
    [InlineData(1.4, 43.6, 1100, "County of Toulouse", "fief", "Kingdom of France")]
    [InlineData(4.9, 47.3, 1100, "Duchy of Burgundy", "fief", "Kingdom of France")]
    [InlineData(4.9, 47.3, 1400, "Duchy of Burgundy", "fief", "Kingdom of France")]
    [InlineData(4.9, 47.3, 1450, "Duchy of Burgundy", "", "")]
    [InlineData(6.1, 47.2, 1400, "Burgundian State", "member", "Holy Roman Empire")]
    [InlineData(2.7, 50.3, 1350, "County of Artois", "fief", "Kingdom of France")]
    [InlineData(3.6, 51.0, 1300, "County of Flanders", "fief", "Kingdom of France")]
    [InlineData(3.6, 51.0, 1500, "County of Flanders", "fief", "Kingdom of France")]
    [InlineData(3.6, 51.0, 1525, "County of Flanders", "fief", "Kingdom of France")]
    [InlineData(3.6, 51.0, 1535, "Burgundian Circle", "member", "Holy Roman Empire")]
    [InlineData(1.95, 50.9, 1400, "Kingdom of England", "", "")]
    [InlineData(1.95, 50.9, 1560, "Kingdom of France", "", "")]
    [InlineData(-0.6, 51.7, 1180, "Kingdom of England", "", "")]
    [InlineData(5.2, 52.2, 1798, "Batavian Republic", "vassal", "French Directory")]
    [InlineData(5.2, 52.2, 1808, "Kingdom of Holland", "vassal", "First French Empire")]
    [InlineData(5.2, 52.2, 1812, "First French Empire", "", "")]
    [InlineData(7.6, 46.9, 1798, "Helvetic Republic", "vassal", "French Directory")]
    [InlineData(7.6, 46.9, 1808, "Swiss Confederation", "vassal", "First French Empire")]
    [InlineData(7.6, 46.9, 1814, "Swiss Confederation", "", "")]
    [InlineData(9.4, 45.4, 1798, "Cisalpine Republic", "vassal", "French Directory")]
    [InlineData(9.4, 45.4, 1799, "Cisalpine Republic", "occupied", "Austria")]
    [InlineData(9.4, 45.4, 1801, "Cisalpine Republic", "vassal", "French Consulate")]
    [InlineData(9.4, 45.4, 1808, "Kingdom of Italy (Napoleonic)", "vassal", "First French Empire")]
    [InlineData(11.9, 45.4, 1808, "Kingdom of Italy (Napoleonic)", "vassal", "First French Empire")]
    [InlineData(12.7, 42.1, 1798, "Revolutionary Roman Republic", "vassal", "French Directory")]
    [InlineData(11.3, 43.5, 1807, "Kingdom of Etruria", "vassal", "First French Empire")]
    [InlineData(15, 41, 1810, "Kingdom of Naples (Napoleonic)", "vassal", "First French Empire")]
    [InlineData(15, 41, 1814, "Kingdom of Naples (Napoleonic)", "", "")]
    [InlineData(13.6, 37.8, 1810, "Kingdom of Sicily", "", "")]
    [InlineData(-3.8, 40.4, 1808, "Kingdom of Spain", "", "")]
    [InlineData(-3.8, 40.4, 1810, "Spain under Joseph Bonaparte", "vassal", "First French Empire")]
    [InlineData(-5.8, 37.4, 1811, "Spain under Joseph Bonaparte", "vassal", "First French Empire")]
    [InlineData(-9, 39, 1808, "Kingdom of Portugal", "occupied", "First French Empire")]
    [InlineData(-9, 39, 1811, "Kingdom of Portugal", "", "")]
    [InlineData(21, 52.1, 1807, "Duchy of Warsaw", "vassal", "First French Empire")]
    [InlineData(21, 52.1, 1808, "Duchy of Warsaw", "vassal", "First French Empire")]
    [InlineData(21, 52.1, 1813, "Duchy of Warsaw", "occupied", "Russian Empire")]
    [InlineData(20.2, 50.2, 1810, "Duchy of Warsaw", "vassal", "First French Empire")]
    [InlineData(13.4, 52.4, 1808, "Kingdom of Prussia", "occupied", "First French Empire")]
    [InlineData(13.4, 52.4, 1810, "Kingdom of Prussia", "", "")]
    [InlineData(9.4, 51.2, 1808, "Kingdom of Westphalia", "vassal", "First French Empire")]
    [InlineData(7.0, 51.2, 1808, "Grand Duchy of Berg", "vassal", "First French Empire")]
    [InlineData(11.5, 48.5, 1806, "Kingdom of Bavaria", "", "")]
    [InlineData(11.5, 48.5, 1810, "Kingdom of Bavaria", "tributary", "First French Empire")]
    [InlineData(12.49, 41.893, -740, "Roman Kingdom", "", "")]
    [InlineData(12.49, 41.893, -600, "Roman Kingdom", "", "")]
    [InlineData(12.29, 41.77, -600, "Roman Kingdom", "", "")]
    [InlineData(12.35, 42.03, -600, "Etruscans", "", "")]
    [InlineData(12.1, 42.0, -600, "Etruscans", "", "")]
    [InlineData(12.49, 41.893, -450, "Roman Republic", "", "")]
    [InlineData(12.35, 42.03, -450, "Etruscans", "", "")]
    [InlineData(12.35, 42.03, -390, "Roman Republic", "", "")]
    [InlineData(12.71, 41.8, -375, "Roman Republic", "", "")]
    [InlineData(12.24, 42.24, -375, "Etruscans", "", "")]
    [InlineData(12.24, 42.24, -345, "Roman Republic", "", "")]
    [InlineData(1.44, 43.6, -121, "Roman Republic", "", "")]
    [InlineData(4.36, 43.84, -100, "Roman Republic", "", "")]
    [InlineData(4.81, 43.95, -51, "Roman Republic", "", "")]
    [InlineData(12.8, 41.96, -337, "Roman Republic", "", "")]
    [InlineData(6.6, 36.3, -60, "Kingdom of Numidia", "vassal", "Roman Republic")]
    [InlineData(35.6, 38.7, -80, "Kingdom of Cappadocia", "vassal", "Roman Republic")]
    [InlineData(35.6, 38.7, 10, "Kingdom of Cappadocia", "vassal", "Roman Empire")]
    [InlineData(35.6, 38.7, 18, "Roman Empire", "", "")]
    [InlineData(32.8, 39.8, -40, "Galatia", "vassal", "Roman Republic")]
    [InlineData(32.8, 39.8, -20, "Roman Empire", "", "")]
    [InlineData(35.9, 40.6, -60, "Kingdom of Pontus", "vassal", "Roman Republic")]
    [InlineData(35.9, 40.6, 50, "Kingdom of Pontus", "vassal", "Roman Empire")]
    [InlineData(35.9, 40.6, 63, "Roman Empire", "", "")]
    [InlineData(38.6, 38.2, 20, "Roman Empire", "", "")]
    [InlineData(38.6, 38.2, 50, "Kingdom of Commagene", "vassal", "Roman Empire")]
    [InlineData(35.2, 31.8, -70, "Judea", "", "")]
    [InlineData(35.2, 31.8, -60, "Judea", "vassal", "Roman Republic")]
    [InlineData(35.2, 31.8, -39, "Judea", "vassal", "Parthian Empire")]
    [InlineData(35.2, 31.8, -10, "Judea", "vassal", "Roman Empire")]
    [InlineData(35.4, 32.8, -10, "Judea", "vassal", "Roman Empire")]
    [InlineData(35.2, 31.8, 20, "Roman Empire", "", "")]
    [InlineData(35.4, 32.8, 20, "Herodian tetrarchy", "vassal", "Roman Empire")]
    [InlineData(35.2, 31.8, -34, "Judea", "vassal", "Roman Republic")]
    [InlineData(34.9, 32.5, -34, "Roman Republic", "", "")]
    [InlineData(34.95, 32.5, -10, "Judea", "vassal", "Roman Empire")]
    [InlineData(36.4, 32.8, -10, "Judea", "vassal", "Roman Empire")]
    [InlineData(35.7, 31.7, 20, "Herodian tetrarchy", "vassal", "Roman Empire")]
    [InlineData(35.2, 31.8, 42, "Judea", "vassal", "Roman Empire")]
    [InlineData(36.2, 32.8, 70, "Kingdom of Agrippa II", "vassal", "Roman Empire")]
    [InlineData(35.5, 30.3, -10, "Nabataeans", "tributary", "Roman Empire")]
    [InlineData(35.5, 30.3, 110, "Roman Empire", "", "")]
    [InlineData(24.9, 42.2, -60, "Thracian Kingdom", "", "")]
    [InlineData(24.9, 42.2, -10, "Thracian Kingdom", "vassal", "Roman Empire")]
    [InlineData(24.9, 42.2, 48, "Roman Empire", "", "")]
    [InlineData(2.2, 36.4, -30, "Mauretania", "occupied", "Roman Empire")]
    [InlineData(2.2, 36.4, -10, "Mauretania", "vassal", "Roman Empire")]
    [InlineData(2.2, 36.4, 50, "Roman Empire", "", "")]
    [InlineData(36, 45.3, 30, "Cimmerian Bosporus", "vassal", "Roman Empire")]
    [InlineData(36, 45.3, 65, "Roman Empire", "", "")]
    [InlineData(36, 45.3, 200, "Cimmerian Bosporus", "vassal", "Roman Empire")]
    [InlineData(30.6, 30.9, -60, "Ptolemaic Kingdom", "", "")]
    [InlineData(30.6, 30.9, -40, "Ptolemaic Kingdom", "tributary", "Roman Republic")]
    [InlineData(30.6, 30.9, -29, "Roman Empire", "", "")]
    [InlineData(33.2, 35, -31, "Ptolemaic Kingdom", "tributary", "Roman Empire")]
    [InlineData(35, 37, -31, "Roman Empire", "", "")]
    [InlineData(44.5, 40, -10, "Kingdom of Armenia", "tributary", "Roman Empire")]
    [InlineData(44.5, 40, 40, "Kingdom of Armenia", "", "")]
    [InlineData(44.5, 40, 65, "Kingdom of Armenia", "tributary", "Roman Empire")]
    [InlineData(44.5, 40, 115, "Roman Empire", "", "")]
    [InlineData(44.5, 41.9, 100, "Caucasian Iberia", "tributary", "Roman Empire")]
    [InlineData(42.3, 42.2, 100, "Lazica", "tributary", "Roman Empire")]
    [InlineData(38.9, 37.2, 50, "Kingdom of Osroene", "", "")]
    [InlineData(38.9, 37.2, 200, "Kingdom of Osroene", "vassal", "Roman Empire")]
    [InlineData(1, 52.6, 55, "Iceni", "vassal", "Roman Empire")]
    [InlineData(1, 52.6, 65, "Roman Empire", "", "")]
    [InlineData(9.9, 49.8, 1810, "Grand Duchy of Würzburg", "vassal", "First French Empire")]
    [InlineData(12.24, 51.83, 1810, "Duchy of Anhalt-Dessau", "vassal", "First French Empire")]
    [InlineData(9.8, 52.5, 1806, "Electorate of Hanover", "occupied", "Kingdom of Prussia")]
    [InlineData(9.8, 52.5, 1807, "Electorate of Hanover", "occupied", "First French Empire")]
    [InlineData(9.5, 51.31, 1807, "Kingdom of Westphalia", "vassal", "First French Empire")]
    [InlineData(8.92, 50.15, 1807, "Principality of Hanau", "occupied", "First French Empire")]
    [InlineData(9.68, 50.55, 1807, "Principality of Fulda", "occupied", "First French Empire")]
    [InlineData(11.03, 50.98, 1807, "Principality of Erfurt", "occupied", "First French Empire")]
    [InlineData(18.6, 54.35, 1807, "Free City of Danzig", "vassal", "First French Empire")]
    [InlineData(11.58, 49.95, 1807, "Principality of Bayreuth", "occupied", "First French Empire")]
    [InlineData(9.99, 53.55, 1809, "Free City of Hamburg", "occupied", "First French Empire")]
    [InlineData(8.81, 53.08, 1810, "Free City of Bremen", "occupied", "First French Empire")]
    [InlineData(10.69, 53.87, 1808, "Free City of Lübeck", "occupied", "First French Empire")]
    [InlineData(13.4, 52.52, 1807, "Kingdom of Prussia", "occupied", "First French Empire")]
    [InlineData(7.63, 51.96, 1807, "Grand Duchy of Berg", "vassal", "First French Empire")]
    [InlineData(17.03, 51.11, 1807, "Kingdom of Prussia", "occupied", "First French Empire")]
    [InlineData(12.24, 51.83, 1807, "Duchy of Anhalt-Dessau", "vassal", "First French Empire")]
    [InlineData(7.45, 46.95, 1200, "House of Zähringen", "member", "Holy Roman Empire")]
    [InlineData(7.63, 51.96, 1430, "Prince-Bishopric of Münster", "member", "Holy Roman Empire")]
    [InlineData(9.8, 52.5, 1808, "Electorate of Hanover", "occupied", "First French Empire")]
    [InlineData(11.41, 53.63, 1813, "Mecklenburg-Schwerin", "", "")]
    [InlineData(9.8, 52.5, 1804, "Electorate of Hanover", "occupied", "French Consulate")]
    [InlineData(25.3, 54.7, 1812, "Russian Empire", "", "")]
    [InlineData(36.3, 33.4, 1919, "Kingdom of Hejaz", "", "")]
    [InlineData(36.3, 33.4, 1920, "Arab Kingdom of Syria", "", "")]
    [InlineData(35.9, 31.9, 1920, "Arab Kingdom of Syria", "", "")]
    [InlineData(36.3, 33.4, 1930, "Syria", "mandate", "French Third Republic")]
    [InlineData(36.3, 33.4, 1941, "Syria", "mandate", "Vichy France")]
    [InlineData(35.85, 33, 1941, "Syria", "mandate", "Vichy France")]
    [InlineData(36.3, 33.4, 1946, "Second Syrian Republic", "", "")]
    [InlineData(35.7, 33.9, 1930, "Lebanon", "mandate", "French Third Republic")]
    [InlineData(35.7, 33.9, 1944, "Lebanon", "", "")]
    [InlineData(36.3, 36.6, 1930, "Syria", "mandate", "French Third Republic")]
    [InlineData(44.4, 33.2, 1921, "Mandatory Iraq", "mandate", "British Empire")]
    [InlineData(44.4, 33.2, 1930, "Kingdom of Iraq", "mandate", "British Empire")]
    [InlineData(43.1, 36.2, 1932, "Kingdom of Iraq", "mandate", "British Empire")]
    [InlineData(44.4, 33.2, 1935, "Kingdom of Iraq", "", "")]
    [InlineData(44.4, 33.2, 1945, "Kingdom of Iraq", "occupied", "British Empire")]
    [InlineData(35.9, 31.9, 1930, "Emirate of Transjordan", "mandate", "British Empire")]
    [InlineData(35.9, 31.9, 1946, "Kingdom of Jordan", "", "")]
    [InlineData(35.1, 31.8, 1919, "Mandatory Palestine", "occupied", "British Empire")]
    [InlineData(35.1, 31.8, 1930, "Mandatory Palestine", "mandate", "British Empire")]
    [InlineData(34.35, 31.4, 1941, "Mandatory Palestine", "mandate", "British Empire")]
    [InlineData(47.6, 29.3, 1930, "Emirate of Kuwait", "protectorate", "British Empire")]
    [InlineData(47.6, 29.3, 1989, "State of Kuwait", "", "")]
    [InlineData(47.6, 29.3, 1990, "State of Kuwait", "occupied", "Iraqi Republic")]
    [InlineData(47.6, 29.3, 1991, "State of Kuwait", "", "")]
    [InlineData(47.8, 30.5, 1990, "Iraqi Republic", "", "")]
    [InlineData(44.4, 33.3, 2002, "Iraqi Republic", "", "")]
    [InlineData(44.4, 33.3, 2003, "Coalition Provisional Authority", "occupied", "United States of America")]
    [InlineData(47.8, 30.5, 2003, "Coalition Provisional Authority", "occupied", "United States of America")]
    [InlineData(44.4, 33.3, 2004, "Republic of Iraq", "", "")]
    [InlineData(44.01, 36.19, 2005, "Republic of Iraq", "", "")]
    [InlineData(33.75, 29.9, 1955, "Republic of Egypt", "", "")]
    [InlineData(33.75, 29.9, 1956, "Sinai Peninsula", "occupied", "State of Israel")]
    [InlineData(34.28, 27.95, 1956, "Sinai Peninsula", "occupied", "State of Israel")]
    [InlineData(33.75, 29.9, 1957, "Republic of Egypt", "", "")]
    [InlineData(32.28, 31.24, 1956, "Republic of Egypt", "", "")]
    [InlineData(32.28, 31.24, 1957, "Republic of Egypt", "", "")]
    [InlineData(34.8, 30.6, 1956, "State of Israel", "", "")]
    [InlineData(51.2, 25.3, 1930, "Qatar", "protectorate", "British Empire")]
    [InlineData(54.5, 23.7, 1930, "Trucial States", "protectorate", "British Empire")]
    [InlineData(49, 15.5, 1930, "Aden Protectorate", "protectorate", "British Empire")]
    [InlineData(9.8, 36.4, 1930, "Beylik of Tunis", "protectorate", "French Third Republic")]
    [InlineData(10, 33, 1943, "Beylik of Tunis", "protectorate", "Free French")]
    [InlineData(-6.5, 33.6, 1911, "Sharifian Empire", "", "")]
    [InlineData(-6.5, 33.6, 1930, "Sharifian Empire", "protectorate", "French Third Republic")]
    [InlineData(-5, 35.2, 1930, "Spanish Morocco", "protectorate", "Kingdom of Spain")]
    [InlineData(-12, 27.9, 1950, "Spanish Morocco", "protectorate", "Francoist Spain")]
    [InlineData(35, -6, 1918, "Tanganyika Territory", "occupied", "British Empire")]
    [InlineData(35, -6, 1930, "Tanganyika Territory", "mandate", "British Empire")]
    [InlineData(30, -2, 1930, "Ruanda-Urundi", "mandate", "Kingdom of Belgium")]
    [InlineData(12, 5, 1930, "French Cameroon", "mandate", "French Third Republic")]
    [InlineData(9.4, 5, 1930, "British Cameroons", "mandate", "British Empire")]
    [InlineData(1.1, 8, 1930, "French Togoland", "mandate", "French Third Republic")]
    [InlineData(17, -22, 1930, "South West Africa", "mandate", "British Empire")]
    [InlineData(17, -22, 1980, "South West Africa", "occupied", "South Africa")]
    [InlineData(144, -5, 1930, "Territory of New Guinea", "mandate", "Commonwealth of Australia")]
    [InlineData(4.6, 50.8, 1916, "Kingdom of Belgium", "occupied", "German Empire")]
    [InlineData(6.1, 49.7, 1916, "Luxembourg", "occupied", "German Empire")]
    [InlineData(6.1, 49.7, 1942, "Luxembourg", "occupied", "Nazi Germany")]
    [InlineData(20.7, 44.1, 1917, "Kingdom of Serbia", "occupied", "Austria-Hungary")]
    [InlineData(26, 44.5, 1917, "Kingdom of Romania", "occupied", "German Empire")]
    [InlineData(27.4, 47.1, 1917, "Kingdom of Romania", "", "")]
    [InlineData(28.7, 47.1, 1918, "Kingdom of Romania", "tributary", "German Empire")]
    [InlineData(20.8, 52.1, 1916, "German Empire", "", "")]
    [InlineData(20.8, 52.1, 1918, "Kingdom of Poland", "vassal", "German Empire")]
    [InlineData(23.8, 55, 1918, "Kingdom of Lithuania", "vassal", "German Empire")]
    [InlineData(22, 56.8, 1918, "Duchy of Courland", "vassal", "German Empire")]
    [InlineData(25, 57.5, 1918, "Livonia", "occupied", "German Empire")]
    [InlineData(25.5, 59.2, 1918, "Estonia", "occupied", "German Empire")]
    [InlineData(25.5, 59.2, 1919, "Estonia", "", "")]
    [InlineData(27.4, 53.8, 1918, "Belarusian People's Republic", "occupied", "German Empire")]
    [InlineData(30.3, 50.2, 1918, "Ukrainian State", "vassal", "German Empire")]
    [InlineData(34.2, 45.2, 1918, "Crimean Regional Government", "vassal", "German Empire")]
    [InlineData(26, 62.5, 1918, "Republic of Finland", "tributary", "German Empire")]
    [InlineData(26, 62.5, 1942, "Republic of Finland", "", "")]
    [InlineData(44.6, 41.6, 1918, "Georgia", "protectorate", "German Empire")]
    [InlineData(19, 48.6, 1941, "Slovak Republic", "vassal", "Nazi Germany")]
    [InlineData(14.4, 49.9, 1941, "Protectorate of Bohemia and Moravia", "protectorate", "Nazi Germany")]
    [InlineData(19.2, 47.3, 1940, "Kingdom of Hungary", "", "")]
    [InlineData(19.2, 47.3, 1942, "Kingdom of Hungary", "tributary", "Nazi Germany")]
    [InlineData(19.2, 47.3, 1944, "Kingdom of Hungary", "occupied", "Nazi Germany")]
    [InlineData(26, 44.5, 1942, "Kingdom of Romania", "tributary", "Nazi Germany")]
    [InlineData(23.3, 42.6, 1942, "Kingdom of Bulgaria", "tributary", "Nazi Germany")]
    [InlineData(16, 45.7, 1942, "Independent State of Croatia", "vassal", "Nazi Germany")]
    [InlineData(20.7, 44.1, 1942, "Serbia", "occupied", "Nazi Germany")]
    [InlineData(3.4, 45.5, 1941, "Vichy France", "vassal", "Nazi Germany")]
    [InlineData(3.4, 45.5, 1943, "Vichy France", "occupied", "Nazi Germany")]
    [InlineData(2.5, 48.5, 1941, "Occupied France", "occupied", "Nazi Germany")]
    [InlineData(5.2, 52.2, 1941, "Netherlands", "occupied", "Nazi Germany")]
    [InlineData(9.4, 56, 1941, "Denmark", "occupied", "Nazi Germany")]
    [InlineData(10.5, 60.2, 1941, "Kingdom of Norway", "occupied", "Nazi Germany")]
    [InlineData(22.4, 39.5, 1942, "Kingdom of Greece", "occupied", "Kingdom of Italy")]
    [InlineData(23, 40.7, 1942, "Kingdom of Greece", "occupied", "Nazi Germany")]
    [InlineData(20, 41, 1941, "Albania", "protectorate", "Kingdom of Italy")]
    [InlineData(20, 41, 1944, "Albania", "vassal", "Nazi Germany")]
    [InlineData(9.3, 45.5, 1944, "Italian Social Republic", "vassal", "Nazi Germany")]
    [InlineData(15.5, 40.8, 1944, "Kingdom of Italy", "", "")]
    [InlineData(126, 45, 1935, "Manchukuo", "vassal", "Empire of Japan")]
    [InlineData(112, 42, 1942, "Mengjiang", "vassal", "Empire of Japan")]
    [InlineData(118.7, 31.8, 1939, "Republic of China", "occupied", "Empire of Japan")]
    [InlineData(118.7, 31.8, 1942, "Reorganized National Government of China", "vassal", "Empire of Japan")]
    [InlineData(116.2, 39.7, 1942, "Reorganized National Government of China", "vassal", "Empire of Japan")]
    [InlineData(121, 15.5, 1942, "Commonwealth of the Philippines", "occupied", "Empire of Japan")]
    [InlineData(121, 15.5, 1944, "Second Philippine Republic", "vassal", "Empire of Japan")]
    [InlineData(96.2, 18.5, 1944, "State of Burma", "vassal", "Empire of Japan")]
    [InlineData(100.5, 15, 1943, "Kingdom of Thailand", "tributary", "Empire of Japan")]
    [InlineData(-53, 4, 1941, "French Guiana", "colony", "Vichy France")]
    [InlineData(-99, 19.4, 1700, "New Spain", "colony", "Kingdom of Spain")]
    [InlineData(-77, 37.6, 1650, "Virginia", "colony", "Commonwealth of England")]
    [InlineData(-77, 37.6, 1770, "Virginia", "colony", "Kingdom of Great Britain")]
    [InlineData(-77, 37.6, 1775, "Virginia", "colony", "Kingdom of Great Britain")]
    [InlineData(-77, 37.6, 1777, "United States of America", "", "")]
    [InlineData(-73.95, 41.2, 1650, "New Netherland", "colony", "Dutch Republic")]
    [InlineData(-73.95, 41.2, 1666, "New York", "colony", "Kingdom of England")]
    [InlineData(-71.2, 46.8, 1700, "New France", "colony", "Kingdom of France")]
    [InlineData(-71.2, 46.8, 1770, "Quebec", "colony", "Kingdom of Great Britain")]
    [InlineData(-81.4, 29.8, 1770, "East Florida", "colony", "Kingdom of Great Britain")]
    [InlineData(-81.4, 29.8, 1800, "Spanish Florida", "colony", "Kingdom of Spain")]
    [InlineData(-79.4, 43.7, 1850, "Province of Canada", "colony", "British Empire")]
    [InlineData(-79.4, 43.7, 1914, "Canada", "dominion", "British Empire")]
    [InlineData(-79.4, 43.7, 1935, "Canada", "", "")]
    [InlineData(-79.5, 22.1, 1850, "Cuba", "colony", "Kingdom of Spain")]
    [InlineData(-79.5, 22.1, 1900, "Cuba", "occupied", "United States of America")]
    [InlineData(-79.5, 22.1, 1920, "Republic of Cuba", "", "")]
    [InlineData(-72.3, 19.4, 1780, "Saint-Domingue", "colony", "Kingdom of France")]
    [InlineData(-72.3, 19.4, 1925, "Republic of Haiti", "occupied", "United States of America")]
    [InlineData(-74.1, 4.7, 1700, "New Kingdom of Granada", "colony", "Kingdom of Spain")]
    [InlineData(-76.5, -11.8, 1600, "Viceroyalty of Peru", "colony", "Iberian Union")]
    [InlineData(-60, -34, 1800, "Viceroyalty of the Río de la Plata", "colony", "Kingdom of Spain")]
    [InlineData(-43.5, -22.5, 1780, "Colonial Brazil", "colony", "Kingdom of Portugal")]
    [InlineData(-43.5, -22.5, 1818, "Kingdom of Brazil", "", "")]
    [InlineData(-35.3, -7.9, 1645, "Dutch Brazil", "colony", "Dutch Republic")]
    [InlineData(80.33, 26.45, 1900, "British Raj", "colony", "British Empire")]
    [InlineData(78.4, 17.4, 1900, "Hyderabad State", "vassal", "British Empire")]
    [InlineData(76.6, 12.3, 1790, "Kingdom of Mysore", "", "")]
    [InlineData(76.6, 12.3, 1800, "Kingdom of Mysore", "vassal", "Kingdom of Great Britain")]
    [InlineData(76.6, 12.3, 1900, "Kingdom of Mysore", "vassal", "British Empire")]
    [InlineData(73, 26.3, 1810, "Rajput States", "", "")]
    [InlineData(73, 26.3, 1825, "Rajput States", "vassal", "British Empire")]
    [InlineData(73, 26.3, 1900, "Rajputana Agency", "vassal", "British Empire")]
    [InlineData(80.95, 26.85, 1850, "Nawab of Awadh", "vassal", "British Empire")]
    [InlineData(76.95, 8.55, 1930, "Travancore", "vassal", "British Empire")]
    [InlineData(66.6, 29, 1860, "Khanate of Kalat", "", "")]
    [InlineData(66.6, 29, 1900, "Khanate of Kalat", "vassal", "British Empire")]
    [InlineData(74.1, 15.4, 1950, "Portuguese India", "colony", "Estado Novo")]
    [InlineData(75.5, 15.4, 1950, "Republic of India", "", "")]
    [InlineData(121, 15, 1850, "Philippines", "colony", "Kingdom of Spain")]
    [InlineData(121, 15, 1910, "Philippines", "colony", "United States of America")]
    [InlineData(121, 15, 1938, "Commonwealth of the Philippines", "vassal", "United States of America")]
    [InlineData(110, -7.3, 1896, "Dutch East Indies", "colony", "Netherlands")]
    [InlineData(110, -7.3, 1943, "Dutch East Indies", "occupied", "Empire of Japan")]
    [InlineData(51.4, 35.7, 1896, "Qajar Dynasty", "", "")]
    [InlineData(105.8, 21, 1920, "Tonkin", "protectorate", "French Third Republic")]
    [InlineData(107.6, 16.4, 1920, "Annam", "protectorate", "French Third Republic")]
    [InlineData(106.5, 10.9, 1920, "Cochinchina", "colony", "French Third Republic")]
    [InlineData(127, 37.5, 1920, "Korea", "colony", "Empire of Japan")]
    [InlineData(64.4, 39.8, 1900, "Emirate of Bukhara", "protectorate", "Russian Empire")]
    [InlineData(147, -33, 1880, "New South Wales", "colony", "British Empire")]
    [InlineData(147, -33, 1910, "Commonwealth of Australia", "dominion", "British Empire")]
    [InlineData(3, 35.5, 1900, "French Algeria", "colony", "French Third Republic")]
    [InlineData(8, 9, 1930, "Nigeria", "colony", "British Empire")]
    [InlineData(32.5, 1, 1930, "Uganda Protectorate", "protectorate", "British Empire")]
    [InlineData(23, -2, 1900, "Congo Free State", "colony", "Kingdom of Belgium")]
    [InlineData(23, -2, 1930, "Belgian Congo", "colony", "Kingdom of Belgium")]
    [InlineData(17, -22, 1900, "German South West Africa", "colony", "German Empire")]
    [InlineData(35, -6.5, 1900, "German East Africa", "colony", "German Empire")]
    [InlineData(25, -31, 1925, "South Africa", "dominion", "British Empire")]
    [InlineData(25, -31, 1935, "South Africa", "", "")]
    [InlineData(39, 9, 1938, "Ethiopian Empire", "occupied", "Kingdom of Italy")]
    [InlineData(14, 27, 1935, "Libya", "colony", "Kingdom of Italy")]
    [InlineData(14, 27, 1948, "Fezzan", "occupied", "French Fourth Republic")]
    [InlineData(30, 15, 1930, "Anglo-Egyptian Sudan", "colony", "British Empire")]
    [InlineData(10.1, 50.0, 1400, "Prince-Bishopric of Würzburg", "member", "Holy Roman Empire")]
    [InlineData(9.93, 49.79, 1648, "Prince-Bishopric of Würzburg", "member", "Holy Roman Empire")]
    [InlineData(9.93, 49.79, 1649, "Prince-Bishopric of Würzburg", "imperial state", "Holy Roman Empire")]
    [InlineData(13.2, 47.4, 1600, "Prince-Archbishopric of Salzburg", "member", "Holy Roman Empire")]
    [InlineData(11.6, 48.1, 1600, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(11.6, 48.1, 1340, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(11.6, 48.1, 1700, "Duchy of Bavaria", "imperial state", "Holy Roman Empire")]
    [InlineData(13.7, 51.05, 1400, "Margraviate of Meissen", "member", "Holy Roman Empire")]
    [InlineData(13.7, 51.05, 1600, "Electorate of Saxony", "member", "Holy Roman Empire")]
    [InlineData(13.7, 51.05, 1633, "Electorate of Saxony", "member", "Holy Roman Empire")]
    [InlineData(13.7, 51.05, 1720, "Electorate of Saxony", "imperial state", "Holy Roman Empire")]
    [InlineData(8.92, 50.13, 1730, "County of Hanau", "imperial state", "Holy Roman Empire")]
    [InlineData(6.64, 49.76, 1740, "Electorate of Trier", "imperial state", "Holy Roman Empire")]
    [InlineData(13.7, 51.05, 1760, "Electorate of Saxony", "occupied", "Kingdom of Prussia")]
    [InlineData(13.4, 52.5, 1360, "Margraviate of Brandenburg", "member", "Holy Roman Empire")]
    [InlineData(13.4, 52.5, 1600, "Electorate of Brandenburg", "member", "Holy Roman Empire")]
    [InlineData(13.4, 52.5, 1700, "Brandenburg-Prussia", "imperial state", "Holy Roman Empire")]
    [InlineData(20.8, 54.5, 1600, "Duchy of Prussia", "vassal", "Polish-Lithuanian Commonwealth")]
    [InlineData(20.8, 54.5, 1640, "Duchy of Prussia", "vassal", "Polish-Lithuanian Commonwealth")]
    [InlineData(20.8, 54.5, 1660, "Brandenburg-Prussia", "imperial state", "Holy Roman Empire")]
    [InlineData(7.77, 49.44, 1500, "Electoral Palatinate", "member", "Holy Roman Empire")]
    [InlineData(11.9, 49.45, 1600, "Electoral Palatinate", "member", "Holy Roman Empire")]
    [InlineData(14.4, 50.1, 1150, "Duchy of Bohemia", "member", "Holy Roman Empire")]
    [InlineData(14.4, 50.1, 1400, "Kingdom of Bohemia", "member", "Holy Roman Empire")]
    [InlineData(14.4, 50.1, 1600, "Kingdom of Bohemia", "member", "Holy Roman Empire")]
    [InlineData(14.4, 50.1, 1700, "Kingdom of Bohemia", "vassal", "Austria")]
    [InlineData(14.4, 50.1, 1760, "Austria", "", "")]
    [InlineData(16.6, 49.2, 1480, "Bohemian and Austrian lands under Hungary", "member", "Holy Roman Empire")]
    [InlineData(14.3, 48.2, 1500, "Austria", "member", "Holy Roman Empire")]
    [InlineData(14.3, 48.2, 1600, "Austria", "member", "Holy Roman Empire")]
    [InlineData(14.3, 48.2, 1649, "Austria", "", "")]
    [InlineData(17.3, 48.3, 1600, "Kingdom of Hungary", "vassal", "Austria")]
    [InlineData(4.4, 50.8, 1600, "Burgundian Circle", "member", "Holy Roman Empire")]
    [InlineData(4.4, 50.8, 1690, "Spanish Netherlands", "vassal", "Kingdom of Spain")]
    [InlineData(4.4, 50.8, 1760, "Austrian Netherlands", "vassal", "Austria")]
    [InlineData(4.9, 52.35, 1400, "County of Holland", "member", "Holy Roman Empire")]
    [InlineData(4.9, 52.35, 1600, "Dutch Republic", "", "")]
    [InlineData(6.1, 49.7, 1400, "Duchy of Luxembourg", "member", "Holy Roman Empire")]
    [InlineData(6.0, 47.2, 1450, "Burgundian State", "member", "Holy Roman Empire")]
    [InlineData(6.0, 47.2, 1660, "Free County of Burgundy", "vassal", "Kingdom of Spain")]
    [InlineData(6.2, 48.6, 1600, "Duchy of Lorraine", "member", "Holy Roman Empire")]
    [InlineData(6.2, 48.6, 1680, "Duchy of Lorraine", "occupied", "Kingdom of France")]
    [InlineData(6.2, 48.6, 1750, "Duchy of Lorraine", "vassal", "Kingdom of France")]
    [InlineData(9.2, 45.4, 1455, "Duchy of Milan", "member", "Holy Roman Empire")]
    [InlineData(9.2, 45.4, 1510, "Duchy of Milan", "occupied", "Kingdom of France")]
    [InlineData(9.2, 45.4, 1600, "Duchy of Milan", "vassal", "Iberian Union")]
    [InlineData(9.2, 45.4, 1750, "Duchy of Milan", "vassal", "Austria")]
    [InlineData(11.2, 43.75, 1400, "Republic of Florence", "member", "Holy Roman Empire")]
    [InlineData(11.2, 43.75, 1760, "Grand Duchy of Tuscany", "", "")]
    [InlineData(7.4, 46.95, 1490, "Swiss Confederation", "member", "Holy Roman Empire")]
    [InlineData(7.4, 46.95, 1500, "Swiss Confederation", "", "")]
    [InlineData(10, 54.2, 1500, "Duchy of Holstein", "member", "Holy Roman Empire")]
    [InlineData(10, 54.2, 1650, "Duchy of Holstein-Gottorp", "imperial state", "Holy Roman Empire"), InlineData(10.31, 53.94, 1650, "Denmark-Norway", "", "")]
    [InlineData(15.05, 53.34, 1600, "Duchy of Pomerania", "member", "Holy Roman Empire")]
    [InlineData(16.2, 54.1, 1640, "Prince-Bishopric of Cammin", "occupied", "Swedish Empire")]
    [InlineData(21.01, 52.23, 1815, "Congress Poland", "vassal", "Russian Empire")]
    [InlineData(21.01, 52.23, 1867, "Congress Poland", "vassal", "Russian Empire")]
    [InlineData(21.01, 52.23, 1868, "Russian Empire", "", "")]
    [InlineData(15.05, 53.34, 1640, "Duchy of Pomerania", "occupied", "Swedish Empire")]
    [InlineData(9.5, 51.3, 1700, "Hesse-Kassel", "imperial state", "Holy Roman Empire")]
    [InlineData(9.2, 48.75, 1600, "Duchy of Württemberg", "member", "Holy Roman Empire")]
    [InlineData(6.65, 49.75, 1600, "Electorate of Trier", "member", "Holy Roman Empire")]
    [InlineData(12.56, 52.41, 975, "Northern March", "member", "Holy Roman Empire")]
    [InlineData(12.49, 50.72, 1020, "March of Meissen", "member", "Holy Roman Empire")]
    [InlineData(9.2, 48.75, 1370, "County of Württemberg", "member", "Holy Roman Empire")]
    [InlineData(7.63, 51.96, 1370, "Prince-Bishopric of Münster", "member", "Holy Roman Empire")]
    [InlineData(9.7, 52.4, 940, "Duchy of Saxony", "tributary", "East Francia")]
    [InlineData(9.93, 49.79, 930, "Duchy of Franconia", "tributary", "East Francia")]
    [InlineData(9.2, 48.4, 930, "Duchy of Swabia", "tributary", "East Francia")]
    [InlineData(11.6, 48.1, 924, "Duchy of Bavaria", "tributary", "East Francia")]
    [InlineData(14.3, 46.6, 950, "Duchy of Bavaria", "tributary", "East Francia")]
    [InlineData(13.9, 47.4, 940, "Duchy of Bavaria", "tributary", "East Francia")]
    [InlineData(21, 52.2, 1945, "Republic of Poland", "", "")]
    [InlineData(17, 51.1, 1950, "Republic of Poland", "", "")]
    [InlineData(14.4, 50.1, 1946, "Czechoslovakia", "", "")]
    [InlineData(16.3, 48.3, 1946, "Second Republic of Austria", "", "")]
    [InlineData(19, 47.5, 1945, "Hungary", "occupied", "Union of Soviet Socialist Republics")]
    [InlineData(26.1, 44.4, 1946, "Kingdom of Romania", "occupied", "Union of Soviet Socialist Republics")]
    [InlineData(23.3, 42.7, 1945, "Kingdom of Bulgaria", "occupied", "Union of Soviet Socialist Republics")]
    [InlineData(11.25, 43.75, 1830, "Grand Duchy of Tuscany", "", "")]
    [InlineData(11.25, 43.75, 1857, "Grand Duchy of Tuscany", "", "")]
    [InlineData(10.5, 43.85, 1830, "Duchy of Lucca", "", "")]
    [InlineData(6.1, 49.7, 1820, "Luxembourg", "", "")]
    [InlineData(6.1, 49.7, 1835, "Kingdom of Belgium", "", "")]
    [InlineData(6.1, 49.7, 1870, "Luxembourg", "", "")]
    [InlineData(9.55, 47.15, 1900, "Principality of Liechtenstein", "", "")]
    [InlineData(9.55, 47.15, 2026, "Principality of Liechtenstein", "", "")]
    [InlineData(12.45, 43.93, 1600, "Republic of San Marino", "", "")]
    [InlineData(12.45, 43.93, 2026, "Republic of San Marino", "", "")]
    [InlineData(51, 18.4, 1882, "Aden Protectorate", "protectorate", "British Empire")]
    [InlineData(49, 15.5, 1882, "Aden Protectorate", "protectorate", "British Empire")]
    [InlineData(51, 18.4, 1920, "Aden Protectorate", "protectorate", "British Empire")]
    [InlineData(13.4, 52.45, 1814, "Kingdom of Prussia", "", "")]
    [InlineData(13.4, 52.45, 1817, "Kingdom of Prussia", "", "")]
    [InlineData(20.6, 54.6, 1850, "Kingdom of Prussia", "", "")]
    [InlineData(7, 50.9, 1866, "Kingdom of Prussia", "", "")]
    [InlineData(13.4, 52.45, 1867, "North German Confederation", "", "")]
    [InlineData(9.7, 52.4, 1825, "Kingdom of Hanover", "", "")]
    [InlineData(13.75, 51.05, 1866, "Kingdom of Saxony", "", "")]
    [InlineData(14.4, 50.1, 1866, "Austrian Empire", "", "")]
    [InlineData(9.8, 54.2, 1866, "Kingdom of Prussia", "", "")]
    [InlineData(8.7, 50.6, 1867, "Grand Duchy of Hesse", "", "")]
    [InlineData(12.45, 43.93, 1300, "Republic of San Marino", "", "")]
    [InlineData(10.1, 44.05, 1820, "Duchy of Massa and Carrara", "", "")]
    [InlineData(10.1, 44.05, 1855, "Duchy of Modena and Reggio", "", "")]
    [InlineData(4.9, 48.7, 940, "West Franks", "", "")]
    [InlineData(4.8, 47.2, 940, "Duchy of Burgundy", "fief", "West Franks")]
    [InlineData(6.02, 47.24, 940, "Kingdom of Burgundy", "", "")]
    [InlineData(3.35, 50.1, 940, "Duchy of Lotharingia", "tributary", "East Francia")]
    [InlineData(3.6, 50.4, 1000, "Duchy of Lower Lotharingia", "member", "Holy Roman Empire")]
    [InlineData(4.9, 48.7, 1000, "County of Champagne", "fief", "Kingdom of France")]
    [InlineData(4.9, 48.7, 1200, "County of Champagne", "fief", "Kingdom of France")]
    [InlineData(3.6, 50.4, 1200, "County of Hainaut", "member", "Holy Roman Empire")]
    [InlineData(5.5, 44.5, 988, "Kingdom of Burgundy", "", "")]
    [InlineData(11.6, 48.1, 961, "Duchy of Bavaria", "tributary", "East Francia")]
    [InlineData(11.6, 48.1, 962, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(11.6, 48.1, 923, "Duchy of Bavaria", "tributary", "East Francia")]
    [InlineData(4, 49.2, 846, "West Franks", "", "")]
    [InlineData(6.2, 49.1, 846, "Middle Francia", "", "")]
    [InlineData(9.2, 45.4, 846, "Middle Francia", "", "")]
    [InlineData(11.6, 48.1, 846, "East Francia", "", "")]
    [InlineData(7.7, 48.5, 853, "Middle Francia", "", "")]
    [InlineData(6.2, 49.1, 858, "Lotharingia", "", "")]
    [InlineData(6.2, 49.1, 866, "Lotharingia", "", "")]
    [InlineData(9.2, 45.4, 866, "Kingdom of Italy", "", "")]
    [InlineData(4.9, 45.9, 860, "Kingdom of Lower Burgundy", "", "")]
    [InlineData(4.9, 45.9, 866, "Lotharingia", "", "")]
    [InlineData(4.7, 43.7, 866, "Kingdom of Italy", "", "")]
    [InlineData(8.6, 47.4, 878, "East Francia", "", "")]
    [InlineData(8.3, 49.9, 884, "East Francia", "", "")]
    [InlineData(6.2, 49.1, 884, "East Francia", "", "")]
    [InlineData(4, 49.2, 884, "West Franks", "", "")]
    [InlineData(2.3, 48.8, 886, "West Franks", "", "")]
    [InlineData(6.2, 46.6, 900, "Kingdom of Upper Burgundy", "", "")]
    [InlineData(5.2, 45.3, 905, "Kingdom of Lower Burgundy", "", "")]
    [InlineData(9.2, 45.4, 896, "Kingdom of Italy", "", "")]
    [InlineData(9.2, 45.4, 905, "Kingdom of Italy", "", "")]
    [InlineData(9.2, 45.4, 923, "Kingdom of Italy", "", "")]
    [InlineData(9.2, 45.4, 930, "Kingdom of Italy", "", "")]
    [InlineData(9.2, 45.4, 955, "Kingdom of Italy", "", "")]
    [InlineData(5.5, 44.5, 934, "Kingdom of Burgundy", "", "")]
    [InlineData(16.6, 43.75, 925, "Kingdom of Croatia", "", "")]
    [InlineData(6.2, 49.1, 898, "Lotharingia", "vassal", "East Francia")]
    [InlineData(6.2, 49.1, 905, "Duchy of Lotharingia", "tributary", "East Francia")]
    [InlineData(6.2, 49.1, 911, "Duchy of Lotharingia", "tributary", "East Francia")]
    [InlineData(6.2, 49.1, 912, "Duchy of Lotharingia", "tributary", "West Franks")]
    [InlineData(6.2, 49.1, 925, "Duchy of Lotharingia", "tributary", "West Franks")]
    [InlineData(9.7, 52.4, 910, "Duchy of Saxony", "tributary", "East Francia")]
    [InlineData(9.93, 49.79, 915, "Duchy of Franconia", "tributary", "East Francia")]
    [InlineData(9.2, 48.4, 914, "East Francia", "", "")]
    [InlineData(9.2, 48.4, 918, "Duchy of Swabia", "tributary", "East Francia")]
    [InlineData(14.3, 46.6, 915, "Duchy of Bavaria", "tributary", "East Francia")]
    [InlineData(11, 45.4, 955, "March of Verona", "tributary", "East Francia")]
    [InlineData(1.4, 45.3, 860, "Kingdom of Aquitaine", "fief", "West Franks")]
    [InlineData(1.4, 45.3, 880, "West Franks", "", "")]
    [InlineData(12.28, 45.22, 800, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 900, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 960, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 1050, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 1150, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 1250, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 1350, "Republic of Venice", "", "")]
    [InlineData(12.28, 45.22, 1400, "Republic of Venice", "", "")]
    [InlineData(9.2, 45.4, 961, "Kingdom of Italy", "", "")]
    [InlineData(11.88, 45.41, 961, "March of Verona", "tributary", "East Francia")]
    [InlineData(12.24, 45.67, 1342, "Republic of Venice", "", "")]
    [InlineData(12.24, 45.67, 1395, "Republic of Venice", "", "")]
    [InlineData(11.88, 45.41, 1410, "Republic of Venice", "", "")]
    [InlineData(11.88, 45.41, 1450, "Republic of Venice", "", "")]
    [InlineData(13.24, 46.06, 1425, "Republic of Venice", "", "")]
    [InlineData(13.24, 46.06, 1500, "Republic of Venice", "", "")]
    [InlineData(13.85, 44.87, 1340, "Republic of Venice", "", "")]
    [InlineData(13.85, 44.87, 1400, "Republic of Venice", "", "")]
    [InlineData(13.85, 44.87, 1445, "Republic of Venice", "", "")]
    [InlineData(13.85, 44.87, 1490, "Republic of Venice", "", "")]
    [InlineData(12.2, 44.42, 1450, "Republic of Venice", "", "")]
    [InlineData(12.2, 44.42, 1500, "Republic of Venice", "", "")]
    [InlineData(12.2, 44.42, 1300, "Papal States", "", "")]
    [InlineData(12.2, 44.42, 1430, "Papal States", "", "")]
    [InlineData(12.2, 44.42, 1511, "Papal States", "", "")]
    [InlineData(14.78, 41.13, 1300, "Papal States", "", "")]
    [InlineData(14.78, 41.13, 1470, "Papal States", "", "")]
    [InlineData(12.2, 44.42, 1100, "Holy Roman Empire", "", "")]
    [InlineData(12.45, 43.94, 1450, "Republic of San Marino", "", "")]
    [InlineData(25.6, 45.65, 1050, "Kingdom of Hungary", "", "")]
    [InlineData(25.6, 45.65, 1150, "Kingdom of Hungary", "", "")]
    [InlineData(25.6, 45.65, 1230, "Kingdom of Hungary", "", "")]
    [InlineData(25.6, 45.65, 1260, "Kingdom of Hungary", "", "")]
    [InlineData(25.6, 45.65, 1300, "Kingdom of Hungary", "", "")]
    [InlineData(25.6, 45.65, 1420, "Kingdom of Hungary", "", "")]
    [InlineData(16.37, 48.21, 965, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(15.6, 48.41, 980, "Margraviate of Austria", "member", "Holy Roman Empire")]
    [InlineData(16.37, 48.21, 980, "Margraviate of Austria", "member", "Holy Roman Empire")]
    [InlineData(16.37, 48.21, 1020, "Kingdom of Hungary", "", "")]
    [InlineData(16.37, 48.21, 1050, "Margraviate of Austria", "member", "Holy Roman Empire")]
    [InlineData(16.37, 48.21, 1200, "Duchy of Austria", "member", "Holy Roman Empire")]
    [InlineData(16.37, 48.21, 1300, "Austria", "member", "Holy Roman Empire")]
    [InlineData(14.3, 46.62, 1100, "Duchy of Carinthia", "member", "Holy Roman Empire")]
    [InlineData(14.3, 46.62, 1300, "Duchy of Carinthia", "member", "Holy Roman Empire")]
    [InlineData(14.3, 46.62, 1340, "Austria", "member", "Holy Roman Empire")]
    [InlineData(14.51, 46.05, 1100, "March of Carniola", "member", "Holy Roman Empire")]
    [InlineData(15.44, 47.07, 1100, "March of Styria", "member", "Holy Roman Empire")]
    [InlineData(15.44, 47.07, 1200, "Duchy of Styria", "member", "Holy Roman Empire")]
    [InlineData(15.44, 47.07, 1256, "Kingdom of Hungary", "", "")]
    [InlineData(11.4, 47.26, 1200, "Duchy of Merania", "member", "Holy Roman Empire")]
    [InlineData(11.16, 46.67, 1200, "County of Tyrol", "member", "Holy Roman Empire")]
    [InlineData(11.4, 47.26, 1265, "County of Tyrol", "member", "Holy Roman Empire")]
    [InlineData(11.4, 47.26, 1365, "Austria", "member", "Holy Roman Empire")]
    [InlineData(8.18, 47.46, 1265, "County of Habsburg", "member", "Holy Roman Empire")]
    [InlineData(16.37, 48.21, 1255, "Kingdom of Bohemia", "member", "Holy Roman Empire")]
    [InlineData(11.58, 48.14, 1150, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(11.58, 48.14, 1200, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(12.88, 48.57, 1257, "County of Ortenburg", "member", "Holy Roman Empire")]
    [InlineData(7.158, 47.923, 1256, "Imperial Abbey of Murbach", "member", "Holy Roman Empire")]
    [InlineData(12.88, 48.57, 1200, "County of Ortenburg", "member", "Holy Roman Empire")]
    [InlineData(11.58, 48.14, 1257, "Duchy of Bavaria", "member", "Holy Roman Empire")]
    [InlineData(12.57, 48.88, 1257, "Duchy of Lower Bavaria", "member", "Holy Roman Empire")]
    [InlineData(14.29, 48.3, 1200, "Duchy of Austria", "member", "Holy Roman Empire")]
    [InlineData(14.51, 46.05, 1037, "Duchy of Carinthia", "member", "Holy Roman Empire")]
    [InlineData(14.42, 48.04, 1200, "Duchy of Austria", "member", "Holy Roman Empire")]
    [InlineData(17.05, 48.8, 906, "Great Moravia", "", "")]
    [InlineData(18.09, 48.31, 906, "Nitra", "", "")]
    [InlineData(18.09, 48.31, 907, "Principality of Hungary", "", "")]
    [InlineData(17.11, 48.14, 1010, "Kingdom of Poland", "", "")]
    [InlineData(14.0, 41.6, 1650, "Kingdom of Spain", "", "")]
    [InlineData(11.32, 44.27, 1600, "Papal States", "", "")]
    [InlineData(11.38, 44.12, 1600, "Grand Duchy of Tuscany", "", "")]
    [InlineData(10.33, 44.8, 1530, "Papal States", "", "")]
    [InlineData(16.6, 43.17, 1600, "Republic of Venice", "", "")]
    [InlineData(13.37, 45.77, 1750, "Austria", "", "")]
    [InlineData(12.24, 45.67, 1797, "Provisional Municipality of Venice", "occupied", "French Directory")]
    [InlineData(6.7, 52.4, 1610, "Dutch Republic", "", "")]
    [InlineData(4.8, 44.14, 1650, "Principality of Orange", "", "")]
    [InlineData(7.25, 43.75, 1700, "Duchy of Savoy", "", "")]
    [InlineData(7.65, 43.84, 1700, "Republic of Genoa", "", "")]
    [InlineData(6.64, 44.9, 1600, "Kingdom of France", "", "")]
    [InlineData(6.64, 44.9, 1650, "Kingdom of France", "", "")]
    [InlineData(6.65, 44.39, 1650, "Duchy of Savoy", "", "")]
    [InlineData(6.65, 44.39, 1720, "Kingdom of France", "", "")]
    [InlineData(6.2, 48.6, 1767, "Kingdom of France", "", "")]
    [InlineData(9.53, 46.85, 1700, "Free State of the Three Leagues", "", "")]
    [InlineData(7.36, 46.23, 1700, "Republic of the Seven Tithings", "", "")]
    [InlineData(7.73, 47.48, 1700, "Swiss Confederation", "", "")]
    [InlineData(8.02, 47.5, 1700, "Austria", "", "")]
    [InlineData(6.8, 46.98, 1700, "Principality of Neuchâtel", "", "")]
    [InlineData(4.29, 50.34, 1600, "Prince-Bishopric of Liège", "member", "Holy Roman Empire")]
    [InlineData(5.57, 50.6, 1790, "Republic of Liège", "", "")]
    [InlineData(5.07, 49.8, 1750, "Sovereign Duchy of Bouillon", "protectorate", "Kingdom of France")]
    [InlineData(5.07, 49.8, 1794, "Republic of Bouillon", "occupied", "French First Republic")]
    [InlineData(16.6, 43.17, 1500, "Republic of Venice", "", "")]
    [InlineData(16.6, 43.17, 1797, "Austria", "", "")]
    [InlineData(7.25, 43.75, 1520, "Duchy of Savoy", "", "")]
    [InlineData(7.25, 43.75, 1550, "Duchy of Savoy", "", "")]
    [InlineData(7.25, 43.75, 1636, "Duchy of Savoy", "", "")]
    [InlineData(8.24, 50.08, 1866, "Duchy of Nassau", "", "")]
    [InlineData(8.26, 50.48, 1850, "Duchy of Nassau", "", "")]
    [InlineData(7.6, 50.36, 1850, "Kingdom of Prussia", "", "")]
    [InlineData(8.68, 50.12, 1850, "Free City of Frankfurt", "", "")]
    [InlineData(8.27, 49.99, 1850, "Grand Duchy of Hesse", "", "")]
    [InlineData(9.48, 51.32, 1850, "Electorate of Hesse", "", "")]
    [InlineData(9.68, 50.55, 1816, "Electorate of Hesse", "", "")]
    [InlineData(9.48, 51.32, 1866, "Electorate of Hesse", "occupied", "Kingdom of Prussia")]
    [InlineData(9.7, 52.4, 1866, "Kingdom of Hanover", "occupied", "Kingdom of Prussia")]
    [InlineData(8.67, 50.58, 1869, "Grand Duchy of Hesse", "", "")]
    [InlineData(7.67, 49.71, 1850, "Hesse-Homburg", "", "")]
    [InlineData(10.7, 50.95, 1850, "Saxe-Coburg and Gotha", "", "")]
    [InlineData(10.7, 50.95, 1820, "Saxe-Altenburg", "", "")]
    [InlineData(10.96, 50.26, 1850, "Saxe-Coburg and Gotha", "", "")]
    [InlineData(10.42, 50.57, 1816, "Saxe-Meiningen", "", "")]
    [InlineData(10.42, 50.57, 1850, "Saxe-Meiningen", "", "")]
    [InlineData(12.08, 50.88, 1850, "Principality of Reuss-Gera", "", "")]
    [InlineData(12.43, 50.99, 1850, "Saxe-Altenburg", "", "")]
    [InlineData(9.02, 51.38, 1814, "Principality of Waldeck and Pyrmont", "", "")]
    [InlineData(9.3, 50.35, 1815, "Principality of Isenburg", "", "")]
    [InlineData(9.22, 48.09, 1830, "Principality of Hohenzollern-Sigmaringen", "", "")]
    [InlineData(8.97, 48.35, 1830, "Hohenzollern-Hechingen", "", "")]
    [InlineData(8.97, 48.35, 1810, "Hohenzollern-Hechingen", "vassal", "First French Empire")]
    [InlineData(8.97, 48.35, 1855, "Kingdom of Prussia", "", "")]
    [InlineData(5.69, 50.85, 1839, "Netherlands", "", "")]
    [InlineData(7.25, 43.75, 1830, "Kingdom of Sardinia", "", "")]
    [InlineData(7.25, 43.75, 1850, "Kingdom of Sardinia", "", "")]
    [InlineData(9.88, 44.38, 1855, "Duchy of Parma and Piacenza", "", "")]
    [InlineData(10.65, 44.92, 1855, "Duchy of Modena and Reggio", "", "")]
    [InlineData(14.78, 41.13, 1840, "Papal States", "", "")]
    [InlineData(14.78, 41.13, 1804, "Papal States", "", "")]
    [InlineData(11.38, 44.12, 1840, "Grand Duchy of Tuscany", "", "")]
    [InlineData(12.34, 45.44, 1849, "Republic of San Marco", "", "")]
    [InlineData(12.24, 45.67, 1868, "Kingdom of Italy", "", "")]
    [InlineData(6.93, 47.0, 1830, "Principality of Neuchâtel", "", "")]
    [InlineData(6.93, 47.0, 1850, "Swiss Confederation", "", "")]
    [InlineData(6.7, 49.8, 1814, "Kingdom of Prussia", "", "")]
    [InlineData(7.42, 43.735, 1850, "Principality of Monaco", "protectorate", "Kingdom of Sardinia")]
    [InlineData(7.25, 43.71, 1865, "Second French Empire", "", "")]
    [InlineData(7.42, 43.735, 1866, "Principality of Monaco", "", "")]
    [InlineData(7.42, 43.735, 1930, "Principality of Monaco", "tributary", "French Third Republic")]
    [InlineData(7.46, 43.75, 1930, "French Third Republic", "", "")]
    [InlineData(14.02, 46.0, 1925, "Kingdom of Italy", "", "")]
    [InlineData(16.88, 42.75, 1930, "Kingdom of Italy", "", "")]
    [InlineData(16.6, 43.17, 1900, "Austria-Hungary", "", "")]
    [InlineData(16.6, 43.17, 1840, "Austrian Empire", "", "")]
    [InlineData(16.6, 43.17, 1925, "Kingdom of Serbs, Croats and Slovenes", "", "")]
    [InlineData(16.6, 43.17, 1955, "Federal People's Republic of Yugoslavia", "", "")]
    [InlineData(16.6, 43.32, 2000, "Republic of Croatia", "", "")]
    [InlineData(14.95, 38.47, 1900, "Kingdom of Italy", "", "")]
    [InlineData(14.95, 38.47, 1980, "Republic of Italy", "", "")]
    [InlineData(20.46, 44.75, 1925, "Kingdom of Serbs, Croats and Slovenes", "", "")]
    [InlineData(20.46, 44.75, 1935, "Kingdom of Yugoslavia", "", "")]
    [InlineData(20.46, 44.75, 1945, "Democratic Federal Yugoslavia", "", "")]
    [InlineData(20.46, 44.75, 1955, "Federal People's Republic of Yugoslavia", "", "")]
    [InlineData(20.46, 44.75, 1970, "Socialist Federal Republic of Yugoslavia", "", "")]
    [InlineData(14.42, 50.08, 1980, "Czechoslovakia", "", "")]
    [InlineData(17.11, 48.2, 1992, "Czechoslovakia", "", "")]
    [InlineData(12.87, 50.23, 1938, "Czechoslovakia", "", "")]
    [InlineData(17.11, 48.2, 1993, "Slovakia", "", "")]
    [InlineData(14.5, 46.05, 1991, "Republic of Slovenia", "", "")]
    [InlineData(15.97, 45.8, 1991, "Republic of Croatia", "", "")]
    [InlineData(7.0, 49.3, 1950, "Saar Protectorate", "protectorate", "French Fourth Republic")]
    [InlineData(7.0, 49.3, 1957, "Federal Republic of Germany", "", "")]
    [InlineData(13.82, 45.67, 1950, "Free Territory of Trieste", "", "")]
    [InlineData(13.82, 45.67, 1960, "Republic of Italy", "", "")]
    [InlineData(14.42, 45.34, 1922, "Free State of Fiume", "", "")]
    [InlineData(14.42, 45.34, 1926, "Kingdom of Italy", "", "")]
    [InlineData(6.14, 46.2, 1950, "Swiss Confederation", "", "")]
    [InlineData(7.6, 44.09, 1930, "Kingdom of Italy", "", "")]
    [InlineData(22.6, 49.43, 1952, "Republic of Poland", "", "")]
    [InlineData(24.2, 50.4, 1948, "Republic of Poland", "", "")]
    [InlineData(21.26, 48.72, 1942, "Kingdom of Hungary", "tributary", "Nazi Germany")]
    [InlineData(19.05, 47.5, 1956, "Hungarian People's Republic", "", "")]
    [InlineData(11.4, 47.27, 1945, "Second Republic of Austria", "", "")]
    [InlineData(7.2, 43.72, 2000, "French Fifth Republic", "", "")]
    [InlineData(7.42, 43.735, 2000, "Principality of Monaco", "tributary", "French Fifth Republic")]
    [InlineData(12.5, 41.9, 480, "Kingdom of Odoacer", "", "")]
    [InlineData(14.0, 37.5, 485, "Kingdom of Odoacer", "", "")]
    [InlineData(12.5, 41.9, 495, "Ostrogothic Kingdom", "", "")]
    [InlineData(2.35, 48.86, 465, "Kingdom of Soissons", "", "")]
    [InlineData(4.08, 48.3, 480, "Kingdom of Soissons", "", "")]
    [InlineData(2.35, 48.86, 488, "Salian Franks", "", "")]
    [InlineData(-3.7, 40.4, 458, "Western Roman Empire", "", "")]
    [InlineData(-3.7, 40.4, 500, "Visigothic Kingdom", "", "")]
    [InlineData(1.44, 43.6, 505, "Visigothic Kingdom", "", "")]
    [InlineData(1.44, 43.6, 509, "Salian Franks", "", "")]
    [InlineData(5.33, 47.86, 495, "Burgundian Kingdom", "", "")]
    [InlineData(9.2, 48.75, 505, "Duchy of Alamannia", "vassal", "Salian Franks")]
    [InlineData(9.2, 48.75, 630, "Duchy of Alamannia", "vassal", "Kingdom of the Franks")]
    [InlineData(9.2, 48.75, 740, "Duchy of Alamannia", "vassal", "Kingdom of the Franks")]
    [InlineData(9.2, 48.75, 750, "Kingdom of the Franks", "", "")]
    [InlineData(2.35, 48.86, 665, "Kingdom of the Franks", "", "")]
    [InlineData(4.84, 45.75, 670, "Kingdom of the Franks", "", "")]
    [InlineData(5.4, 43.35, 715, "Kingdom of the Franks", "", "")]
    [InlineData(5.4, 43.35, 720, "Kingdom of the Franks", "", "")]
    [InlineData(12.74, 42.74, 575, "Duchy of Spoleto", "vassal", "Lombards")]
    [InlineData(12.74, 42.74, 700, "Duchy of Spoleto", "vassal", "Kingdom of the Lombards")]
    [InlineData(14.78, 41.13, 600, "Duchy of Benevento", "vassal", "Kingdom of the Lombards")]
    [InlineData(14.78, 41.13, 745, "Duchy of Benevento", "vassal", "Kingdom of the Lombards")]
    [InlineData(14.78, 41.13, 780, "Duchy of Benevento", "", "")]
    [InlineData(14.78, 41.13, 790, "Duchy of Benevento", "vassal", "Kingdom of the Franks")]
    [InlineData(11.33, 43.32, 580, "Lombards", "", "")]
    [InlineData(9.2, 45.46, 700, "Kingdom of the Lombards", "", "")]
    [InlineData(8.95, 44.45, 620, "Eastern Roman Empire", "", "")]
    [InlineData(8.95, 44.45, 640, "Byzantine Empire", "", "")]
    [InlineData(8.95, 44.45, 650, "Kingdom of the Lombards", "", "")]
    [InlineData(14.33, 40.93, 650, "Byzantine Empire", "", "")]
    [InlineData(14.33, 40.93, 800, "Duchy of Naples", "", "")]
    [InlineData(12.2, 44.4, 745, "Byzantine Empire", "", "")]
    [InlineData(12.2, 44.4, 754, "Kingdom of the Lombards", "", "")]
    [InlineData(12.2, 44.4, 760, "Papal States", "", "")]
    [InlineData(12.39, 43.1, 745, "Byzantine Empire", "", "")]
    [InlineData(12.39, 43.1, 760, "Papal States", "", "")]
    [InlineData(14.3, 46.63, 659, "Carantania", "", "")]
    [InlineData(14.3, 46.63, 700, "Carantania", "", "")]
    [InlineData(14.3, 46.63, 770, "Carantania", "vassal", "Bavarians")]
    [InlineData(14.3, 46.63, 800, "Carantania", "vassal", "Kingdom of the Franks")]
    [InlineData(5.8, 53.15, 600, "Magna Frisia", "", "")]
    [InlineData(1.44, 43.6, 800, "Kingdom of Aquitaine", "fief", "Kingdom of the Franks")]
    [InlineData(1.44, 43.6, 844, "Kingdom of Aquitaine", "fief", "West Franks")]
    [InlineData(17.11, 48.14, 1310, "Kingdom of Hungary", "", "")]
    [InlineData(21.26, 48.72, 1310, "Kingdom of Hungary", "", "")]
    [InlineData(18.69, 45.55, 1050, "Kingdom of Hungary", "", "")]
    [InlineData(19.94, 50.06, 1030, "Kingdom of Poland", "", "")]
    [InlineData(19.94, 50.06, 1080, "Kingdom of Poland", "", "")]
    [InlineData(2.9, 42.7, 1280, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(2.9, 42.7, 1290, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(3.88, 43.61, 1300, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(2.9, 42.7, 1344, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(2.65, 39.57, 1280, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(2.65, 39.57, 1300, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(4.1, 39.95, 1320, "Kingdom of Majorca", "vassal", "Crown of Aragon")]
    [InlineData(2.65, 39.57, 1290, "Crown of Aragon", "", "")]
    [InlineData(4.1, 39.95, 1280, "Crown of Aragon", "", "")]
    [InlineData(2.65, 39.57, 1343, "Crown of Aragon", "", "")]
    [InlineData(5.05, 44.06, 1400, "Comtat Venaissin", "vassal", "Papal States")]
    [InlineData(6.2, 48.7, 940, "Duchy of Lotharingia", "tributary", "East Francia")]
    [InlineData(6.2, 48.7, 960, "Duchy of Upper Lotharingia", "tributary", "East Francia")]
    [InlineData(5.6, 50.6, 960, "Duchy of Lower Lotharingia", "tributary", "East Francia")]
    [InlineData(5.6, 50.6, 1000, "Duchy of Lower Lotharingia", "member", "Holy Roman Empire")]
    public void LandsAreUnderTheRightOverlord(double lon, double lat, int year, string land, string kind, string overlord)
    {
        var lines = Index("borders").GetProperty("dependencies").EnumerateArray().ToList();
        var b = Assert.Single(At(lon, lat, year));
        Assert.Equal(land, b.GetProperty("name").GetString());
        var line = b.TryGetProperty("dependency", out var d) ? lines[d.GetInt32()] : (JsonElement?)null;
        Assert.Equal((kind, overlord == "" ? "" : overlord), (line?.GetProperty("class").GetString() ?? "", line?.GetProperty("overlord").GetString() ?? ""));
    }

    // Neighbors of early Rome that the source has no shape for: Ostia's coast before Ostia, Cora, Tusculum and Tibur.
    [MapTheory]
    [InlineData(12.29, 41.75, -740)]
    [InlineData(12.9, 41.7, -600)]
    [InlineData(12.71, 41.8, -450)]
    [InlineData(12.8, 41.96, -345)]
    public void LatinsAreShownAroundEarlyRome(double lon, double lat, int year) => Assert.Equal("Latins", Assert.Single(At(lon, lat, year)).GetProperty("name").GetString());

    private static readonly Lazy<JsonElement> Borders = new(() => Index("borders"));
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Dictionary<int, Geometry>> chunks = new();

    /// <summary>The shapes in one file of the map data. Each file is read once for all tests.</summary>
    private static Dictionary<int, Geometry> Shapes(int number) => chunks.GetOrAdd(number, n =>
    {
        using var chunk = JsonDocument.Parse(File.ReadAllBytes(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders", $"{n}.json")));
        return chunk.RootElement.EnumerateObject().Where(p => int.TryParse(p.Name, out _)).ToDictionary(p => int.Parse(p.Name), p => GeoJson.ToGeometry(p.Value));
    });

    private static List<JsonElement> At(double lon, double lat, int year) =>
        Borders.Value.GetProperty("borders").EnumerateArray().Where(b => !b.GetProperty("umbrella").GetBoolean() && b.GetProperty("from").GetInt32() <= year && year <= b.GetProperty("to").GetInt32())
            .Where(b => Math.Abs(b.GetProperty("label")[0].GetDouble() - lon) < 60 || b.GetProperty("name").GetString() == "Russian Empire").Where(b =>
            {
                var g = Shapes(b.GetProperty("chunk").GetInt32())[b.GetProperty("id").GetInt32()];
                return g.EnvelopeInternal.Contains(lon, lat) && NetTopologySuite.Algorithm.Locate.SimplePointInAreaLocator.Locate(new Coordinate(lon, lat), g) == Location.Interior;
            }).ToList();
}
