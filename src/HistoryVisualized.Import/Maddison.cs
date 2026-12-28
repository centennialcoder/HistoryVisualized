using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using static HistoryVisualized.Import.Economy;

namespace HistoryVisualized.Import;

/// <summary>
/// Reads population and GDP per person from the Maddison Project Database 2023 (CC BY 4.0).
/// Its terms ask every map or chart to cite the original papers, so each figure gets the papers that the workbook lists for its country and year.
/// </summary>
public static partial class Maddison
{
    public const string Url = "https://doi.org/10.34894/INZBF2", Database = "mpd", Recent = "mpd-recent", RecentPeople = "mpd-population";

    /// <param name="Differing">Figures that two sheets of the workbook give for different years. They are left out.</param>
    public sealed record Result(List<Citation> Citations, List<Measurement> Population, List<Measurement> PerPerson, List<Measurement> Gdp, List<string> Differing);

    /// <summary>One row of a sheet, from column letter to text.</summary>
    public sealed class Row : Dictionary<string, string>
    {
        public string Text(string column) => TryGetValue(column, out string? text) ? text.Trim() : "";
    }

    public static void Run(string workbook, string folder)
    {
        var sheets = ReadWorkbook(workbook);
        var result = Import(sheets["Sources"], sheets["Maddison original sources"], sheets["GDPpc"], sheets["Population"], sheets["Full data"]);
        string figures = Path.Combine(folder, "figures");
        Directory.CreateDirectory(figures);
        Save(Path.Combine(folder, "citations.csv"), Write(result.Citations));
        Save(Path.Combine(figures, "population.csv"), Write(result.Population));
        Save(Path.Combine(figures, "gdp-per-capita.csv"), Write(result.PerPerson));
        Save(Path.Combine(figures, "gdp.csv"), Write(result.Gdp));

        // Read everything back, so that a figure without a source stops the import.
        var citations = ReadAllCitations(folder);
        var territories = File.ReadLines(Path.Combine(folder, "territories.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)[0]).ToHashSet();
        foreach (string file in Directory.EnumerateFiles(figures, "*.csv").Order(StringComparer.Ordinal))
            Console.WriteLine($"{Path.GetFileName(file)}: {ReadFigures(File.ReadLines(file), citations, territories).Count} figures");
        Console.WriteLine($"{citations.Count} citations; {result.PerPerson.Count(f => f.Citations is [Database])} figures of GDP per person have no paper of their own in the workbook");
        foreach (string figure in result.Differing) Console.WriteLine($"left out, the sheets disagree on the year: {figure}");
    }

    private static void Save(string file, IEnumerable<string> lines) => File.WriteAllText(file, string.Join('\n', lines) + "\n");

    public static Result Import(IReadOnlyList<Row> sources, IReadOnlyList<Row> original, IReadOnlyList<Row> perPersonSheet, IReadOnlyList<Row> populationSheet, IReadOnlyList<Row> full)
    {
        const string group = "Total Economy Database of the Conference Board for all countries in it; otherwise UN national accounts statistics, as given by the Maddison Project Database 2023";
        List<Citation> citations =
        [
            new(Database, "", "", "", "Bolt, Jutta and Jan Luiten van Zanden (2024), 'Maddison style estimates of the evolution of the world economy: A new 2023 update', Journal of Economic Surveys, 1–41. DOI: 10.1111/joes.12618", Url),
            new(Recent, "", "2008-2022", "", group, Url),
            new(RecentPeople, "", "1990-2022", "", group, Url),
        ];
        // The newer list replaces Maddison's own of 2010 wherever it covers a year.
        var newer = ReadSources(sources, "a").ToLookup(s => s.Citation.Territory);
        var older = ReadSources(original, "b").ToLookup(s => s.Citation.Territory);
        citations.AddRange(newer.Concat(older).SelectMany(g => g).Select(s => s.Citation));
        var parts = citations.Where(c => c.Part != "").Select(c => c.Id).ToHashSet();

        List<string> Papers(string territory, int year)
        {
            var found = newer[territory].Where(s => s.Covers(year)).Select(s => s.Citation.Id).ToList();
            if (found.Count == 0 && year < 2008) found = older[territory].Where(s => s.Covers(year)).Select(s => s.Citation.Id).ToList();
            if (year >= 2008) found.Add(Recent);
            return found.Count > 0 ? found : [Database];
        }

        var long1 = full.Skip(1).Where(r => r.Text("E") != "").Select(r => (Name(r.Text("A")), Year(r.Text("D")))).ToHashSet();
        var perPerson = new List<Measurement>();
        var differing = new List<string>();
        foreach (var (territory, year, value) in Cells(perPersonSheet))
            if (long1.Contains((territory, year))) perPerson.Add(new(territory, year, Math.Round(value, 1), null, null, "estimate", Papers(territory, year)));
            else differing.Add($"{territory} {year}");

        var population = Cells(populationSheet).Select(c => new Measurement(c.Territory, c.Year, Math.Round(c.Value * 1000), null, null, "estimate",
            [c.Year >= 1990 ? RecentPeople : Database])).ToList();

        // GDP is only worked out where both numbers stand for the same land: England's income times the people of the whole kingdom would be wrong.
        var people = population.ToDictionary(f => (f.Territory, f.Year));
        var gdp = perPerson.Where(f => !f.Citations.Any(parts.Contains) && people.ContainsKey((f.Territory, f.Year))).Select(f =>
        {
            var other = people[(f.Territory, f.Year)];
            return f with { Value = Math.Round(f.Value * other.Value), Citations = [.. f.Citations.Union(other.Citations)] };
        }).ToList();
        return new(citations, population, perPerson, gdp, differing);
    }

    private static string Name(string code) => "mpd:" + (code == "DEN" ? "DNK" : code); // one list calls Denmark DEN
    private static int Year(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>The figures of a sheet with one column per country: codes in the third row, years in column A.</summary>
    private static IEnumerable<(string Territory, int Year, double Value)> Cells(IReadOnlyList<Row> sheet)
    {
        var codes = sheet[2];
        foreach (var row in sheet.Skip(3).Where(r => r.Text("A") != ""))
            foreach (var (column, text) in row)
                if (column != "A" && text != "" && codes.Text(column) is { Length: > 0 } code)
                    yield return (Name(code), Year(row.Text("A")), double.Parse(text, CultureInfo.InvariantCulture));
    }

    public sealed record Source(Citation Citation, IReadOnlyList<(int From, int To)> Spans)
    {
        public bool Covers(int year) => Spans.Any(s => s.From <= year && year <= s.To);
    }

    /// <summary>A list of sources: a line with a country's code, then a line for each of its works with the years it covers.</summary>
    public static List<Source> ReadSources(IReadOnlyList<Row> sheet, string mark)
    {
        var found = new List<Source>();
        string territory = "";
        int number = 0;
        foreach (var row in sheet)
        {
            if (row.Text("A") is { Length: > 0 } code) { territory = CountryCode().IsMatch(code) && row.Text("C") == "" ? Name(code) : ""; number = 0; }
            else if (territory != "" && row.Text("B") != "" && row.Text("C") != "")
            {
                var (spans, part) = ReadYears(row.Text("B"));
                found.Add(new(new($"{territory}:{mark}{++number}", territory, row.Text("B"), part, row.Text("C"), Url), spans));
            }
        }
        return found;
    }

    /// <summary>Reads years such as "1", "1500- 1846", "1913-50", "1861-1938/9", "1820, 1870", "1991 -" and "1252–1700 (England)".</summary>
    public static (List<(int From, int To)> Spans, string Part) ReadYears(string text)
    {
        string part = Bracket().Match(text).Groups[1].Value;
        var spans = new List<(int, int)>();
        foreach (string piece in Bracket().Replace(text, "").Split(',', '&'))
        {
            if (Span().Match(piece) is not { Success: true } m) throw new FormatException($"Cannot read the years '{text}'.");
            int from = Year(m.Groups["from"].Value);
            if (from == 182) from = 1820; // a slip in the list: "182, 1870" for Turkey
            string to = m.Groups["to"].Value;
            int last = !m.Groups["dash"].Success ? from : to == "" ? int.MaxValue : to.Length == 2 && from > 99 ? from / 100 * 100 + Year(to) : Year(to);
            if (m.Groups["next"].Success) last++; // "1938/9" as an end is the year 1939
            if (last < from) throw new FormatException($"The years '{text}' run backward.");
            spans.Add((from, last));
        }
        return (spans, part);
    }

    [GeneratedRegex(@"\s*\(([^)]*)\)\s*")] private static partial Regex Bracket();
    [GeneratedRegex(@"^\s*(?<from>\d{1,4})(/\d)?\s*((?<dash>[-–])\s*(?<to>(\d{4}|\d{2})?)(?<next>/\d)?\s*)?$")] private static partial Regex Span();
    [GeneratedRegex("^[A-Z]{3}$")] private static partial Regex CountryCode();
    [GeneratedRegex("^[A-Z]+")] private static partial Regex Letters();

    /// <summary>The sheets of an Excel workbook as text, by name.</summary>
    public static Dictionary<string, List<Row>> ReadWorkbook(string file)
    {
        XNamespace n = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var zip = ZipFile.OpenRead(file);
        XElement Load(string path)
        {
            using var stream = (zip.GetEntry(path) ?? throw new InvalidDataException($"The workbook has no {path}.")).Open();
            return XElement.Load(stream);
        }
        string[] shared = [.. Load("xl/sharedStrings.xml").Elements(n + "si").Select(s => string.Concat(s.Descendants(n + "t").Select(t => t.Value)))];
        var files = Load("xl/_rels/workbook.xml.rels").Elements().ToDictionary(e => (string)e.Attribute("Id")!, e => (string)e.Attribute("Target")!);
        return Load("xl/workbook.xml").Descendants(n + "sheet").ToDictionary(s => (string)s.Attribute("name")!, s =>
            Load("xl/" + files[(string)s.Attribute(r + "id")!]).Descendants(n + "row").Select(line =>
            {
                var row = new Row();
                foreach (var cell in line.Elements(n + "c"))
                    if (cell.Element(n + "v")?.Value is { } value)
                        row[Letters().Match((string)cell.Attribute("r")!).Value] = (string?)cell.Attribute("t") == "s" ? shared[int.Parse(value, CultureInfo.InvariantCulture)] : value;
                return row;
            }).ToList());
    }
}
