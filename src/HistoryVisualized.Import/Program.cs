using System.Diagnostics;
using System.Text.Json;
using HistoryVisualized.Import;

// Usage: HistoryVisualized.Import [borders] [cities] [base] [relief]   (no names = everything)
//        HistoryVisualized.Import commons   (after fetching new OpenHistoricalMap data: looks up the maps it cites)
string root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "HistoryVisualized.slnx")))
    root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("Run this from inside the repository.");
string raw = Path.Combine(root, "data", "raw");
string data = Path.Combine(root, "src", "HistoryVisualized.Web", "wwwroot", "data");

string ohm = Path.Combine(raw, "openhistoricalmap");
string commonsFile = Path.Combine(root, "data", "commons-licenses.json");

if (args is ["commons"])
{
    await CommonsLicenses.Update([Path.Combine(ohm, "central-europe.json"), Path.Combine(ohm, "cities.json")], commonsFile);
    return 0;
}

var steps = new Dictionary<string, Action>
{
    ["borders"] = () => BorderImporter.Run(Path.Combine(raw, "cliopatria", "cliopatria.geojson"),
        Path.Combine(ohm, "central-europe.json"), CommonsLicenses.Load(commonsFile), Path.Combine(data, "borders"), Path.Combine(data, "ohm")),
    ["cities"] = () => OhmImporter.RunCities(Path.Combine(ohm, "cities.json"), CommonsLicenses.Load(commonsFile), Path.Combine(data, "ohm"), -3400, 2024),
    ["base"] = () => BaseImporter.Run(Path.Combine(raw, "natural-earth"), Path.Combine(data, "base")),
    ["relief"] = () => ReliefTiler.Run(Path.Combine(raw, "natural-earth", "NE2_HR_LC_SR_W", "NE2_HR_LC_SR_W.tif"), Path.Combine(data, "relief")),
};
if (args.FirstOrDefault(a => !steps.ContainsKey(a)) is { } unknown)
{
    Console.Error.WriteLine($"Unknown step '{unknown}'. Choose from: {string.Join(", ", steps.Keys)}");
    return 1;
}
var clock = Stopwatch.StartNew();
Directory.CreateDirectory(data);
File.WriteAllBytes(Path.Combine(data, "sources.json"), JsonSerializer.SerializeToUtf8Bytes(Sources.All, BorderImporter.Json));
Parallel.ForEach(args.Length > 0 ? args.Distinct() : steps.Keys, name => steps[name]());
Console.WriteLine($"done in {clock.Elapsed.TotalSeconds:F1} s");
return 0;
