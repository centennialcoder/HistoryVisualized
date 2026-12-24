namespace HistoryVisualized.Import;

/// <summary>
/// Gives each polity one color for its whole history, kept distinct from the polities
/// that existed nearby at the same time.
/// </summary>
public static class Palette
{
    public readonly record struct Area(int Key, int From, int To, double West, double South, double East, double North);

    public static readonly string[] Colors = Build();

    private static string[] Build()
    {
        var colors = new List<string>();
        for (int h = 0; h < 14; h++)
            foreach (var (s, l) in new[] { (0.62, 0.45), (0.50, 0.66) })
                colors.Add(ToHex(FromHsl(h * 360.0 / 14 + (l > 0.5 ? 12 : 0), s, l)));
        return [.. colors];
    }

    public static string[] Assign(int keyCount, IReadOnlyList<Area> areas, double margin = 0.5)
    {
        // For each key: its neighbors, and for how many years they were neighbors.
        var neighbors = new Dictionary<int, double>[keyCount];
        for (int i = 0; i < keyCount; i++) neighbors[i] = [];
        var weight = new double[keyCount];
        var sorted = areas.OrderBy(a => a.From).ToArray();
        for (int i = 0; i < sorted.Length; i++)
        {
            var a = sorted[i];
            weight[a.Key] += (a.East - a.West) * (a.North - a.South) * (a.To - a.From + 1);
            for (int j = i + 1; j < sorted.Length && sorted[j].From <= a.To; j++)
            {
                var b = sorted[j];
                if (a.Key == b.Key || a.West - margin > b.East || b.West - margin > a.East
                    || a.South - margin > b.North || b.South - margin > a.North) continue;
                int years = Math.Min(a.To, b.To) - b.From + 1;
                neighbors[a.Key][b.Key] = neighbors[a.Key].GetValueOrDefault(b.Key) + years;
                neighbors[b.Key][a.Key] = neighbors[b.Key].GetValueOrDefault(a.Key) + years;
            }
        }

        var rgb = Colors.Select(Parse).ToArray();
        var chosen = Enumerable.Repeat(-1, keyCount).ToArray();
        foreach (int key in Enumerable.Range(0, keyCount).OrderByDescending(k => weight[k]).ThenBy(k => k))
        {
            // Lowest total closeness to the neighbors that already have a color.
            var cost = new double[rgb.Length];
            foreach (var (n, years) in neighbors[key])
                if (chosen[n] >= 0)
                    for (int c = 0; c < rgb.Length; c++)
                        cost[c] += Math.Sqrt(years) / (1 + Math.Pow(Distance(rgb[c], rgb[chosen[n]]) / 25, 2));
            int start = key * 11 % rgb.Length, best = start;
            for (int k = 1; k < rgb.Length; k++)
            {
                int c = (start + k) % rgb.Length;
                if (cost[c] < cost[best]) best = c;
            }
            chosen[key] = best;
        }
        return chosen.Select(c => Colors[c]).ToArray();
    }

    private static double Distance((int R, int G, int B) a, (int R, int G, int B) b) =>
        Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));

    private static (int R, int G, int B) Parse(string hex) =>
        (Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16));

    private static string ToHex((double R, double G, double B) c) =>
        $"#{(int)Math.Round(c.R * 255):x2}{(int)Math.Round(c.G * 255):x2}{(int)Math.Round(c.B * 255):x2}";

    private static (double R, double G, double B) FromHsl(double h, double s, double l)
    {
        double F(double n)
        {
            double k = (n + h / 30) % 12;
            return l - s * Math.Min(l, 1 - l) * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1));
        }
        return (F(0), F(8), F(4));
    }
}
