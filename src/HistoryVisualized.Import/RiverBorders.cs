using System.Globalization;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

/// <summary>
/// Moves rough borders onto rivers that used to be borders but are not today. The rivers, their years and the treaty or
/// other source that names them are listed by hand in data/river-borders.csv; the course comes from Natural Earth.
/// </summary>
public static class RiverBorders
{
    public sealed record River(string Name, int From, int To, Coordinate[] Waypoints, string Citation, string Url);

    public const double NearKm = 25;       // farther than for modern borders, because a source says that the border was this river
    private const double WaypointKm = 15; // a waypoint farther than this from any river is taken to be a mistake
    private const double BreakKm = 2;     // Natural Earth leaves small breaks, for example where a river enters a lake

    public static List<River> ReadList(IEnumerable<string> lines) => lines.Skip(1).Where(l => l != "").Select(line =>
    {
        var c = CityTables.SplitCsv(line);
        if (c.Length != 6 || c[4] == "" || !c[5].StartsWith("https://") || !int.TryParse(c[1], out int from) || !int.TryParse(c[2], out int to) || from == 0 || from > to)
            throw new InvalidDataException($"Bad line in river-borders.csv: {line}");
        var points = c[3].Split(';').Select(p => p.Split(' ')).Select(p => new Coordinate(
            double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture))).ToArray();
        return new River(c[0], from, to, points, c[4], c[5]);
    }).ToList();

    /// <summary>The course of each river between its waypoints.</summary>
    public static List<LineString> Trace(IReadOnlyList<River> rivers, IEnumerable<LineString> lines)
    {
        var ids = new Dictionary<Coordinate, int>();
        var nodes = new List<Coordinate>();
        var links = new List<List<(int To, double Km)>>();
        int Node(Coordinate c)
        {
            if (ids.TryGetValue(c, out int id)) return id;
            nodes.Add(c);
            links.Add([]);
            return ids[c] = nodes.Count - 1;
        }
        void Link(int a, int b)
        {
            double km = BorderSnapper.Km(nodes[a], nodes[b]);
            links[a].Add((b, km));
            links[b].Add((a, km));
        }
        foreach (var line in lines)
            for (int i = 1; i < line.NumPoints; i++) Link(Node(line.GetCoordinateN(i - 1)), Node(line.GetCoordinateN(i)));

        var grid = Enumerable.Range(0, nodes.Count).ToLookup(i => Cell(nodes[i]));
        int Nearest(Coordinate c, double limit, int not = -1)
        {
            var (x, y) = Cell(c);
            return Enumerable.Range(-2, 5).SelectMany(i => Enumerable.Range(-2, 5).SelectMany(j => grid[(x + i, y + j)]))
                .Where(n => n != not && BorderSnapper.Km(c, nodes[n]) <= limit && (not < 0 || links[not].All(l => l.To != n)))
                .OrderBy(n => BorderSnapper.Km(c, nodes[n])).FirstOrDefault(-1);
        }
        foreach (int end in Enumerable.Range(0, nodes.Count).Where(i => links[i].Count == 1).ToList())
            if (Nearest(nodes[end], BreakKm, end) is >= 0 and var other) Link(end, other);

        return rivers.Select(river =>
        {
            var stops = river.Waypoints.Select(w => Nearest(w, WaypointKm)).ToArray();
            if (stops.Contains(-1)) throw new InvalidDataException($"No river near a waypoint of {river.Name} in river-borders.csv.");
            var course = new List<Coordinate>();
            for (int i = 1; i < stops.Length; i++)
                course.AddRange((Path(stops[i - 1], stops[i]) ?? throw new InvalidDataException(
                    $"No connected river between waypoints {i} and {i + 1} of {river.Name} in river-borders.csv.")).Skip(i > 1 ? 1 : 0));
            return GeometryFactory.Default.CreateLineString(course.ToArray());
        }).ToList();

        List<Coordinate>? Path(int from, int to)
        {
            var cost = new Dictionary<int, double> { [from] = 0 };
            var previous = new Dictionary<int, int>();
            var queue = new PriorityQueue<int, double>([(from, 0)]);
            while (queue.TryDequeue(out int node, out double km))
            {
                if (node == to) break;
                if (km > cost[node]) continue;
                foreach (var (next, step) in links[node])
                    if (!cost.TryGetValue(next, out double old) || old > km + step)
                    {
                        cost[next] = km + step;
                        previous[next] = node;
                        queue.Enqueue(next, km + step);
                    }
            }
            if (!cost.ContainsKey(to)) return null;
            var path = new List<Coordinate> { nodes[to] };
            for (int n = to; n != from; path.Add(nodes[n])) n = previous[n];
            path.Reverse();
            return path;
        }
    }

    /// <summary>Returns the moved shapes, all points that now lie on a listed river, and for each shape the listed rivers it was moved onto.</summary>
    public static (Geometry[] Shapes, HashSet<Coordinate> OnRiver, int[][] Rivers) Fit(
        IReadOnlyList<Geometry> shapes, IReadOnlyList<(int From, int To)> years, IReadOnlyList<River> rivers, IReadOnlyList<LineString> courses, double nearKm = NearKm)
    {
        var result = shapes.ToArray();
        var onRiver = new HashSet<Coordinate>();
        var used = shapes.Select(_ => new List<int>()).ToArray();
        for (int r = 0; r < rivers.Count; r++)
        {
            var area = courses[r].EnvelopeInternal.Copy();
            area.ExpandBy(0.3);
            bool Near(int i) => result[i].EnvelopeInternal.Intersects(area);
            var chosen = Enumerable.Range(0, result.Length)
                .Where(i => years[i].From <= rivers[r].To && years[i].To >= rivers[r].From && Near(i)).ToHashSet();
            var snapper = new BorderSnapper([courses[r]], nearKm);
            while (true)
            {
                int[] list = [.. chosen.Order()];
                var moved = snapper.Snap(list.Select(i => result[i]).ToList());
                var changed = Enumerable.Range(0, list.Length).Where(k => !ReferenceEquals(moved[k], result[list[k]])).ToList();
                // A neighbor that outlives these years must move too, or its side of the shared border would stay behind.
                var left = changed.Select(k => (k, Points: Points(result[list[k]]).Where(area.Contains).Except(Points(moved[k])).ToHashSet())).ToList();
                var more = Enumerable.Range(0, result.Length).Where(i => !chosen.Contains(i) && Near(i)).AsParallel()
                    .Where(i => left.Any(m => years[i].From <= years[list[m.k]].To && years[i].To >= years[list[m.k]].From && m.Points.Overlaps(Points(result[i])))).ToList();
                if (more.Count > 0) { chosen.UnionWith(more); continue; }
                foreach (int k in changed) { result[list[k]] = moved[k]; used[list[k]].Add(r); }
                onRiver.UnionWith(changed.SelectMany(k => Points(moved[k]).Where(area.Contains).Except(Points(shapes[list[k]]))));
                break;
            }
        }
        return (result, onRiver, used.Select(u => u.ToArray()).ToArray());
    }

    private static IEnumerable<Coordinate> Points(Geometry g) => g.Coordinates;

    private static (int, int) Cell(Coordinate c) => ((int)Math.Floor(c.X * 5), (int)Math.Floor(c.Y * 5));
}
