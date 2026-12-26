using System.Globalization;
using System.Text.Json;

namespace HistoryVisualized.Import;

/// <summary>
/// The years in which man-made lakes existed. Natural Earth gives a year for most reservoirs. data/reservoirs.csv has the others,
/// corrects wrong years, and names the natural lakes that Natural Earth calls reservoirs because a dam raised them.
/// </summary>
public static class Reservoirs
{
    public sealed record Years(int? From, int? To);

    /// <summary>The years of each man-made lake by Natural Earth's id, which is the same in its coarse and fine maps.</summary>
    public static Dictionary<long, Years> Read(JsonElement lakes, IEnumerable<string> list)
    {
        var listed = list.Skip(1).Where(l => l != "").Select(CityTables.SplitCsv).ToDictionary(
            c => long.Parse(c[0], CultureInfo.InvariantCulture),
            c => c.Length == 5 && c[4] != "" ? new Years(Year(c[2]), Year(c[3])) : throw new InvalidDataException($"reservoirs.csv: {c[1]} needs a source."));
        var result = new Dictionary<long, Years>();
        var undated = new List<string>();
        foreach (var f in lakes.EnumerateArray())
        {
            var p = f.GetProperty("properties").EnumerateObject().ToDictionary(x => x.Name.ToLowerInvariant(), x => x.Value);
            long id = p["ne_id"].GetInt64();
            if (listed.Remove(id, out var years)) result[id] = years;
            else if (result.ContainsKey(id) || p["featurecla"].GetString() != "Reservoir") continue;
            else if (p["year"].GetDouble() is > 0 and var year) result[id] = new((int)year, null);
            else undated.Add($"{id} {p["name"]}");
        }
        if (undated.Count > 0) throw new InvalidDataException($"These need a line in reservoirs.csv: {string.Join("; ", undated)}");
        if (listed.Count > 0) throw new InvalidDataException($"reservoirs.csv has ids that Natural Earth lacks: {string.Join(", ", listed.Keys)}");
        return result;
    }

    /// <summary>The years in which a reservoir appears or is gone.</summary>
    public static IEnumerable<int> ChangeYears(IEnumerable<Years> all) =>
        all.SelectMany(y => new[] { y.From, y.To + 1 }).OfType<int>().Distinct().Order();

    private static int? Year(string text) => text == "" ? null : int.Parse(text, CultureInfo.InvariantCulture);
}
