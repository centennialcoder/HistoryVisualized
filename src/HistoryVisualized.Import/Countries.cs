using System.Text.RegularExpressions;

namespace HistoryVisualized.Import;

/// <summary>
/// The states that are the same country under another government or name, such as the monarchies, republics and empires of France.
/// They share one color. A line can also give a name to show on the map in place of the source's.
/// </summary>
public sealed partial class Countries
{
    private readonly Dictionary<string, (string Country, string Shown)> states = [];

    /// <summary>The countries with a color chosen by hand.</summary>
    public Dictionary<string, string> Colors { get; } = [];

    /// <summary>Colors with a plus in front, which come after the automatic ones. The other countries keep the colors they have.</summary>
    public Dictionary<string, string> LateColors { get; } = [];

    /// <summary>Countries whose color has two pluses. Their added shapes do not count as neighbors, so nobody else's color depends on them.</summary>
    public HashSet<string> Aside { get; } = [];

    /// <summary>States whose line has an equals sign before the color. They only get that color: the two sources are matched as if they were not in the list, so nobody else's color changes.</summary>
    public HashSet<string> OnlyRecolored { get; } = [];

    public IEnumerable<string> States => states.Keys;

    public static Countries Read(IEnumerable<string> lines)
    {
        var result = new Countries();
        foreach (string line in lines.Skip(1).Where(l => l != ""))
            if (CityTables.SplitCsv(line) is not [var state, var country, var shown, var color] || state == "" || country == ""
                || color != "" && (!Hex().IsMatch(color) || result.Colors.ContainsKey(country) || !(color[0] is '+' or '=' ? result.LateColors : result.Colors).TryAdd(country, color.TrimStart('=', '+'))) || !result.states.TryAdd(state, (country, shown)))
                throw new InvalidDataException($"Bad line in countries.csv: {line}");
            else
            {
                if (color.StartsWith('=')) result.OnlyRecolored.Add(state);
                if (color.TrimStart('=').StartsWith("++")) result.Aside.Add(country);
            }
        return result;
    }

    /// <summary>The country of a state, or the state itself if it is not in the list.</summary>
    public string Of(string state) => states.TryGetValue(state, out var s) ? s.Country : state;

    public string Shown(string state) => states.TryGetValue(state, out var s) && s.Shown != "" ? s.Shown : state;

    [GeneratedRegex("^=?[+]{0,2}#[0-9a-f]{6}$")]
    private static partial Regex Hex();
}
