using System.Globalization;
using System.Text.Json;

namespace HistoryVisualized.Import;

/// <summary>The share of a state's people who live in big cities, from the city table and the borders of the map. It only reads them.</summary>
public static class CityShares
{
    public const int BigCity = 100_000;
    // Harbors can lie a little outside the simplified coast.
    private const double CoastTolerance = 0.25;

    public sealed record City(string Name, double Longitude, double Latitude, SortedDictionary<int, double> People);

    public static List<City> ReadCities(string file)
    {
        var cities = new Dictionary<(string, double, double), City>();
        foreach (string line in File.ReadLines(file).Skip(1))
        {
            string[] f = [.. CityTables.SplitCsv(line)];
            double x = double.Parse(f[1], CultureInfo.InvariantCulture), y = double.Parse(f[2], CultureInfo.InvariantCulture);
            if (!cities.TryGetValue((f[0], x, y), out var city)) cities[(f[0], x, y)] = city = new(f[0], x, y, []);
            city.People[int.Parse(f[3], CultureInfo.InvariantCulture)] = double.Parse(f[4], CultureInfo.InvariantCulture);
        }
        return [.. cities.Values];
    }

    /// <summary>The people of a city in a year: known, or at even growth between two known years. Never beyond the first and the last known year.</summary>
    public static double? PeopleIn(IReadOnlyDictionary<int, double> known, int year)
    {
        if (known.TryGetValue(year, out double exact)) return exact;
        int[] before = [.. known.Keys.Where(y => y < year)], after = [.. known.Keys.Where(y => y > year)];
        if (before.Length == 0 || after.Length == 0) return null;
        int a = before.Max(), b = after.Min();
        double p = known[a], q = known[b];
        return p <= 0 || q <= 0 ? null : p * Math.Pow(q / p, (year - a) / (double)(b - a));
    }

    /// <summary>The outlines of the borders with this name that were on the map in the year.</summary>
    public static List<double[][]> Outlines(string bordersFolder, string name, int year)
    {
        using var index = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(bordersFolder, "index.json")));
        var rings = new List<double[][]>();
        foreach (var border in index.RootElement.GetProperty("borders").EnumerateArray())
        {
            if (border.GetProperty("name").GetString() != name || border.GetProperty("umbrella").GetBoolean()) continue;
            if (border.GetProperty("from").GetInt32() > year || border.GetProperty("to").GetInt32() < year) continue;
            using var chunk = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(bordersFolder, border.GetProperty("chunk") + ".json")));
            var shape = chunk.RootElement.GetProperty(border.GetProperty("id").ToString());
            var parts = shape.GetProperty("coordinates").EnumerateArray();
            var polygons = shape.GetProperty("type").GetString() == "Polygon" ? [shape.GetProperty("coordinates")] : parts.ToList();
            foreach (var ring in polygons.SelectMany(p => p.EnumerateArray()))
                rings.Add([.. ring.EnumerateArray().Select(p => new[] { p[0].GetDouble(), p[1].GetDouble() })]);
        }
        return rings.Count > 0 ? rings : throw new InvalidDataException($"The map has no border called {name} in {year}.");
    }

    /// <summary>Whether a point is inside, counting holes as outside, or within a small distance of the outline.</summary>
    public static bool Holds(List<double[][]> rings, double x, double y, double tolerance = CoastTolerance)
    {
        bool inside = false;
        foreach (var ring in rings)
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                double ax = ring[i][0], ay = ring[i][1], bx = ring[j][0], by = ring[j][1];
                if (ay > y != by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
            }
        if (inside) return true;
        foreach (var ring in rings)
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                double ax = ring[i][0], ay = ring[i][1], dx = ring[j][0] - ax, dy = ring[j][1] - ay, length = dx * dx + dy * dy;
                double t = length == 0 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0, 1);
                if (Math.Pow(x - ax - t * dx, 2) + Math.Pow(y - ay - t * dy, 2) < tolerance * tolerance) return true;
            }
        return false;
    }

    /// <summary>The big cities inside the outline, largest first. A city near a land border that another outline holds is left to that one.</summary>
    public static List<(City City, double People)> BigCities(IEnumerable<City> cities, int year, List<double[][]> outline, IReadOnlyList<List<double[][]>> neighbors) =>
        [.. cities.Select(c => (City: c, People: PeopleIn(c.People, year) ?? 0)).Where(c => c.People >= BigCity && Holds(outline, c.City.Longitude, c.City.Latitude))
            .Where(c => Holds(outline, c.City.Longitude, c.City.Latitude, 0) || !neighbors.Any(n => Holds(n, c.City.Longitude, c.City.Latitude, 0)))
            .OrderByDescending(c => c.People)];
}
