namespace HistoryVisualized.Import;

/// <summary>Historical years: negative is BCE, positive is CE, and there is no year 0.</summary>
public static class Timeline
{
    public const int FirstShown = -3400, LastShown = 2026;

    /// <summary>Cliopatria ends in 2024. States that still exist in its last year are assumed to continue unchanged.</summary>
    public static int Continue(int to, int sourceLastYear) => to == sourceLastYear ? Math.Max(to, LastShown) : to;

    public static int Next(int year) => year == -1 ? 1 : year + 1;

    public static int Previous(int year) => year == 1 ? -1 : year - 1;

    public static bool Overlaps(int fromA, int toA, int fromB, int toB) => fromA <= toB && fromB <= toA;

    /// <summary>Every year in which the set of active records differs from the year before.</summary>
    public static int[] ChangeYears(IEnumerable<(int From, int To)> ranges)
    {
        var list = ranges.ToList();
        if (list.Count == 0) return [];
        int last = list.Max(r => r.To);
        return list.SelectMany(r => new[] { r.From, Next(r.To) })
            .Select(y => y == 0 ? 1 : y)
            .Where(y => y <= last)
            .Distinct().Order().ToArray();
    }
}
