namespace HistoryVisualized.Import;

/// <summary>
/// Converts OpenHistoricalMap dates to whole years. The map shows each year as it stood on 1 July, so two borders that
/// meet in the middle of a year never overlap. Negative years are read as plain BCE years, which is how the
/// Roman borders are entered (-0146 is the fall of Carthage, 146 BCE), not as astronomical years.
/// </summary>
public static class OhmDate
{
    public static int FirstYear(string start)
    {
        var (year, month, _) = Parse(start);
        return month is null or < 7 || IsJulyFirst(start) ? year : Timeline.Next(year);
    }

    /// <summary>An end given only as a year counts as the last year. OHM entries mostly start the successor a year later.</summary>
    public static int LastYear(string? end, int lastYear)
    {
        if (string.IsNullOrEmpty(end)) return lastYear;
        var (year, month, _) = Parse(end);
        return Math.Min(lastYear, month is null || month >= 7 && !IsJulyFirst(end) ? year : Timeline.Previous(year));
    }

    private static bool IsJulyFirst(string text) => Parse(text) is (_, 7, null or 1);

    private static (int Year, int? Month, int? Day) Parse(string text)
    {
        bool bce = text.StartsWith('-');
        var parts = text.TrimStart('-').Split('-');
        int year = int.Parse(parts[0]);
        return (bce ? -Math.Max(1, year) : Math.Max(1, year),
            parts.Length > 1 ? int.Parse(parts[1]) : null, parts.Length > 2 ? int.Parse(parts[2]) : null);
    }

    public static bool IsValid(string? text) =>
        text is not null && System.Text.RegularExpressions.Regex.IsMatch(text, @"^-?\d{1,4}(-\d{2}){0,2}$");
}
