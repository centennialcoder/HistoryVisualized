using HistoryVisualized.Import;

namespace HistoryVisualized.Tests;

public class EconomyTests
{
    private static readonly Dictionary<string, Economy.Citation> Works = Economy.ReadCitations([Economy.CitationHeader, "book,,,,A Book,https://example.org"]);
    private static List<Economy.Measurement> Read(params string[] lines) => Economy.ReadFigures([Economy.FigureHeader, .. lines.Select(l => l + ",,")], Works, new HashSet<string> { "A" });
    private static Maddison.Row Row(params string[] cells)
    {
        var row = new Maddison.Row();
        for (int i = 0; i < cells.Length; i++) if (cells[i] != "") row[((char)('A' + i)).ToString()] = cells[i];
        return row;
    }

    [Fact]
    public void AFigureIsRead()
    {
        var figure = Assert.Single(Read("A,-100,5.5,4,6,estimate,book"));
        Assert.Equal((-100, 5.5, 4.0, 6.0, "book"), (figure.Year, figure.Value, figure.Low!.Value, figure.High!.Value, Assert.Single(figure.Citations)));
    }

    [Theory]
    [InlineData("A,1900,5,,,estimate,")]
    [InlineData("A,1900,5,,,estimate,rumor")]
    [InlineData("A,1900,5,,,estimate,book;rumor")]
    [InlineData("A,1900,5,,,guess,book")]
    [InlineData("A,1900,,,,estimate,book")]
    [InlineData("A,1900,-5,,,estimate,book")]
    [InlineData("A,1900,5,6,7,estimate,book")]
    [InlineData("A,0,5,,,estimate,book")]
    [InlineData("B,1900,5,,,estimate,book")]
    [InlineData("A,1900,5,estimate,book")]
    public void ABadFigureStopsTheImport(string line) => Assert.Throws<InvalidDataException>(() => Read(line));

    [Fact]
    public void ATerritoryHasOneFigureAYear() => Assert.Throws<InvalidDataException>(() => Read("A,1900,5,,,estimate,book", "A,1900,6,,,estimate,book"));

    [Fact]
    public void ACitationNeedsATextAndALink()
    {
        Assert.Throws<InvalidDataException>(() => Economy.ReadCitations([Economy.CitationHeader, "book,,,,,https://example.org"]));
        Assert.Throws<InvalidDataException>(() => Economy.ReadCitations([Economy.CitationHeader, "book,,,,A Book,"]));
    }

    [Fact]
    public void WhatIsWrittenCanBeReadBack()
    {
        var work = new Economy.Citation("w", "A", "1820, 1870", "", "Smith, \"A\nBook\"", "https://example.org");
        Assert.Equal("Smith, 'A Book'", Economy.ReadCitations(Economy.Write([work]))["w"].Text);
        var figure = new Economy.Measurement("A", 1900, 1234567.5, null, 2e6, "count", ["book"], "francs", "Budget, with loans");
        var back = Assert.Single(Economy.ReadFigures(Economy.Write([figure]), Works, new HashSet<string> { "A" }));
        Assert.Equal((figure.Value, figure.Low, figure.High, figure.Kind, figure.Unit, figure.Note), (back.Value, back.Low, back.High, back.Kind, back.Unit, back.Note));
    }

    [Fact]
    public void TwoListsOfWorksCanBeJoined()
    {
        string[] byImport = [Economy.CitationHeader, "a,,,,A Book,https://example.org"], byHand = [Economy.CitationHeader, "b,,,,Another,https://example.org"];
        Assert.Equal(["a", "b"], Economy.ReadCitations(byImport.Concat(byHand)).Keys);
        Assert.Throws<InvalidDataException>(() => Economy.ReadCitations(byImport.Concat(byImport)));
    }

    [Theory]
    [InlineData("1", 1, 1, "")]
    [InlineData("1500- 1846", 1500, 1846, "")]
    [InlineData("1913-50", 1913, 1950, "")]
    [InlineData("1861-1938/9", 1861, 1939, "")]
    [InlineData("1938/9-1950", 1938, 1950, "")]
    [InlineData("1252–1700 (England)", 1252, 1700, "England")]
    [InlineData("1991 -", 1991, int.MaxValue, "")]
    public void TheYearsOfAWorkAreRead(string text, int from, int to, string part)
    {
        var (spans, found) = Maddison.ReadYears(text);
        Assert.Equal((from, to), Assert.Single(spans));
        Assert.Equal(part, found);
    }

    [Fact]
    public void SeparateYearsAreNotASpan()
    {
        Assert.Equal([(1820, 1820), (1870, 1870)], Maddison.ReadYears("182, 1870").Spans);
        Assert.Equal([(1915, 1919), (1949, 1949)], Maddison.ReadYears("1915-1919 & 1949").Spans);
        Assert.Throws<FormatException>(() => Maddison.ReadYears("about 1900"));
    }

    [Fact]
    public void EachFigureCitesThePapersOfItsCountryAndYear()
    {
        Maddison.Row[] newer = [Row("ISO code", "Country", "Source"), Row("AAA", "Land"), Row("", "1500-1700 (Province)", "New paper"), Row("", "1800-1850", "Newer paper"), Row("Population sources"), Row("", "1900", "Not of this land")];
        Maddison.Row[] older = [Row("ISO code", "Country", "Source"), Row("AAA", "Land"), Row("", "1800-1900", "Old paper")];
        Maddison.Row[] head = [Row("", "Land"), Row("", "Region"), Row("year", "AAA")];
        string[] years = ["1600", "1820", "1880", "1950", "2010"];
        var result = Maddison.Import(newer, older, [.. head, .. years.Append("1120").Select(y => Row(y, "1000.04"))], [.. head, .. years.Select(y => Row(y, "2"))],
            [Row("countrycode"), .. years.Select(y => Row("AAA", "Land", "Region", y, "1000.04", "2"))]);

        Assert.Equal(["mpd:AAA:a1", "mpd:AAA:a2", "mpd:AAA:b1", "mpd", "mpd-recent"], result.PerPerson.Select(f => string.Join(';', f.Citations)));
        Assert.Equal(["mpd:AAA 1120"], result.Differing);
        Assert.All(result.Population, f => Assert.Equal(2000, f.Value));
        // 1600 is a province only, so its income is not multiplied by the people of the whole land.
        Assert.Equal([(1820, 2000000.0), (1880, 2000000.0), (1950, 2000000.0), (2010, 2000000.0)], result.Gdp.Select(f => (f.Year, f.Value)));
        Assert.Equal(["mpd-recent", "mpd-population"], result.Gdp[^1].Citations);
    }

    [Fact]
    public void EveryFigureInTheRepositoryHasASource()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "HistoryVisualized.slnx"))) root = Path.GetDirectoryName(root)!;
        string folder = Path.Combine(root, "data", "economy");
        var citations = Economy.ReadAllCitations(folder);
        var territories = File.ReadLines(Path.Combine(folder, "territories.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)[0]).ToHashSet();
        var measures = File.ReadLines(Path.Combine(folder, "measures.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)[0]).ToHashSet();
        string[] files = Directory.GetFiles(Path.Combine(folder, "figures"), "*.csv");
        Assert.NotEmpty(files);
        Assert.All(files, f =>
        {
            Assert.Contains(Path.GetFileNameWithoutExtension(f), measures);
            var figures = Economy.ReadFigures(File.ReadLines(f), citations, territories);
            Assert.NotEmpty(figures);
            // A sum of money or tonnage means nothing without its currency or kind of ton.
            if (Path.GetFileNameWithoutExtension(f) is "state-revenue" or "state-spending" or "shipbuilding") Assert.DoesNotContain(figures, x => x.Unit == "");
        });
    }
}
