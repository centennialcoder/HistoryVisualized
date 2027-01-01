using System.Diagnostics;
using System.Text.Json;
using HistoryVisualized.Import;

// Usage: HistoryVisualized.Import [borders] [cities] [base] [relief]   (no names = everything)
//        HistoryVisualized.Import provinces (the layer of provinces, after borders. With no names it comes last)
//        HistoryVisualized.Import commons   (after fetching new OpenHistoricalMap data: looks up the maps it cites)
//        HistoryVisualized.Import wikidata  (looks up capitals and city populations; needed once, and after new data)
//        HistoryVisualized.Import wikipedia (after fetching new OpenHistoricalMap data: looks up the pages of its states)
//        HistoryVisualized.Import pack      (zips the finished map data for others to download)
string root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "HistoryVisualized.slnx")))
    root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("Run this from inside the repository.");
string raw = Path.Combine(root, "data", "raw");
string data = Path.Combine(root, "src", "HistoryVisualized.Web", "wwwroot", "data");

string ohm = Path.Combine(raw, "openhistoricalmap");
string treaties = Path.Combine(root, "data", "treaties");
string cliopatria = Path.Combine(raw, "cliopatria", "cliopatria.geojson");
string wikidataFile = Path.Combine(raw, "wikidata", "facts.json");
string commonsFile = Path.Combine(root, "data", "commons-licenses.json");
string pagesFile = Path.Combine(root, "data", "wikipedia-pages.json");

if (args is ["commons"])
{
    await CommonsLicenses.Update([Path.Combine(ohm, "central-europe.json"), Path.Combine(ohm, "cities.json")], commonsFile);
    return 0;
}

if (args is ["wikipedia"])
{
    var states = OhmImporter.ReadBorders(Path.Combine(ohm, "central-europe.json"), CommonsLicenses.Load(commonsFile), Timeline.FirstShown, Timeline.LastShown).Shapes;
    await Wikidata.FetchArticles(states.Select(s => s.Wikidata), pagesFile);
    return 0;
}

if (args is ["pack"])
{
    DataPacker.Run(data, Path.Combine(root, "dist", "map-data.zip"));
    return 0;
}

if (args is ["wikidata"])
{
    using var states = JsonDocument.Parse(File.ReadAllBytes(cliopatria));
    using var detailed = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(ohm, "central-europe.json")));
    using var cities = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(ohm, "cities.json")));
    static IEnumerable<string> Ids(JsonDocument doc) => doc.RootElement.GetProperty("elements").EnumerateArray()
        .Select(e => e.TryGetProperty("tags", out var t) && t.TryGetProperty("wikidata", out var w) ? w.GetString()! : "");
    await Wikidata.Fetch(states.RootElement.GetProperty("features").EnumerateArray()
        .Select(f => f.GetProperty("properties").GetProperty("Wikidata").GetString() ?? "").Concat(Ids(detailed)), Ids(cities), wikidataFile);
    return 0;
}

const string Provinces = "provinces";
var steps = new Dictionary<string, Action>
{
    ["borders"] = () => BorderImporter.Run(cliopatria,
        Path.Combine(ohm, "central-europe.json"), Path.Combine(root, "data", "countries.csv"), Path.Combine(root, "data", "dependencies.csv"), Path.Combine(root, "data", "added-shapes.csv"), Path.Combine(root, "data", "drawn-shapes.csv"), [.. Sources.TracedYears.Select(year => Path.Combine(root, "data", "empire", year + ".geojson"))], CommonsLicenses.Load(commonsFile),
        Path.Combine(raw, "natural-earth", "ne_10m_ocean.geojson"), Path.Combine(raw, "natural-earth", "ne_10m_lakes.geojson"),
        Path.Combine(raw, "natural-earth", "ne_10m_lakes_historic.geojson"),
        Path.Combine(raw, "natural-earth", "ne_10m_admin_0_boundary_lines_land.geojson"),
        Path.Combine(root, "data", "river-borders.csv"), Path.Combine(raw, "natural-earth", "ne_10m_rivers_lake_centerlines.geojson"),
        new TreatyZones.Files(Path.Combine(treaties, "lines.csv"), Path.Combine(treaties, "zones.csv"),
            Path.Combine(raw, "natural-earth", "ne_10m_admin_0_countries.geojson"), Path.Combine(raw, "natural-earth", "ne_10m_admin_1_states_provinces.geojson"),
            Path.Combine(raw, "natural-earth", "ne_10m_rivers_lake_centerlines.geojson"), Path.Combine(raw, "natural-earth", "ne_10m_rivers_north_america.geojson"),
            Path.Combine(raw, "usgs", "wbd-regions.geojson"), Path.Combine(raw, "usgs", "wbd-st-john.geojson"), Path.Combine(treaties, "hudson-bay.geojson")),
        Path.Combine(treaties, "treaties.csv"), Path.Combine(treaties, "owners.csv"), Path.Combine(treaties, "states.csv"),
        Path.Combine(data, "borders")),
    ["cities"] = () => CityImporter.Run(ohm, cliopatria, Path.Combine(raw, "buringh", "european-urban-population.tab"),
        Path.Combine(root, "data", "buringh-corrections.csv"), Path.Combine(root, "data", "populations"),
        Path.Combine(treaties, "capitals.csv"), wikidataFile, Path.Combine(raw, "natural-earth", "ne_10m_admin_0_countries.geojson"),
        Path.Combine(root, "data", "roman-names.csv"), Path.Combine(root, "data", "native-names.csv"),
        CommonsLicenses.Load(commonsFile), Path.Combine(data, "cities"), Timeline.FirstShown, Timeline.LastShown),
    ["base"] = () => BaseImporter.Run(Path.Combine(raw, "natural-earth"), Path.Combine(root, "data", "reservoirs.csv"), Path.Combine(data, "base")),
    ["relief"] = () => ReliefTiler.Run(Path.Combine(raw, "natural-earth", "NE2_HR_LC_SR_W", "NE2_HR_LC_SR_W.tif"), Path.Combine(data, "relief")),
};
if (args.FirstOrDefault(a => a != Provinces && !steps.ContainsKey(a)) is { } unknown)
{
    Console.Error.WriteLine($"Unknown step '{unknown}'. Choose from: {string.Join(", ", steps.Keys.Append(Provinces))}");
    return 1;
}
var clock = Stopwatch.StartNew();
Directory.CreateDirectory(data);
File.WriteAllBytes(Path.Combine(data, "sources.json"), JsonSerializer.SerializeToUtf8Bytes(Sources.All, BorderImporter.Json));
Parallel.ForEach(args.Length > 0 ? args.Distinct().Where(a => a != Provinces) : steps.Keys, name => steps[name]());
if (args.Length == 0 || args.Contains(Provinces) || args.Contains("borders")) // it reads the finished borders
    HistoryVisualized.Import.Provinces.Run(Path.Combine(root, "data", "provinces.csv"), Path.Combine(data, "borders"), Path.Combine(ohm, "central-europe.json"),
        Path.Combine(raw, "natural-earth", "ne_10m_admin_1_states_provinces.geojson"), CommonsLicenses.Load(commonsFile), pagesFile, Path.Combine(data, "provinces"), Path.Combine(root, "data", "empire", "districts.geojson"));
Console.WriteLine($"done in {clock.Elapsed.TotalSeconds:F1} s");
return 0;
