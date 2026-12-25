using HistoryVisualized.Import;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

public class OhmTests
{
    private static Dictionary<string, string> Tags(params string[] kv) =>
        kv.Chunk(2).ToDictionary(p => p[0], p => p[1]);

    private static readonly CommonsLicenses Commons = new(new Dictionary<string, string>
    {
        ["Old atlas.jpg"] = "Public domain", ["New map.svg"] = "CC BY-SA 3.0", ["Credited.png"] = "CC BY 4.0",
        ["Gone.png"] = CommonsLicenses.NotFound,
    });

    [Theory]
    [InlineData("https://commons.wikimedia.org/wiki/File:Old_atlas.jpg", "CC0-1.0")]
    [InlineData("https://en.wikipedia.org/wiki/Somewhere", "CC0-1.0")]
    [InlineData("https://commons.wikimedia.org/wiki/File:Credited.png", "CC-BY-4.0")]
    [InlineData("https://en.wikipedia.org/wiki/Trieste#/media/File:New_map.svg", null)]
    [InlineData("https://upload.wikimedia.org/wikipedia/commons/4/4d/New%20map.svg", null)]
    [InlineData("https://commons.wikimedia.org/wiki/File:Old_atlas.jpg;https://commons.wikimedia.org/wiki/File:new_map.svg", null)]
    [InlineData("https://commons.wikimedia.org/wiki/File:Gone.png", null)]
    [InlineData("https://commons.wikimedia.org/wiki/File:Never_looked_up.png", null)]
    public void WikimediaMapsMustHaveAnAllowedLicense(string source, string? expected)
    {
        Assert.Equal(expected, OhmLicense.Resolve(Tags("source", source), Commons).License);
        if (expected is null) Assert.Null(OhmLicense.Resolve(Tags("source", source, "license", "CC0"), Commons).License);
    }

    [Theory]
    [InlineData("license", "CC0", "CC0-1.0")]
    [InlineData("licence", "CC0-1.0", "CC0-1.0")]
    [InlineData("licence", "CC BY 4.0", "CC-BY-4.0")]
    [InlineData("license", "CC-BY 4.0", "CC-BY-4.0")]
    [InlineData("license", "Creative Commons BY 4.0 International", "CC-BY-4.0")]
    [InlineData("source", "Droysens Allgemeiner Historischer Handatlas", "CC0-1.0")]
    [InlineData("licence", "Open Database License (ODC-ODbL)", null)]
    [InlineData("license", "ODbL", null)]
    [InlineData("license", "CC-BY-SA-4.0", null)]
    [InlineData("license", "CC-BY-NC 4.0", null)]
    [InlineData("license", "CC-BY (NLS): Reproduced with the permission of the National Library of Scotland", null)]
    [InlineData("source", "OSM Contributors", null)]
    [InlineData("source:name", "openstreetmap;https://example.org", null)]
    public void LicenseTags(string key, string value, string? expected) =>
        Assert.Equal(expected, OhmLicense.Resolve(Tags(key, value), Commons).License);

    [Fact]
    public void ConflictingLicenseTagsAreRefused() =>
        Assert.Null(OhmLicense.Resolve(Tags("license", "CC0", "licence", "ODbL"), Commons).License);

    [Fact]
    public void ExplicitLicenseBeatsOpenStreetMapSource() =>
        Assert.Equal("CC0-1.0", OhmLicense.Resolve(Tags("license", "CC0", "source", "OSM"), Commons).License);

    [Theory]
    [InlineData("1798-03-04", 1798)]
    [InlineData("1648-10-24", 1649)]
    [InlineData("1990-07-01", 1990)]
    [InlineData("0330", 330)]
    [InlineData("-0146", -146)]
    [InlineData("-0001-10", 1)]
    public void StartYears(string date, int year) => Assert.Equal(year, OhmDate.FirstYear(date));

    [Theory]
    [InlineData("1798-03-04", 1797)]
    [InlineData("1648-10-24", 1648)]
    [InlineData("1990-07-01", 1989)]
    [InlineData("0329", 329)]
    [InlineData("0001-02", -1)]
    [InlineData(null, 2024)]
    [InlineData("2030", 2024)]
    public void EndYears(string? date, int year) => Assert.Equal(year, OhmDate.LastYear(date, 2024));

    [Fact]
    public void LinesJoinInAnyOrderAndDirection()
    {
        Coordinate[] L(params double[] v) => v.Chunk(2).Select(p => new Coordinate(p[0], p[1])).ToArray();
        var rings = Rings.Join([L(0, 0, 4, 0), L(4, 4, 4, 0), L(0, 0, 0, 4, 4, 4), L(1, 1, 2, 1, 2, 2, 1, 1)]);
        Assert.Equal(2, rings!.Count);
        Assert.All(rings, r => Assert.True(r[0].Equals2D(r[^1])));
        Assert.Null(Rings.Join([L(0, 0, 4, 0), L(4, 0, 4, 4)]));
    }

    [Fact]
    public void RingsTouchingAtAPointStaySeparate()
    {
        Coordinate[] L(params double[] v) => v.Chunk(2).Select(p => new Coordinate(p[0], p[1])).ToArray();
        var rings = Rings.Join([L(0, 0, 2, 0, 1, 1), L(1, 1, 0, 0), L(1, 1, 0, 2), L(0, 2, 2, 2, 1, 1)]);
        Assert.Equal(2, rings!.Count);
    }

    [Fact]
    public void HolesGoToTheSmallestRingAroundThem()
    {
        Coordinate[] Square(double a, double b) => [new(a, a), new(b, a), new(b, b), new(a, b), new(a, a)];
        var shape = Rings.Assemble([Square(0, 10), Square(4, 6)], [Square(2, 8), Square(4.5, 5)]);
        Assert.Equal(100 - 36 + 4 - 0.25, shape.Area, 6);
    }

    [Fact]
    public void AreaIsOnASphere()
    {
        var degree = Rings.Assemble([[new(0, 0), new(1, 0), new(1, 1), new(0, 1), new(0, 0)]], []);
        Assert.InRange(Rings.SquareKilometers(degree), 12300, 12400);
    }

    [Theory]
    [InlineData("node/1", 10, 50, "testbed", true)]
    [InlineData("node/1", -42.71, 69.94, "place", true)] // Townvilleopolis, on the ice sheet
    [InlineData("node/2137014745", -90.08, 49.64, "place", true)]
    [InlineData("node/1", -51.1, 69.22, "place", false)] // Ilulissat, a real town in Greenland
    public void RecognizesTestCities(string record, double lon, double lat, string tag, bool expected) =>
        Assert.Equal(expected, OhmImporter.IsTestEntry(record, lon, lat, new Dictionary<string, string> { [tag] = "yes" }));

    [Theory]
    [InlineData("Q1", "en:Duchy of Carinthia", "Q1")]
    [InlineData("Q2", "", "Q2")] // no page, so the Wikidata link stays
    [InlineData("Q3", "", "")] // the id of a person, entered by mistake
    [InlineData("Q4", "", "Q4")] // not looked up yet
    public void LinksStatesToWikipedia(string id, string wikipedia, string wikidata) =>
        Assert.Equal((wikipedia, wikidata), OhmImporter.Links(id, new Dictionary<string, string>
            { ["Q1"] = "en:Duchy of Carinthia", ["Q2"] = "", ["Q3"] = Wikidata.Person }));
}
