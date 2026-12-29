using System.Text.Json;
using NetTopologySuite.Algorithm.Construct;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

public static class GeoJson
{
    /// <summary>Three decimals is about 100 m, finer than any source used here.</summary>
    public const int Decimals = 3;

    /// <summary>Natural Earth contains a few features with no shape at all.</summary>
    public static bool IsEmpty(JsonElement geometry) =>
        geometry.ValueKind != JsonValueKind.Object || geometry.GetProperty("coordinates").GetArrayLength() == 0;

    /// <summary>Copies a GeoJSON geometry, rounding coordinates and dropping points that become duplicates.</summary>
    public static void WriteRounded(Utf8JsonWriter writer, JsonElement geometry)
    {
        string type = geometry.GetProperty("type").GetString()!;
        writer.WriteStartObject();
        writer.WriteString("type", type);
        writer.WritePropertyName("coordinates");
        WriteLevel(writer, geometry.GetProperty("coordinates"), type.EndsWith("Polygon") ? 4 : 2);
        writer.WriteEndObject();
    }

    private static void WriteLevel(Utf8JsonWriter writer, JsonElement element, int minPoints)
    {
        if (element[0].ValueKind == JsonValueKind.Number) { WritePoint(writer, Round(element)); return; }
        writer.WriteStartArray();
        if (element[0][0].ValueKind == JsonValueKind.Number)
        {
            var all = element.EnumerateArray().Select(Round).ToList();
            var kept = all.Where((p, i) => i == 0 || p != all[i - 1]).ToList();
            foreach (var p in kept.Count >= minPoints ? kept : all) WritePoint(writer, p);
        }
        else
            foreach (var child in element.EnumerateArray()) WriteLevel(writer, child, minPoints);
        writer.WriteEndArray();
    }

    private static (decimal X, decimal Y) Round(JsonElement p) =>
        (Math.Round((decimal)p[0].GetDouble(), Decimals), Math.Round((decimal)p[1].GetDouble(), Decimals));

    private static void WritePoint(Utf8JsonWriter writer, (decimal X, decimal Y) p)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(p.X / 1.000m);
        writer.WriteNumberValue(p.Y / 1.000m);
        writer.WriteEndArray();
    }

    public static void Write(Utf8JsonWriter writer, Geometry geometry, int decimals)
    {
        void Position(Coordinate c)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(Math.Round(c.X, decimals));
            writer.WriteNumberValue(Math.Round(c.Y, decimals));
            writer.WriteEndArray();
        }
        void Ring(LineString ring)
        {
            writer.WriteStartArray();
            foreach (var c in ring.Coordinates) Position(c);
            writer.WriteEndArray();
        }
        writer.WriteStartObject();
        writer.WriteString("type", geometry.GeometryType);
        writer.WritePropertyName("coordinates");
        if (geometry is Point) Position(geometry.Coordinate);
        else if (geometry is MultiLineString lines)
        {
            writer.WriteStartArray();
            foreach (var line in lines.Geometries.Cast<LineString>()) Ring(line);
            writer.WriteEndArray();
        }
        else
        {
            writer.WriteStartArray();
            foreach (var polygon in ((MultiPolygon)geometry).Geometries.Cast<Polygon>())
            {
                writer.WriteStartArray();
                Ring(polygon.ExteriorRing);
                foreach (var hole in polygon.InteriorRings) Ring(hole);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    public static Geometry ToGeometry(JsonElement geometry)
    {
        var factory = GeometryFactory.Default;
        Polygon Poly(JsonElement rings)
        {
            var r = rings.EnumerateArray().Select(ring => factory.CreateLinearRing(
                ring.EnumerateArray().Select(p => new Coordinate(p[0].GetDouble(), p[1].GetDouble())).ToArray())).ToArray();
            return factory.CreatePolygon(r[0], r[1..]);
        }
        var c = geometry.GetProperty("coordinates");
        return geometry.GetProperty("type").GetString() switch
        {
            "Polygon" => Poly(c),
            "MultiPolygon" => factory.CreateMultiPolygon(c.EnumerateArray().Select(Poly).ToArray()),
            var t => throw new InvalidDataException($"Unexpected border geometry '{t}'."),
        };
    }

    /// <summary>A point well inside the largest part, so the label sits on the polity's main territory.</summary>
    public static Coordinate LabelPoint(Geometry geometry)
    {
        var largest = Enumerable.Range(0, geometry.NumGeometries).Select(geometry.GetGeometryN).MaxBy(g => g.Area)!;
        if (largest.Area == 0) return largest.Coordinate;
        try { return MaximumInscribedCircle.GetCenter(largest, Math.Sqrt(largest.Area) / 20).Coordinate; }
        catch (Exception) { return largest.EnvelopeInternal.Centre; } // self-crossing outline in the source
    }
}
