using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace HistoryVisualized.Import;

/// <summary>The size of the land in an outline that reaches out to sea.</summary>
public sealed class LandArea
{
    private readonly STRtree<Geometry> sea = new();

    /// <param name="water">The sea, and lakes too large to count as land.</param>
    public LandArea(IEnumerable<Polygon> water)
    {
        foreach (var piece in water.AsParallel().Select(TreatyZones.OnGrid).Where(p => !p.IsEmpty)) sea.Insert(piece.EnvelopeInternal, piece);
        sea.Build();
    }

    public double Km2(Geometry g) => TreatyZones.Km2(g) - TreatyZones.Parts(TreatyZones.OnGrid(g)).AsParallel()
        .Sum(part => sea.Query(part.EnvelopeInternal).Sum(piece => TreatyZones.Km2(TreatyZones.Common(part, piece))));
}
