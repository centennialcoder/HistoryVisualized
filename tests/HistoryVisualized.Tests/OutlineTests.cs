using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class OutlineTests
{
    private static Geometry Box(double west, double south, double east, double north) => GeometryFactory.Default.ToGeometry(new Envelope(west, east, south, north));
    private static Dependencies.Part Land(string name, int from, int to, Geometry shape, int line = -1) => new(new(0, name, from, to, shape, null, 0), line);

    [Fact]
    public void AnOutlineFollowsTheMembersAndThePartOfAStateInside()
    {
        var lines = Dependencies.Read(["land,overlord,class,from,to,note,citation,url", "Saxony,Empire,member,1,4,Note,Saxony,https://example.org/", "Saxony,Empire,imperial state,5,9,Note,Saxony,https://example.org/",
            "Milan,Empire,vassal,1,9,Note,Milan,https://example.org/"]);
        var listed = AddedShapes.Read(["land,from,to,shape,taken from,wikipedia,wikidata,note", "outline:Empire,1,9,in 20 0 22 2,Prussia,,,Note"]);
        Assert.All(listed, l => Assert.True(Outlines.IsOutline(l)));
        var result = Outlines.Build("Empire", 1, 9, [Land("Saxony", 1, 4, Box(0, 0, 2, 2), 0), Land("Saxony", 5, 6, Box(0, 0, 2, 2), 1), Land("Empire Minor States", 1, 9, Box(2.01, 0, 4, 2)),
            Land("Milan", 1, 9, Box(10, 0, 12, 2), 2), Land("Prussia", 5, 9, Box(21, 0, 30, 2)), Land("France", 1, 9, Box(-9, 0, 0, 2))], lines, listed, l => GeometryFactory.Default.ToGeometry(l.Shape[0].Box));
        Assert.Equal([(1, 4), (5, 6), (7, 9)], result.Select(r => (r.From, r.To)));
        bool Has(int i, double x) => result[i].Geometry.Contains(new Point(x, 1));
        Assert.True(Has(0, 1) && Has(0, 2.005) && Has(0, 3), "Two members and the narrow gap between them");
        Assert.False(Has(0, 11) || Has(0, 21.5) || Has(0, -1), "A vassal, Prussia before its time and France");
        Assert.True(Has(1, 21.5) && !Has(1, 25), "Only the part of Prussia inside");
        Assert.True(!Has(2, 1) && Has(2, 3));
    }
}
