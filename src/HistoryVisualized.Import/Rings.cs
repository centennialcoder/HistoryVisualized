using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

/// <summary>Joins border lines end to end into closed rings, and rings into polygons.</summary>
public static class Rings
{
    /// <summary>Returns null if the lines leave a gap, because guessing the missing border would be wrong.</summary>
    public static List<Coordinate[]>? Join(IEnumerable<Coordinate[]> lines)
    {
        var rings = new List<Coordinate[]>();
        var open = new List<Coordinate[]>();
        foreach (var line in lines)
            (line[0].Equals2D(line[^1]) ? rings : open).Add(line);

        var ends = new Dictionary<Coordinate, List<int>>();
        for (int i = 0; i < open.Count; i++)
            foreach (var end in new[] { open[i][0], open[i][^1] })
                (ends.TryGetValue(end, out var list) ? list : ends[end] = []).Add(i);

        var used = new bool[open.Count];
        for (int first = 0; first < open.Count; first++)
        {
            if (used[first]) continue;
            used[first] = true;
            // Reaching a point already on the path closes a ring, which also handles rings that touch at a point.
            var path = new List<Coordinate[]> { open[first] };
            while (path.Count > 0)
            {
                var tip = path[^1][^1];
                int start = path.FindIndex(p => p[0].Equals2D(tip));
                if (start >= 0)
                {
                    rings.Add([.. path[start..].SelectMany(p => p.Take(p.Length - 1)), tip]);
                    path.RemoveRange(start, path.Count - start);
                    continue;
                }
                int next = ends[tip].FindIndex(i => !used[i]);
                if (next < 0) return null;
                int line = ends[tip][next];
                used[line] = true;
                path.Add(open[line][0].Equals2D(tip) ? open[line] : [.. open[line].Reverse()]);
            }
        }
        return rings;
    }

    /// <summary>Puts each hole in the smallest outer ring around it.</summary>
    public static MultiPolygon Assemble(IReadOnlyList<Coordinate[]> outers, IReadOnlyList<Coordinate[]> inners)
    {
        var factory = GeometryFactory.Default;
        var shells = outers.Where(r => r.Length >= 4).Select(r => factory.CreateLinearRing(r))
            .Select(r => (Ring: r, Area: Math.Abs(Area.OfRingSigned(r.Coordinates)), Holes: new List<LinearRing>()))
            .OrderBy(s => s.Area).ToList();
        foreach (var hole in inners.Where(r => r.Length >= 4))
        {
            double area = Math.Abs(Area.OfRingSigned(hole));
            var box = factory.CreateLinearRing(hole);
            var middle = hole[hole.Length / 2];
            var home = shells.FirstOrDefault(s => s.Area > area
                && s.Ring.EnvelopeInternal.Contains(box.EnvelopeInternal)
                && PointLocation.IsInRing(middle, s.Ring.Coordinates));
            home.Holes?.Add(box);
        }
        return factory.CreateMultiPolygon(shells.Select(s => factory.CreatePolygon(s.Ring, [.. s.Holes])).ToArray());
    }

    /// <summary>Area on a sphere, in km².</summary>
    public static double SquareKilometers(MultiPolygon shape)
    {
        static double Ring(LineString ring)
        {
            const double toRadians = Math.PI / 180;
            double sum = 0;
            var c = ring.Coordinates;
            for (int i = 0; i + 1 < c.Length; i++)
                sum += (c[i + 1].X - c[i].X) * toRadians
                    * (2 + Math.Sin(c[i].Y * toRadians) + Math.Sin(c[i + 1].Y * toRadians));
            return Math.Abs(sum * 6371.0 * 6371.0 / 2);
        }
        return shape.Geometries.Cast<Polygon>().Sum(p => Ring(p.ExteriorRing) - p.InteriorRings.Sum(Ring));
    }
}
