#:project ../src/HistoryVisualized.Import/HistoryVisualized.Import.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property PublishAot=false
// Draws who held what in the civil wars of Syria, Yemen, Sudan, Somalia and Ethiopia and in Iraq, and the Palestinian governorates, from the district borders of the United Nations.
// Run in the repository folder: dotnet run tools/draw-districts.cs
// The districts are the files syr_admin3, irq_admin2, yem_admin2, sdn_admin2, som_admin2, eth_admin3 and pse_admin2 of https://data.humdata.org/dataset/cod-ab-syr, cod-ab-irq, cod-ab-yem, cod-ab-sdn, cod-ab-som, cod-ab-eth and cod-ab-pse (CC BY 3.0 IGO), in data/raw/un-districts.
// data/empire/district-holders.csv has one letter for each year, the last of them 2026: G government, O opposition, I Islamic State, K Kurdish-led, T Turkish-held, D Druze,
// H Houthis, S southern separatists, A al-Qaeda, R Rapid Support Forces, N SPLM-N, M Sudan Liberation Movement of al-Nur, L Somaliland, P Puntland, J Jubaland, B al-Shabaab, W Tigray. A district goes whole to who held most of its towns,
// so the front lines are only roughly right.
using System.Text.Json;
using HistoryVisualized.Import;
using NetTopologySuite.Coverage;
using NetTopologySuite.Geometries;

const int Last = 2026;
const double Simplify = 0.01, Step = 0.02, Reach = 0.3; // degrees
string raw = Path.Combine("data", "raw", "un-districts"), lists = Path.Combine("data", "empire");

Dictionary<string, Geometry> Districts(string file, string key)
{
    using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(raw, file)));
    var all = json.RootElement.GetProperty("features").EnumerateArray().Select(f => (Code: f.GetProperty("properties").GetProperty(key).GetString()!, Shape: GeoJson.ToGeometry(f.GetProperty("geometry")))).ToList();
    var simple = CoverageSimplifier.Simplify([.. all.Select(a => a.Shape)], Simplify / (file.StartsWith("pse") ? 5 : 1)); // borders between two districts stay the same for both
    return all.Zip(simple).ToDictionary(p => p.First.Code, p => (Geometry)Shapes.Clean(p.Second));
}

// The border of the country on the map is not quite that of the districts, so those at the border reach out over it. Each gets what is nearest.
(Dictionary<string, Geometry> Wide, Geometry Taken) Widened(Dictionary<string, Geometry> districts, List<string> order, double step, double reach)
{
    var whole = TreatyZones.Union(districts.Values);
    var wide = new Dictionary<string, Geometry>(districts);
    var taken = whole;
    for (double d = step; d <= reach; d += step)
    {
        foreach (string code in order.Where(c => districts[c].Distance(whole.Boundary) < step).ToList())
        {
            var ring = TreatyZones.Minus(wide[code].Buffer(step), taken);
            if (ring.IsEmpty) continue;
            wide[code] = TreatyZones.Union([wide[code], ring]);
            taken = TreatyZones.Union([taken, ring]);
        }
    }
    return (wide, taken);
}

var holders = File.ReadLines(Path.Combine(lists, "district-holders.csv")).Skip(1).Select(CityTables.SplitCsv).Select(f => (Code: f[0], Country: f[1], Years: f[4])).ToList();
var features = new List<(string Name, int Year, Geometry Shape)>();
foreach (var (country, file, key) in new[] { ("Syria", "syr_admin3.geojson", "adm3_pcode"), ("Iraq", "irq_admin2.geojson", "adm2_pcode"), ("Yemen", "yem_admin2.geojson", "adm2_pcode"), ("Sudan", "sdn_admin2.geojson", "adm2_pcode"),
    ("Somalia", "som_admin2.geojson", "adm2_pcode"), ("Ethiopia", "eth_admin3.geojson", "adm3_pcode") })
{
    var districts = Districts(file, key);
    var own = holders.Where(h => h.Country == country).ToList();
    if (own.FirstOrDefault(h => !districts.ContainsKey(h.Code)) is { Code: not null } unknown) throw new InvalidDataException($"There is no district {unknown.Code}.");
    int first = Last - own[0].Years.Length + 1;
    if (own.Any(h => h.Years.Length != own[0].Years.Length)) throw new InvalidDataException($"The districts of {country} do not all have the same years.");
    var (wide, taken) = Widened(districts, [.. own.Select(h => h.Code)], Step, Reach);
    if (country == "Syria") features.AddRange([($"{country} whole", first, TreatyZones.Union(districts.Values)), ($"{country} and its borders", first, taken)]);
    foreach (var (letter, name) in new[] { ('O', "opposition"), ('I', "Islamic State"), ('K', "Kurdish-led"), ('T', "Turkish-held"), ('D', "Druze"),
        ('H', "Houthis"), ('S', "separatists"), ('A', "al-Qaeda"), ('R', "RSF"), ('N', "SPLM-N"), ('M', "SLM"),
        ('L', "Somaliland"), ('P', "Puntland"), ('J', "Jubaland"), ('B', "al-Shabaab"), ('W', "Tigray") })
    {
        string before = "";
        for (int i = 0; i < own[0].Years.Length; i++)
        {
            var held = own.Where(h => h.Years[i] == letter).Select(h => h.Code).ToList();
            string now = string.Join(',', held);
            if (now != before && held.Count > 0) features.Add(($"{country} {name}", first + i, TreatyZones.Union(held.Select(c => wide[c]))));
            if (now != before) Console.WriteLine($"{country} {name} from {first + i}: {held.Count} districts, {held.Sum(c => TreatyZones.Km2(districts[c])):0} km2");
            before = now;
        }
    }
}
using (var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(raw, "pse_admin2.geojson"))))
{
    var names = json.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("properties")).ToDictionary(p => p.GetProperty("adm2_pcode").GetString()!, p => p.GetProperty("adm2_name").GetString()!);
    // The map has the outlines of the West Bank and Gaza from Natural Earth, a little different. The governorates are fitted to them, so that no line is drawn twice.
    using var today = JsonDocument.Parse(File.ReadAllBytes(Path.Combine("data", "raw", "natural-earth", "ne_10m_admin_1_states_provinces.geojson")));
    var governorates = Districts("pse_admin2.geojson", "adm2_pcode").Where(d => d.Key != "XJL").ToDictionary();
    foreach (string land in new[] { "PS-WBK", "PS-GZZ" })
    {
        var outline = AddedShapes.ReadProvinces(today, AddedShapes.Read(["", $"x,2023,2023,ne:{land},,,,x"])).Single().Geometry; // it reaches out to sea, where the map hides the outer edge
        var own = governorates.Where(g => TreatyZones.Km2(TreatyZones.And(g.Value, outline)) > TreatyZones.Km2(g.Value) / 2).ToDictionary();
        var (wide, _) = Widened(own, [.. own.Keys], 0.005, 0.03);
        foreach (var (code, shape) in wide) features.Add(($"{names[code]} Governorate", 2023, Shapes.Clean(TreatyZones.And(shape, outline))));
        Console.WriteLine($"{land}: {own.Count} governorates, {own.Keys.Sum(c => TreatyZones.Km2(TreatyZones.And(wide[c], outline))):0} of {TreatyZones.Km2(outline):0} km2");
    }
}

using (var file = File.Create(Path.Combine(lists, "districts.geojson")))
using (var w = new Utf8JsonWriter(file))
{
    w.WriteStartObject();
    w.WriteString("type", "FeatureCollection");
    w.WriteString("license", Sources.UnDistricts.License);
    w.WriteString("attribution", Sources.UnDistricts.Attribution);
    w.WriteStartArray("features");
    foreach (var (name, year, shape) in features)
    {
        w.WriteStartObject();
        w.WriteString("type", "Feature");
        w.WriteStartObject("properties"); w.WriteString("name", name); w.WriteNumber("year", year); w.WriteEndObject();
        w.WritePropertyName("geometry");
        GeoJson.Write(w, shape, GeoJson.Decimals);
        w.WriteEndObject();
    }
    w.WriteEndArray();
    w.WriteEndObject();
}
