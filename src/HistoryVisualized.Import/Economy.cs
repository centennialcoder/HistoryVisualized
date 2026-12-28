using System.Globalization;

namespace HistoryVisualized.Import;

/// <summary>
/// Economic figures of territories, such as GDP per person. They are kept apart from the map: a territory is what the source means by it,
/// which is often a country of today and not a state on the map.
/// </summary>
public static class Economy
{
    /// <param name="Years">The years as the source wrote them. They can name a smaller area, such as "1252–1700 (England)".</param>
    /// <param name="Part">The smaller area that the figures really stand for, or empty.</param>
    public sealed record Citation(string Id, string Territory, string Years, string Part, string Text, string Url);

    /// <param name="Citations">Ids of the works that the figure comes from. Never empty.</param>
    /// <param name="Unit">The unit, such as a currency, or empty for the unit of the measure.</param>
    /// <param name="Note">What the figure covers, if that needs saying, such as a budget year or loans that are included.</param>
    public sealed record Measurement(string Territory, int Year, double Value, double? Low, double? High, string Kind, IReadOnlyList<string> Citations, string Unit = "", string Note = "");

    public const string CitationHeader = "id,territory,years,part,citation,url", FigureHeader = "territory,year,value,low,high,kind,citations,unit,note";

    public static IEnumerable<string> Write(IEnumerable<Citation> citations) =>
        citations.Select(c => Line(c.Id, c.Territory, c.Years, c.Part, c.Text, c.Url)).Prepend(CitationHeader);

    public static IEnumerable<string> Write(IEnumerable<Measurement> figures) =>
        figures.OrderBy(f => f.Territory, StringComparer.Ordinal).ThenBy(f => f.Year).Select(f => Line(f.Territory, Text(f.Year), Text(f.Value),
            f.Low is { } low ? Text(low) : "", f.High is { } high ? Text(high) : "", f.Kind, string.Join(';', f.Citations), f.Unit, f.Note)).Prepend(FigureHeader);

    public static Dictionary<string, Citation> ReadCitations(IEnumerable<string> lines)
    {
        var found = new Dictionary<string, Citation>();
        foreach (string line in Body(lines, CitationHeader))
        {
            if (CityTables.SplitCsv(line) is not [var id, var territory, var years, var part, var text, var url] || id == "" || text == "" || !url.StartsWith("https://"))
                throw new InvalidDataException($"A citation needs an id, a text and a link: {line}");
            if (!found.TryAdd(id, new(id, territory, years, part, text, url))) throw new InvalidDataException($"Two citations are called {id}.");
        }
        return found;
    }

    /// <summary>The works of a folder: those that an import wrote and those that were entered by hand.</summary>
    public static Dictionary<string, Citation> ReadAllCitations(string folder) =>
        ReadCitations(File.ReadLines(Path.Combine(folder, "citations.csv")).Concat(File.ReadLines(Path.Combine(folder, "citations-by-hand.csv"))));

    /// <summary>Reads figures, and stops at one without a known source, a known territory or a sensible value.</summary>
    public static List<Measurement> ReadFigures(IEnumerable<string> lines, IReadOnlyDictionary<string, Citation> citations, IReadOnlySet<string> territories)
    {
        var found = new List<Measurement>();
        var seen = new HashSet<(string, int)>();
        foreach (string line in Body(lines, FigureHeader))
        {
            InvalidDataException Bad(string why) => new($"{why}: {line}");
            if (CityTables.SplitCsv(line) is not [var territory, var yearText, var valueText, var lowText, var highText, var kind, var cited, var unit, var note]) throw Bad("A figure needs nine fields");
            if (!territories.Contains(territory)) throw Bad("Unknown territory");
            if (!int.TryParse(yearText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int year) || year == 0) throw Bad("Not a year");
            double value = Number(valueText) ?? throw Bad("Not a value");
            double? low = lowText == "" ? null : Number(lowText) ?? throw Bad("Not a value"), high = highText == "" ? null : Number(highText) ?? throw Bad("Not a value");
            if (value < 0 || low > value || high < value) throw Bad("The value is negative or outside its own range");
            if (kind is not ("count" or "estimate")) throw Bad("The kind must be count or estimate");
            string[] ids = cited.Split(';', StringSplitOptions.RemoveEmptyEntries);
            if (ids.Length == 0) throw Bad("A figure needs a source");
            if (ids.FirstOrDefault(i => !citations.ContainsKey(i)) is { } unknown) throw Bad($"Unknown source {unknown}");
            if (!seen.Add((territory, year))) throw Bad("Two figures for the same territory and year");
            found.Add(new(territory, year, value, low, high, kind, ids, unit, note));
        }
        return found;
    }

    private static IEnumerable<string> Body(IEnumerable<string> lines, string header)
    {
        bool first = true;
        foreach (string line in lines)
        {
            if (first && line != header) throw new InvalidDataException($"The first line must be: {header}");
            if (!first && line != "" && line != header) yield return line; // a second header starts the next of two joined files
            first = false;
        }
    }

    private static double? Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);

    // SplitCsv knows no quotes inside a field and no line breaks, so both are replaced.
    private static string Line(params string[] fields) => string.Join(',', fields.Select(f =>
    {
        string text = string.Join(' ', f.Replace('"', '\'').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Contains(',') ? $"\"{text}\"" : text;
    }));
}
