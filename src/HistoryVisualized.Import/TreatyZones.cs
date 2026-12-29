using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Operation.OverlayNG;
using NetTopologySuite.Operation.Polygonize;
using NetTopologySuite.Precision;
using NetTopologySuite.Simplify;

namespace HistoryVisualized.Import;

/// <summary>
/// Cuts North America into zones along the lines that treaties named. The lines are listed in data/treaties/lines.csv. Their exact
/// course comes from public domain data: Natural Earth's rivers, state lines and borders, and the watersheds of the US Geological Survey.
/// The zones have no gaps and no overlaps, and they reach out to sea, because the map draws the sea over them. Every island therefore has an owner.
/// </summary>
public static class TreatyZones
{
    private const double OffshoreDegrees = 0.15;  // about 16 km
    private const double SliverKm2 = 1500;        // where two lines almost coincide; anything larger without a zone is a mistake
    private const double NorthernIslands = 62;    // Canada's islands beyond this latitude stay as the world-wide source has them
    private const double MexicoSouth = 25.8;
    public static readonly PrecisionModel Grid = new(Math.Pow(10, GeoJson.Decimals));

    public sealed record Files(string Lines, string Zones, string Countries, string States, string Rivers, string MoreRivers, string Basins, string StJohn, string HudsonBay);

    public sealed record Line(string Name, string Kind, string Points, string From);

    public static List<Line> ReadLines(IEnumerable<string> text) => text.Skip(1).Where(l => l != "").Select(l =>
        CityTables.SplitCsv(l) is [var name, var kind, var points, var from] && from != "" ? new Line(name, kind, points, from)
            : throw new InvalidDataException($"Bad line in treaties/lines.csv: {l}")).ToList();

    public static Dictionary<string, Geometry> Build(Files files)
    {
        using var countries = JsonDocument.Parse(File.ReadAllBytes(files.Countries));
        using var states = JsonDocument.Parse(File.ReadAllBytes(files.States));
        Geometry Country(string code) => Find(countries, "ADM0_A3", code);
        Geometry State(string code) => Find(states, "iso_3166_2", code);
        Geometry Basin(string code)
        {
            var (file, key) = code == "hudson" ? (files.HudsonBay, "name") : code.Length == 2 ? (files.Basins, "huc2") : (files.StJohn, "huc4");
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            return Find(doc, key, code).Copy();
        }

        var usa = Country("USA");
        var lines = Trace(ReadLines(File.ReadLines(files.Lines)), (kind, name) => kind switch
        {
            "shared" => Shared(usa, Country(name)),
            "state" => Rings(State(name)),
            "basin" => Rings(Basin(name)),
            "river" => Rivers(name, files.Rivers, files.MoreRivers),
            _ => throw new InvalidDataException($"Unknown kind of line '{kind}'."),
        });

        var canada = Parts(Country("CAN")).ToLookup(p => p.EnvelopeInternal.Centre.Y < NorthernIslands || p.EnvelopeInternal.MinY < 50);
        var mainland = Parts(usa).Where(p => p.EnvelopeInternal.MinX > -130 || p.EnvelopeInternal.MinY > 50);
        var others = new[] { "MEX", "GRL", "RUS", "BHS", "CUB", "SPM" }.Select(Country).Concat(canada[false]);
        var land = Offshore(GeometryFactory.Default.BuildGeometry(mainland.Concat(canada[true]).Cast<Geometry>().ToList()));
        var world = GeometryFactory.Default.ToGeometry(new Envelope(-180, 180, -90, 90));
        var theatre = Minus(OverlayNGRobust.Overlay(land, world, NetTopologySuite.Operation.Overlay.SpatialFunction.Intersection), Union(others));

        var seeds = File.ReadLines(files.Zones).Skip(1).Where(l => l != "").Select(l => CityTables.SplitCsv(l)).ToList();
        var zones = Cut(theatre, lines, seeds.Where(s => !s[1].StartsWith("country:")).ToDictionary(s => s[0], s => s[1].Split(';').Select(Point).ToArray()));
        foreach (var s in seeds.Where(s => s[1].StartsWith("country:")))
        {
            string code = s[1]["country:".Length..];
            var area = code.Contains('-') ? State(code) : Country(code);
            if (code == "CAN") area = Minus(Union(canada[false]), Country("GRL")); // its other islands are in the zones above
            if (code == "MEX") area = OverlayNGRobust.Overlay(area, GeometryFactory.Default.ToGeometry(new Envelope(-120, -90, MexicoSouth, 40)), NetTopologySuite.Operation.Overlay.SpatialFunction.Intersection);
            zones[s[0]] = Minus(Offshore(area), theatre);
        }
        return zones;
    }

    /// <summary>The course of every line. A point such as "arkansas@-106.4 39.2" is the nearest point of a line listed earlier.</summary>
    public static Dictionary<string, LineString[]> Trace(IEnumerable<Line> list, Func<string, string, IEnumerable<LineString>> source)
    {
        var result = new Dictionary<string, LineString[]>();
        foreach (var line in list)
        {
            Coordinate Place(string text)
            {
                if (text.Split('@') is not [var other, var near]) return Point(text);
                var (c, km) = result[other].SelectMany(l => l.Coordinates).Select(p => (p, BorderSnapper.Km(p, Point(near)))).MinBy(x => x.Item2);
                return km < 25 ? c : throw new InvalidDataException($"{line.Name} in treaties/lines.csv does not meet {other}: {km:F0} km away.");
            }
            var points = line.Points.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Place).ToArray();
            var kind = line.Kind.Split(':');
            result[line.Name] = kind[0] == "points" ? [GeometryFactory.Default.CreateLineString(points)]
                : points.Length == 0 ? source(kind[0], kind[1]).ToArray()
                : RiverBorders.Trace([new RiverBorders.River(line.Name, 1, 1, points, "", "")], source(kind[0], kind[1])).ToArray();
        }
        return result;
    }

    /// <summary>Cuts an area along the lines. Ends of lines that stick out do no harm. Each zone is named by points inside it.</summary>
    public static Dictionary<string, Geometry> Cut(Geometry area, IReadOnlyDictionary<string, LineString[]> lines, IReadOnlyDictionary<string, Coordinate[]> seeds)
    {
        var all = GeometryFactory.Default.BuildGeometry(lines.Values.SelectMany(l => l).Cast<Geometry>().Append(area.Boundary).ToList());
        var polygonizer = new Polygonizer();
        polygonizer.Add(UnaryUnionNG.Union(all, Grid)); // on the grid of the written files, so that neighbors keep the same points
        var inside = new NetTopologySuite.Algorithm.Locate.IndexedPointInAreaLocator(area);
        var faces = polygonizer.GetPolygons().Cast<Polygon>().Where(p => inside.Locate(p.InteriorPoint.Coordinate) != Location.Exterior).ToList();

        var zoneOf = new string?[faces.Count];
        foreach (var (zone, points) in seeds)
            foreach (var point in points)
            {
                int i = faces.FindIndex(f => f.EnvelopeInternal.Contains(point) && f.Contains(GeometryFactory.Default.CreatePoint(point)));
                if (i < 0) throw new InvalidDataException($"The point of zone {zone} in treaties/zones.csv lies outside the area.");
                if (zoneOf[i] is { } other && other != zone) throw new InvalidDataException($"Nothing separates the zones {zone} and {other}. A line between them must be broken.");
                zoneOf[i] = zone;
            }
        // Islands far from the coast are areas of their own and go with the nearest zone, and so do slivers between two lines.
        var named = Enumerable.Range(0, faces.Count).Where(i => zoneOf[i] is not null).ToList();
        var shapes = named.ToDictionary(i => i, i => faces[i]);
        for (int i = 0; i < faces.Count; i++)
        {
            if (zoneOf[i] is not null) continue;
            var nearest = named.Select(n => (n, Far: Far(faces[i], shapes[n]))).OrderBy(x => x.Far).ThenByDescending(x => x.Far > 0 ? 0 : Overlap(faces[i], shapes[x.n])).First();
            if (nearest.Far == 0 && Km2(faces[i]) > SliverKm2)
                throw new InvalidDataException($"An area of {Km2(faces[i]):F0} km² near {faces[i].InteriorPoint.Coordinate} belongs to no zone.");
            zoneOf[i] = zoneOf[nearest.n];
        }
        return Enumerable.Range(0, faces.Count).GroupBy(i => zoneOf[i]!).ToDictionary(g => g.Key, g => (Geometry)Shapes.Areas(UnaryUnionNG.Union(g.Select(i => (Geometry)faces[i]).ToList(), Grid)));

        // The last islands of Alaska lie across the date line.
        static double Far(Geometry a, Geometry b) => a.EnvelopeInternal.MinX < 90 ? a.Distance(b) : AffineTransformation.TranslationInstance(-360, 0).Transform(a).Distance(b);
        static double Overlap(Geometry a, Geometry b) => OverlayNGRobust.Overlay(a.Boundary, b.Boundary, NetTopologySuite.Operation.Overlay.SpatialFunction.Intersection).Length;
    }

    /// <summary>Area on a sphere. Edges between two points follow a straight line on a plain map of longitudes and latitudes.</summary>
    public static double Km2(Geometry g)
    {
        static double Ring(LineString ring)
        {
            double sum = 0;
            var c = ring.Coordinates;
            for (int i = 1; i < c.Length; i++)
                sum += (c[i].X - c[i - 1].X) * Math.PI / 180 * (2 + Math.Sin(c[i].Y * Math.PI / 180) + Math.Sin(c[i - 1].Y * Math.PI / 180)) / 2;
            return Math.Abs(sum) * 6371.0072 * 6371.0072;
        }
        return Parts(g).Sum(p => Ring(p.ExteriorRing) - p.InteriorRings.Sum(Ring));
    }

    public static Geometry Union(IEnumerable<Geometry> list) => list.ToList() is { Count: > 0 } some ? Shapes.Areas(UnaryUnionNG.Union(some, Grid)) : GeometryFactory.Default.CreateMultiPolygon();
    public static Geometry Minus(Geometry a, Geometry b) => Shapes.Areas(OverlayNG.Overlay(OnGrid(a), OnGrid(b), NetTopologySuite.Operation.Overlay.SpatialFunction.Difference, Grid));
    public static Geometry And(Geometry a, Geometry b) => Common(OnGrid(a), OnGrid(b));
    /// <summary>What two shapes that are already on the grid have in common.</summary>
    public static Geometry Common(Geometry a, Geometry b) => Shapes.Areas(OverlayNG.Overlay(a, b, NetTopologySuite.Operation.Overlay.SpatialFunction.Intersection, Grid));
    /// <summary>What is left of a shape without another, when both are already on the grid.</summary>
    public static Geometry Without(Geometry a, Geometry b) => Shapes.Areas(OverlayNG.Overlay(a, b, NetTopologySuite.Operation.Overlay.SpatialFunction.Difference, Grid));
    public static Geometry OnGrid(Geometry g) => g.IsEmpty ? g : GeometryFixer.Fix(GeometryPrecisionReducer.ReducePointwise(g, Grid));
    public static IEnumerable<Polygon> Parts(Geometry g) => Enumerable.Range(0, g.NumGeometries).Select(g.GetGeometryN).OfType<Polygon>().Where(p => !p.IsEmpty);

    private static Geometry Offshore(Geometry g) => DouglasPeuckerSimplifier.Simplify(g.Buffer(OffshoreDegrees, 3), 0.01);

    private static Coordinate Point(string text) => text.Trim().Split(' ') is [var x, var y]
        ? new Coordinate(double.Parse(x, CultureInfo.InvariantCulture), double.Parse(y, CultureInfo.InvariantCulture))
        : throw new InvalidDataException($"'{text}' in data/treaties is not a longitude and a latitude.");

    private static Geometry Find(JsonDocument doc, string key, string value) => GeoJson.ToGeometry(doc.RootElement.GetProperty("features").EnumerateArray()
        .First(f => f.GetProperty("properties").GetProperty(key).GetString() == value).GetProperty("geometry"));

    private static IEnumerable<LineString> Rings(Geometry g) => Parts(g).SelectMany(p => p.InteriorRings.Prepend(p.ExteriorRing));

    private static IEnumerable<LineString> Shared(Geometry a, Geometry b)
    {
        static IEnumerable<(Coordinate, Coordinate)> Edges(Geometry g) => Rings(g).SelectMany(r => r.Coordinates.Zip(r.Coordinates.Skip(1)))
            .Select(e => e.First.CompareTo(e.Second) <= 0 ? (e.First, e.Second) : (e.Second, e.First));
        return Edges(a).Intersect(Edges(b)).Select(e => GeometryFactory.Default.CreateLineString([e.Item1, e.Item2]));
    }

    private static IEnumerable<LineString> Rivers(string name, params string[] files)
    {
        // The second file holds the smaller rivers of North America. It is used only for rivers missing from the first.
        foreach (string file in files)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            var found = doc.RootElement.GetProperty("features").EnumerateArray()
                .Where(f => f.GetProperty("properties").GetProperty("name").ValueKind == JsonValueKind.String && f.GetProperty("properties").GetProperty("name").GetString() == name)
                .Select(f => f.GetProperty("geometry")).Where(g => !GeoJson.IsEmpty(g))
                .SelectMany(g => g.GetProperty("type").GetString() == "LineString" ? [g.GetProperty("coordinates")] : g.GetProperty("coordinates").EnumerateArray().ToArray())
                .Select(l => GeometryFactory.Default.CreateLineString(l.EnumerateArray().Select(p => new Coordinate(p[0].GetDouble(), p[1].GetDouble())).ToArray())).ToList();
            if (found.Count > 0) return found;
        }
        throw new InvalidDataException($"Natural Earth has no river named {name}.");
    }
}
