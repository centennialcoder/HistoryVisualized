using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class RiverNameTests
{
    [Theory]
    [InlineData("Donau", "Danube", "Danube")]
    [InlineData("Rhône", "Rhne", "Rhône")] // the English name lost its accented letter
    [InlineData("Rhne", "Rhne", "Rhône")]
    [InlineData("Rhin", "Rhein", "Rhine")]
    [InlineData("Huang", "Yellow", "Yellow River")]
    [InlineData("São  Francisco", "São  Francisco", "São Francisco")]
    [InlineData("Elbe", null, "Elbe")]
    [InlineData("Suez Canal", "Suez Canal", null)]
    [InlineData(null, null, null)]
    public void PicksAnEnglishName(string? name, string? english, string? expected) => Assert.Equal(expected, RiverNames.Label(name, english));

    [Fact]
    public void SmoothingRemovesWigglesButKeepsTheCourseAndTheEnds()
    {
        var river = Enumerable.Range(0, 201).Select(i => new Coordinate(i * 0.1, i % 2 * 0.3)).ToArray();
        var curve = RiverLabels.Smooth(river, 5)!;
        Assert.All(curve[1..^1], c => Assert.InRange(c.Y, 0, 0.3));
        Assert.Equal((0.0, 20.0), (Math.Round(curve[0].X, 6), Math.Round(curve[^1].X, 6)));
        Assert.True(curve.Length < 20);
        Assert.Null(RiverLabels.Smooth(river[..3], 3)); // too short for a name
    }
}
