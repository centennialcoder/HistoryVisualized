using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace HistoryVisualized.Import;

/// <summary>Puts the finished map data in one zip, with its credits, so people can run the map without importing anything.</summary>
public static class DataPacker
{
    // The map does not start, or shows gaps, without any one of these.
    private static readonly string[] Needed =
    [
        "sources.json", "borders/index.json", "cities/credits.json", "cities/places.json", "provinces/index.json",
        "cities/others.json", "base/ocean-10m.json", "base/lake-years.json", "base/river-names.json", "relief/0/0/0.webp",
    ];

    public static void Run(string data, string zip)
    {
        if (Needed.Where(n => !File.Exists(Path.Combine(data, n))).ToArray() is { Length: > 0 } missing)
            throw new InvalidOperationException($"Run the importer first. Missing: {string.Join(", ", missing)}");

        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        string part = zip + ".part";
        using (var archive = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
        {
            using (var text = new StreamWriter(archive.CreateEntry("data/CREDITS.txt").Open(), new UTF8Encoding(false)))
                text.Write(Credits(data));
            foreach (string file in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                archive.CreateEntryFromFile(file, "data/" + Path.GetRelativePath(data, file).Replace('\\', '/'), CompressionLevel.Optimal);
        }
        File.Move(part, zip, overwrite: true);
        Console.WriteLine($"{zip}: {new FileInfo(zip).Length / 1e6:F0} MB");
    }

    /// <summary>The same credits as the map's "Sources and licenses" window.</summary>
    public static string Credits(string data)
    {
        var text = new StringBuilder("Map data for HistoryVisualized\n\nKeep these credits with the data, and with anything made from it.\n");
        using var sources = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, "sources.json")));
        foreach (var s in sources.RootElement.EnumerateArray())
        {
            string Text(string name) => s.GetProperty(name).GetString()!;
            text.Append($"\n{Text("attribution")}.\n  Source: {Text("url")} (version: {Text("version")})\n  License: {Text("license")}, {Text("licenseUrl")}\n");
            if (Text("id") != Sources.OpenHistoricalMap.Id) continue;
            using var borders = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, "borders", "index.json")));
            using var cities = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, "cities", "credits.json")));
            using var provinces = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, "provinces", "index.json")));
            var credits = borders.RootElement.GetProperty("detailedCredits").EnumerateArray().Concat(cities.RootElement.EnumerateArray()).Concat(provinces.RootElement.GetProperty("credits").EnumerateArray())
                .Select(c => c.GetString()!).Distinct().ToList();
            if (credits.Count == 0) continue;
            text.Append("  Some of its border lines and cities are CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/,\n  border lines simplified here), credited to:\n");
            foreach (string credit in credits) text.Append($"  - {credit}\n");
        }
        return text.ToString();
    }
}
