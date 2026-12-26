using System.Text.Json;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

/// <summary>Trims Natural Earth layers to what the viewer needs and stamps each feature with its source and license.</summary>
public static class BaseImporter
{
    private static readonly (string File, string Output, string[] Keep)[] Layers =
    [
        ("ne_50m_ocean", "ocean-50m", []),
        ("ne_10m_ocean", "ocean-10m", []),
        ("ne_50m_lakes", "lakes-50m", ["name"]),
        ("ne_10m_lakes", "lakes-10m", ["name", "min_zoom"]),
        ("ne_50m_rivers_lake_centerlines", "rivers-50m", ["name", "scalerank"]),
        ("ne_10m_rivers_lake_centerlines", "rivers-10m", ["name", "scalerank", "min_zoom"]),
        ("ne_50m_admin_0_boundary_lines_land", "modern-borders-50m", []),
        ("ne_10m_admin_0_boundary_lines_land", "modern-borders-10m", []),
        ("ne_10m_populated_places_simple", "modern-cities", ["name", "scalerank", "min_zoom", "pop_max", "adm0cap"]),
    ];

    public static void Run(string input, string reservoirList, string output)
    {
        var source = Sources.NaturalEarth;
        Sources.Require(source);
        Directory.CreateDirectory(output);
        var dated = DatedLake.Read(Path.Combine(input, "ne_10m_lakes_historic.geojson"));
        using var fineLakes = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(input, "ne_10m_lakes.geojson")));
        var reservoirs = Reservoirs.Read(fineLakes.RootElement.GetProperty("features"), File.ReadLines(reservoirList));
        // The page changes its lakes only in these years.
        File.WriteAllText(Path.Combine(output, "lake-years.json"), JsonSerializer.Serialize(DatedLake.ChangeYears(dated).Union(Reservoirs.ChangeYears(reservoirs.Values)).Order()));
        RiverLabels.Run(Path.Combine(input, "ne_10m_rivers_lake_centerlines.geojson"), Path.Combine(output, "river-names.json"), WriteSource);
        Parallel.ForEach(Layers, layer =>
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(input, layer.File + ".geojson")));
            using var file = File.Create(Path.Combine(output, layer.Output + ".json"));
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            w.WriteString("type", "FeatureCollection");
            w.WriteStartArray("features");
            bool lakes = layer.Output.StartsWith("lakes");
            foreach (var f in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                if (GeoJson.IsEmpty(f.GetProperty("geometry"))) continue;
                w.WriteStartObject();
                w.WriteString("type", "Feature");
                w.WriteStartObject("properties");
                foreach (var p in f.GetProperty("properties").EnumerateObject())
                    if (layer.Keep.Contains(p.Name.ToLowerInvariant()) && p.Value.ValueKind != JsonValueKind.Null)
                    {
                        w.WritePropertyName(p.Name.ToLowerInvariant());
                        p.Value.WriteTo(w);
                    }
                if (lakes)
                {
                    var years = reservoirs.GetValueOrDefault(f.GetProperty("properties").GetProperty("ne_id").GetInt64());
                    if ((DatedLake.FirstYear(GeoJson.ToGeometry(f.GetProperty("geometry")), dated) ?? years?.From) is { } from) w.WriteNumber("from", from);
                    if (years?.To is { } to) w.WriteNumber("to", to);
                }
                WriteSource(w);
                w.WritePropertyName("geometry");
                if (layer.Output.StartsWith("ocean")) GeoJson.Write(w, new MultiPolygon([.. OceanCutter.Cut(GeoJson.ToGeometry(f.GetProperty("geometry")))]), GeoJson.Decimals);
                else GeoJson.WriteRounded(w, f.GetProperty("geometry"));
                w.WriteEndObject();
            }
            if (lakes)
                foreach (var lake in dated)
                {
                    w.WriteStartObject();
                    w.WriteString("type", "Feature");
                    w.WriteStartObject("properties");
                    w.WriteString("name", lake.Name);
                    if (lake.From is { } first) w.WriteNumber("from", first);
                    w.WriteNumber("to", lake.To);
                    WriteSource(w);
                    w.WritePropertyName("geometry");
                    GeoJson.Write(w, Shapes.Areas(lake.Shape), GeoJson.Decimals);
                    w.WriteEndObject();
                }
            w.WriteEndArray();
            w.WriteEndObject();
        });
        Console.WriteLine($"base: {Layers.Length} layers");

        void WriteSource(Utf8JsonWriter w)
        {
            w.WriteString("source", source.Id);
            w.WriteString("sourceVersion", source.Version);
            w.WriteString("license", source.License);
            w.WriteEndObject();
        }
    }
}
