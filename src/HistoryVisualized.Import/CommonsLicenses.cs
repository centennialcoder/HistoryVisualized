using System.Text.Json;
using System.Text.RegularExpressions;

namespace HistoryVisualized.Import;

/// <summary>
/// Licenses of the Wikimedia Commons maps that OpenHistoricalMap entries name as their source. A border traced from a
/// share-alike map may itself be share-alike, whatever OpenHistoricalMap says, so such borders are refused.
/// The answers are kept in data/commons-licenses.json, so a normal import needs no internet access.
/// </summary>
public sealed partial class CommonsLicenses(IReadOnlyDictionary<string, string> licenses)
{
    public const string NotFound = "not found";

    public static CommonsLicenses Load(string path) =>
        new(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(path))!);

    /// <summary>File names in a source text, written the way Commons writes titles.</summary>
    public static IEnumerable<string> FilesIn(string text) => FileLink().Matches(text).Select(m =>
    {
        string name = Uri.UnescapeDataString(m.Groups[1].Value).Replace('_', ' ').Trim();
        return char.ToUpperInvariant(name[0]) + name[1..];
    }).Distinct();

    public string? this[string file] => licenses.GetValueOrDefault(file);

    /// <summary>Asks Wikimedia Commons about every map named in the downloaded OpenHistoricalMap files.</summary>
    public static async Task Update(IEnumerable<string> ohmFiles, string output)
    {
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string path in ohmFiles)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            foreach (var e in doc.RootElement.GetProperty("elements").EnumerateArray())
                if (e.TryGetProperty("tags", out var tags))
                    foreach (var tag in tags.EnumerateObject().Where(t => OhmLicense.IsSourceKey(t.Name)))
                        files.UnionWith(FilesIn(tag.Value.GetString()!));
        }

        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HistoryVisualized-importer/1.0");
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string[] batch in files.Chunk(40))
        {
            using var reply = JsonDocument.Parse(await http.GetStringAsync(
                "https://commons.wikimedia.org/w/api.php?action=query&format=json&formatversion=2&prop=imageinfo"
                + "&iiprop=extmetadata&iiextmetadatafilter=LicenseShortName&titles="
                + Uri.EscapeDataString(string.Join("|", batch.Select(f => "File:" + f)))));
            foreach (string file in batch) found[file] = NotFound;
            foreach (var page in reply.RootElement.GetProperty("query").GetProperty("pages").EnumerateArray())
                if (page.TryGetProperty("imageinfo", out var info) && info[0].TryGetProperty("extmetadata", out var data)
                    && data.TryGetProperty("LicenseShortName", out var license))
                    found[page.GetProperty("title").GetString()!["File:".Length..]] = license.GetProperty("value").GetString()!;
        }
        File.WriteAllText(output, JsonSerializer.Serialize(found,
            new JsonSerializerOptions(BorderImporter.Json) { WriteIndented = true }) + "\n");
        Console.WriteLine($"commons: {found.Count} maps, " + string.Join(", ", found.GroupBy(f => f.Value).Select(g => $"{g.Count()} {g.Key}")));
    }

    [GeneratedRegex(@"(?:File:|commons/(?:thumb/)?[0-9a-f]/[0-9a-f]{2}/)([^\s;/""]+?\.(?:jpe?g|png|svg|gif|tiff?|pdf|webp))", RegexOptions.IgnoreCase)]
    private static partial Regex FileLink();
}
