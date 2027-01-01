#:package NetTopologySuite@2.6.0
#:property PublishAot=false
// Shrinks a district file of the United Nations to what the map can show at its largest zoom (10): a pixel there is 360 / (512 * 2^10) = 0.0007 degrees.
// Run: dotnet run tools/simplify-districts.cs -- <in, xxx_adminN.geojson> <out>
// 1.5 pixels keep 99% of the old points within one pixel of the new line.
// Borders are simplified once for both neighbors, so no gaps open. Only the codes and names are kept.
using System.Text.Json;
using NetTopologySuite.Algorithm.Distance;
using NetTopologySuite.Coverage;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;

const double Pixel = 360.0 / (512 << 10);
const int Decimals = 4; // about 11 m
var clock = System.Diagnostics.Stopwatch.StartNew();
var factory = GeometryFactory.Default;
int level = Path.GetFileNameWithoutExtension(args[0])[^1] - '0';
Coordinate[] Ring(JsonElement r) => [.. r.EnumerateArray().Select(p => new Coordinate(p[0].GetDouble(), p[1].GetDouble()))];
Polygon Poly(JsonElement p) { var r = p.EnumerateArray().Select(x => factory.CreateLinearRing(Ring(x))).ToArray(); return factory.CreatePolygon(r[0], r[1..]); }
Geometry Read(JsonElement g) => g.GetProperty("type").GetString() == "Polygon" ? Poly(g.GetProperty("coordinates")) : factory.CreateMultiPolygon([.. g.GetProperty("coordinates").EnumerateArray().Select(Poly)]);

List<(Dictionary<string, string?> Names, Geometry Shape)> all;
using (var json = JsonDocument.Parse(File.ReadAllBytes(args[0])))
    all = [.. json.RootElement.GetProperty("features").EnumerateArray().Select(f =>
    {
        var p = f.GetProperty("properties");
        var names = new Dictionary<string, string?> { [$"adm{level}_pcode"] = p.GetProperty($"adm{level}_pcode").GetString() };
        for (int l = level; l > 0; l--) names[$"adm{l}_name"] = p.GetProperty($"adm{l}_name").GetString();
        return (names, Read(f.GetProperty("geometry")));
    })];
var before = all.Select(a => a.Shape).ToArray();
int mismatched = CoverageValidator.Validate(before).Count(g => g is { IsEmpty: false });
var simple = CoverageSimplifier.Simplify(before, Pixel * 1.5);
double scale = Math.Pow(10, Decimals);
Coordinate[] Round(Coordinate[] c)
{
    var r = new List<Coordinate>();
    foreach (var p in c)
    {
        var q = new Coordinate(Math.Round(p.X * scale) / scale, Math.Round(p.Y * scale) / scale);
        if (r.Count == 0 || !r[^1].Equals2D(q)) r.Add(q);
    }
    return [.. r];
}
// Rings are rounded, and those that vanish (islands smaller than a pixel) are left out, unless nothing else would stay.
Geometry Rounded(Geometry g)
{
    var parts = new List<Polygon>();
    foreach (var p in PolygonExtracter.GetPolygons(g).Cast<Polygon>())
    {
        var shell = Round(p.ExteriorRing.Coordinates);
        if (shell.Length < 4 || factory.CreatePolygon(shell).Area < Pixel * Pixel) continue;
        parts.Add(factory.CreatePolygon(factory.CreateLinearRing(shell), [.. p.InteriorRings.Select(h => Round(h.Coordinates)).Where(h => h.Length >= 4 && factory.CreatePolygon(h).Area >= Pixel * Pixel).Select(h => factory.CreateLinearRing(h))]));
    }
    Geometry whole = parts.Count == 1 ? parts[0] : factory.CreateMultiPolygon([.. parts]);
    return whole.IsValid ? whole : GeometryFixer.Fix(whole); // rounding can make a narrow neck touch itself
}
var after = simple.Select(Rounded).ToArray();
if (after.Any(g => g.IsEmpty)) throw new InvalidDataException("A district vanished.");

using (var file = File.Create(args[1]))
using (var w = new Utf8JsonWriter(file, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
{
    void Line(LineString l) { w.WriteStartArray(); foreach (var c in l.Coordinates) { w.WriteStartArray(); w.WriteRawValue(c.X.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)); w.WriteRawValue(c.Y.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)); w.WriteEndArray(); } w.WriteEndArray(); }
    void Area(Polygon p) { w.WriteStartArray(); Line(p.ExteriorRing); foreach (var h in p.InteriorRings) Line(h); w.WriteEndArray(); }
    w.WriteStartObject(); w.WriteString("type", "FeatureCollection"); w.WriteStartArray("features");
    foreach (var (a, g) in all.Zip(after))
    {
        w.WriteStartObject(); w.WriteString("type", "Feature"); w.WriteStartObject("properties");
        foreach (var (k, v) in a.Names) w.WriteString(k, v);
        w.WriteEndObject(); w.WriteStartObject("geometry");
        if (g is Polygon one) { w.WriteString("type", "Polygon"); w.WritePropertyName("coordinates"); Area(one); }
        else { w.WriteString("type", "MultiPolygon"); w.WriteStartArray("coordinates"); foreach (var p in PolygonExtracter.GetPolygons(g).Cast<Polygon>()) Area(p); w.WriteEndArray(); }
        w.WriteEndObject(); w.WriteEndObject();
    }
    w.WriteEndArray(); w.WriteEndObject();
}
// How far the new lines are from the old ones: the distance of the old points to the new line of the same district.
var off = new List<double>();
var sample = new Random(1);
foreach (var (b, a) in before.Zip(after))
{
    var index = new NetTopologySuite.Operation.Distance.IndexedFacetDistance(a.Boundary);
    var points = b.Coordinates;
    for (int i = 0; i < 40; i++) off.Add(index.Distance(factory.CreatePoint(points[sample.Next(points.Length)])) / Pixel);
}
off.Sort();
Console.WriteLine($"{Path.GetFileName(args[0])}: {all.Count} districts ({mismatched} with edges that do not match a neighbor), points {before.Sum(g => g.NumPoints)} -> {after.Sum(g => g.NumPoints)}, " +
    $"bytes {new FileInfo(args[0]).Length} -> {new FileInfo(args[1]).Length}, area change {(after.Sum(g => g.Area) / before.Sum(g => g.Area) - 1) * 100:0.0000}%, invalid {after.Count(g => !g.IsValid)}, " +
    $"off in pixels: median {off[off.Count / 2]:0.00}, 99% {off[off.Count * 99 / 100]:0.00}, most {off[^1]:0.00}; {clock.Elapsed.TotalSeconds:0} s");
