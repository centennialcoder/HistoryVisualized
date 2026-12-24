using System.Text.RegularExpressions;

namespace HistoryVisualized.Import;

/// <summary>
/// Works out the license of one OpenHistoricalMap element from its tags. OHM data is CC0 unless tagged otherwise,
/// but some elements were copied from OpenStreetMap, whose share-alike license this project avoids.
/// </summary>
public static partial class OhmLicense
{
    private static readonly string[] LicenseKeys = ["license", "licence", "source:license", "source:licence"];

    private static readonly Dictionary<string, string> Known = new()
    {
        ["cc0"] = "CC0-1.0", ["cc010"] = "CC0-1.0",
        ["publicdomain"] = "Public-Domain",
        ["ccby40"] = "CC-BY-4.0", ["creativecommonsby40international"] = "CC-BY-4.0",
    };

    /// <summary>The license, or null with the reason why the element must not be used.</summary>
    public static (string? License, string? Refusal) Resolve(
        IReadOnlyDictionary<string, string> tags, CommonsLicenses commons)
    {
        var (license, refusal) = FromTags(tags);
        if (license is null) return (null, refusal);
        foreach (var (key, value) in tags.Where(t => IsSourceKey(t.Key)))
            foreach (string file in CommonsLicenses.FilesIn(value))
            {
                string? found = commons[file];
                if (found is null || !Known.TryGetValue(Compact(found), out var map))
                    return (null, $"based on a Wikimedia map with license '{found ?? "unknown, run the commons step"}'");
                if (map == "CC-BY-4.0") license = map; // a free map leaves the entry's own license as it is
            }
        return (license, null);
    }

    public static bool IsSourceKey(string key) => key.StartsWith("source") || key == "attribution";

    private static string Compact(string text) => new(text.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    private static (string? License, string? Refusal) FromTags(IReadOnlyDictionary<string, string> tags)
    {
        string? result = null;
        foreach (string key in LicenseKeys)
        {
            if (!tags.TryGetValue(key, out var text) || string.IsNullOrWhiteSpace(text)) continue;
            if (!Known.TryGetValue(Compact(text), out var license) || !Sources.IsAllowed(license))
                return (null, $"license '{text.Trim()}'");
            result = Strictest(result, license);
        }
        if (result is not null) return (result, null);
        foreach (var (key, value) in tags)
            if (IsSourceKey(key) && OpenStreetMap().IsMatch(value))
                return (null, "copied from OpenStreetMap without a license tag");
        return ("CC0-1.0", null);
    }

    public static string Strictest(string? a, string b) => a == "CC-BY-4.0" || b == "CC-BY-4.0" ? "CC-BY-4.0" : b;

    [GeneratedRegex(@"openstreetmap|(?<![a-z])osm(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex OpenStreetMap();
}
