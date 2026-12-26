using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Linemerge;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// Makes the curves that river names are written along. The map drops a name where its line bends too sharply, and real rivers
/// wiggle almost everywhere. So each river gets a smooth curve for every zoom level, with the wiggles too small for the text removed.
/// </summary>
public static class RiverLabels
{
    /// <summary>Zoom levels with their own curve. Closer in, the last one is used.</summary>
    public const int First = 3, Last = 8;

    private const double Smoothing = 14, Step = 4, ShortestPixels = 40; // in pixels of the zoom level

    private sealed record River(string Name, double Rank, double FromZoom, List<Coordinate[]> Lines);

    public static void Run(string input, string output, Action<Utf8JsonWriter> writeSource)
    {
        var rivers = Read(input);
        using var file = File.Create(output);
        using var w = new Utf8JsonWriter(file);
        w.WriteStartObject();
        w.WriteString("type", "FeatureCollection");
        w.WriteStartArray("features");
        for (int level = First; level <= Last; level++)
            foreach (var river in rivers.Where(r => r.FromZoom <= level + 0.75))
            {
                var curves = river.Lines.Select(l => Smooth(l, level)).Where(l => l is not null).ToList();
                if (curves.Count == 0) continue;
                w.WriteStartObject();
                w.WriteString("type", "Feature");
                w.WriteStartObject("properties");
                w.WriteString("name", river.Name);
                w.WriteNumber("rank", river.Rank);
                w.WriteNumber("level", level);
                writeSource(w);
                w.WriteStartObject("geometry");
                w.WriteString("type", "MultiLineString");
                w.WriteStartArray("coordinates");
                foreach (var curve in curves)
                {
                    w.WriteStartArray();
                    foreach (var c in curve!)
                    {
                        w.WriteStartArray();
                        w.WriteNumberValue(Math.Round(c.X, 3));
                        w.WriteNumberValue(Math.Round(c.Y, 3));
                        w.WriteEndArray();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndArray();
                w.WriteEndObject();
                w.WriteEndObject();
            }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>All rivers with a name. Pieces of one river that touch become one line, so a name can cross from one to the next.</summary>
    private static List<River> Read(string input)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(input));
        var pieces = new List<(string Name, double Rank, double Zoom, Coordinate[] Line)>();
        foreach (var f in doc.RootElement.GetProperty("features").EnumerateArray())
        {
            var geometry = f.GetProperty("geometry");
            var p = f.GetProperty("properties");
            if (GeoJson.IsEmpty(geometry) || RiverNames.Label(p.GetProperty("name").GetString(), p.GetProperty("name_en").GetString()) is not { } name) continue;
            var lines = geometry.GetProperty("coordinates");
            foreach (var line in geometry.GetProperty("type").GetString() == "LineString" ? [lines] : lines.EnumerateArray().ToArray())
                pieces.Add((name, p.GetProperty("scalerank").GetDouble(), p.GetProperty("min_label").GetDouble(),
                    line.EnumerateArray().Select(c => new Coordinate(c[0].GetDouble(), c[1].GetDouble())).ToArray()));
        }
        // Different rivers can share a name, such as the many called San Juan, so pieces of unlike importance are kept apart.
        return pieces.GroupBy(p => (p.Name, p.Rank, p.Zoom)).Select(g =>
        {
            var merger = new LineMerger();
            merger.Add(g.Where(p => p.Line.Length > 1).Select(p => (Geometry)new LineString(p.Line)));
            return new River(g.Key.Name, g.Key.Rank, g.Key.Zoom, merger.GetMergedLineStrings().Select(l => l.Coordinates).ToList());
        }).ToList();
    }

    /// <summary>The line without its small wiggles, or null if it is too short for a name at this zoom level.</summary>
    public static Coordinate[]? Smooth(Coordinate[] line, int level)
    {
        // Pixels of the zoom level, so that smoothing removes what is small on screen at any latitude.
        double world = 512 * Math.Pow(2, level);
        var points = line.Select(c => new Coordinate((c.X + 180) / 360 * world,
            (1 - Math.Asinh(Math.Tan(c.Y * Math.PI / 180)) / Math.PI) / 2 * world)).ToArray();
        double length = new LineString(points).Length;
        if (length < ShortestPixels) return null;

        int count = (int)Math.Ceiling(length / Step);
        var along = new NetTopologySuite.LinearReferencing.LengthIndexedLine(new LineString(points));
        var even = Enumerable.Range(0, count + 1).Select(i => along.ExtractPoint(length * i / count)).ToArray();
        int reach = (int)(3 * Smoothing / Step);
        var smooth = new Coordinate[count + 1];
        for (int i = 0; i <= count; i++)
        {
            // Near an end the window shrinks, so that it stays centered and the curve still ends where the river does.
            int near = Math.Min(reach, Math.Min(i, count - i));
            double x = 0, y = 0, total = 0;
            for (int k = -near; k <= near; k++)
            {
                double weight = Math.Exp(-0.5 * Math.Pow(k * Step / Smoothing, 2));
                (x, y, total) = (x + weight * even[i + k].X, y + weight * even[i + k].Y, total + weight);
            }
            smooth[i] = new Coordinate(x / total, y / total);
        }
        return DouglasPeuckerSimplifier.Simplify(new LineString(smooth), 0.4).Coordinates.Select(c => new Coordinate(
            c.X / world * 360 - 180, Math.Atan(Math.Sinh((1 - 2 * c.Y / world) * Math.PI)) * 180 / Math.PI)).ToArray();
    }
}
