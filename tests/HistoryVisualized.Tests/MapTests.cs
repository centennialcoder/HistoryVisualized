using System.Text.Json;
using HistoryVisualized.Import;
using NetTopologySuite.Algorithm.Locate;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Tests;

/// <summary>Looks in the finished map data for the owner of a place in a year. Skipped where the data has not been made or downloaded.</summary>
public class MapTests
{
    private const string US = "United States of America", Britain = "British Colonial Empire", Spain = "Spanish Empire",
        SpainUS = "Disputed: United States and Spain", BritainUS = "Disputed: United States and Britain", TexasMexico = "Disputed: Texas and Mexico", MexicoUS = "Disputed: United States and Mexico",
        Oregon = "Oregon Country: open to the United States and Britain", Mexico1824 = "Federated Republic of Mexico", Mexico1836 = "Centralist Republic of Mexico", Mexico1846 = "Second Federal Republic of Mexico";

    private sealed record Shape(string Name, int From, int To, Geometry Geometry);

    private static readonly Lazy<List<Shape>> Map = new(() =>
    {
        string folder = Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders");
        using var index = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "index.json")));
        var chunks = new Dictionary<int, JsonDocument>();
        return index.RootElement.GetProperty("borders").EnumerateArray().Where(b => b.GetProperty("to").GetInt32() >= 1783 && !b.GetProperty("umbrella").GetBoolean()).Select(b =>
        {
            int chunk = b.GetProperty("chunk").GetInt32();
            if (!chunks.TryGetValue(chunk, out var doc)) chunks[chunk] = doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, $"{chunk}.json")));
            return new Shape(b.GetProperty("name").GetString()!, b.GetProperty("from").GetInt32(), b.GetProperty("to").GetInt32(), GeoJson.ToGeometry(doc.RootElement.GetProperty(b.GetProperty("id").GetInt32().ToString())));
        }).ToList();
    });

    private static string Owner(double lon, double lat, int year)
    {
        var point = new Coordinate(lon, lat);
        return string.Join(" + ", Map.Value.Where(s => s.From <= year && year <= s.To && s.Geometry.EnvelopeInternal.Contains(point)
            && SimplePointInAreaLocator.Locate(point, s.Geometry) != Location.Exterior).Select(s => s.Name).Order());
    }

    [MapTheory]
    // Treaty of Paris, 1783
    [InlineData("Detroit", -83.1, 42.4, 1783, US), InlineData("Detroit", -83.1, 42.4, 1795, US)]
    [InlineData("Chicago", -87.7, 41.8, 1783, US), InlineData("Montreal", -73.6, 45.5, 1783, Britain), InlineData("Toronto", -79.4, 43.7, 1783, Britain)]
    [InlineData("Saint Louis", -90.4, 38.6, 1783, Spain), InlineData("Vermont", -72.7, 44, 1790, "Vermont Republic"), InlineData("Vermont", -72.7, 44, 1791, US)]
    // Treaty of San Lorenzo
    [InlineData("Natchez", -91.2, 31.6, 1795, SpainUS), InlineData("Natchez", -91.2, 31.6, 1796, US)]
    // Louisiana
    [InlineData("New Orleans", -90.08, 29.93, 1800, Spain), InlineData("New Orleans", -90.08, 29.93, 1803, "French Louisiana"), InlineData("New Orleans", -90.08, 29.93, 1804, US)]
    [InlineData("Nebraska", -99, 41, 1800, Spain), InlineData("Nebraska", -99, 41, 1803, "French Louisiana"), InlineData("Nebraska", -99, 41, 1804, US)]
    // Convention of 1818
    [InlineData("Fargo", -97, 46.9, 1818, Britain), InlineData("Fargo", -97, 46.9, 1819, US)]
    [InlineData("Portland", -122.7, 45.5, 1818, ""), InlineData("Portland", -122.7, 45.5, 1819, Oregon)]
    // West Florida and Florida
    [InlineData("Mobile", -88.1, 30.7, 1803, Spain), InlineData("Mobile", -88.1, 30.7, 1804, SpainUS), InlineData("Mobile", -88.1, 30.7, 1821, US)]
    [InlineData("Orlando", -81.4, 28.5, 1820, Spain), InlineData("Orlando", -81.4, 28.5, 1821, US), InlineData("Everglades", -81, 26.3, 1842, US)]
    // Texas
    [InlineData("Austin", -97.7, 30.3, 1821, Spain), InlineData("Austin", -97.7, 30.3, 1835, Mexico1824), InlineData("Austin", -97.7, 30.3, 1836, "Republic of Texas")]
    [InlineData("Austin", -97.7, 30.3, 1845, "Republic of Texas"), InlineData("Austin", -97.7, 30.3, 1846, US), InlineData("Austin", -97.7, 30.3, 1862, "Confederate States of America"), InlineData("Austin", -97.7, 30.3, 1866, US)]
    [InlineData("Laredo", -99.3, 27.7, 1835, Mexico1824), InlineData("Laredo", -99.3, 27.7, 1836, TexasMexico), InlineData("Laredo", -99.3, 27.7, 1847, MexicoUS), InlineData("Laredo", -99.3, 27.7, 1848, US)]
    // Webster-Ashburton
    [InlineData("Fort Kent", -68.6, 47.2, 1842, BritainUS), InlineData("Fort Kent", -68.6, 47.2, 1843, US), InlineData("Lake Temiscouata", -68.8, 47.65, 1842, BritainUS), InlineData("Lake Temiscouata", -68.8, 47.65, 1843, Britain)]
    // Oregon Treaty
    [InlineData("Portland", -122.7, 45.5, 1846, Oregon), InlineData("Portland", -122.7, 45.5, 1847, US), InlineData("Kamloops", -120.3, 50.7, 1846, Oregon), InlineData("Kamloops", -120.3, 50.7, 1847, Britain)]
    [InlineData("Victoria", -123.5, 48.5, 1847, Britain), InlineData("San Juan Islands", -122.9, 48.63, 1860, BritainUS), InlineData("San Juan Islands", -122.9, 48.63, 1873, US)]
    // Guadalupe Hidalgo
    [InlineData("Los Angeles", -118.2, 34.05, 1847, Mexico1846), InlineData("Los Angeles", -118.2, 34.05, 1848, US), InlineData("Salt Lake City", -111.9, 40.6, 1847, Mexico1846), InlineData("Salt Lake City", -111.9, 40.6, 1848, US)]
    // Gadsden
    [InlineData("Tucson", -110.9, 32.2, 1853, Mexico1846), InlineData("Tucson", -110.9, 32.2, 1854, US), InlineData("Mesilla", -107.5, 32.2, 1853, MexicoUS), InlineData("Mesilla", -107.5, 32.2, 1854, US)]
    [InlineData("Nogales, Mexico", -110.9, 31.1, 1853, Mexico1846), InlineData("Nogales, Mexico", -110.9, 31.1, 1854, Mexico1846)]
    // Alaska
    [InlineData("Fairbanks", -147.7, 64.8, 1826, "Russian Empire"), InlineData("Fairbanks", -147.7, 64.8, 1866, "Russian Empire"), InlineData("Fairbanks", -147.7, 64.8, 1867, US), InlineData("Attu", 173, 52.9, 1867, US)]
    [InlineData("Haida Gwaii", -132.2, 53.6, 1846, Oregon), InlineData("Haida Gwaii", -132.2, 53.6, 1867, Britain), InlineData("Haida Gwaii", -132.2, 53.6, 2026, "Canada"), InlineData("Prince of Wales Island", -132.8, 55.6, 1867, US)]
    // Treaty of Paris, 1898
    [InlineData("Puerto Rico", -66.4, 18.2, 1898, "Kingdom of Spain"), InlineData("Puerto Rico", -66.4, 18.2, 1899, US), InlineData("Manila", 121.1, 14.7, 1898, "Kingdom of Spain"), InlineData("Manila", 121.1, 14.7, 1899, US)]
    [InlineData("Guam", 144.78, 13.45, 1898, "Kingdom of Spain"), InlineData("Guam", 144.78, 13.45, 1899, US), InlineData("Cuba", -79, 22, 1899, "Cuba (US military government)"), InlineData("Cuba", -79, 22, 1902, "Republic of Cuba")]
    // The Civil War
    [InlineData("Atlanta", -84.4, 33.7, 1861, "Confederate States of America"), InlineData("Atlanta", -84.4, 33.7, 1866, US), InlineData("Denver", -105, 39.7, 1862, US)]
    public void EachPlaceHasTheOwnerSetByTreaty(string place, double lon, double lat, int year, string owner) => Assert.Equal((place, year, owner), (place, year, Owner(lon, lat, year)));

    [MapTheory]
    [InlineData(1783, Britain), InlineData(1850, Britain), InlineData(1900, Britain), InlineData(1931, Britain), InlineData(1932, "Canada"), InlineData(2026, "Canada")]
    public void EveryIslandInTheGreatLakesBelongsToOneSide(int year, string canada)
    {
        (string, double, double)[] american = [("Isle Royale", -88.9, 48.0), ("Beaver", -85.55, 45.66), ("Drummond", -83.6, 46.0), ("Mackinac", -84.62, 45.865), ("Washington", -86.9, 45.38), ("Madeline", -90.7, 46.82), ("Stockton", -90.55, 46.94),
            ("South Bass", -82.82, 41.65), ("Kelleys", -82.7, 41.605), ("Grand Island, New York", -78.96, 43.02), ("Harsens", -82.58, 42.6), ("Grosse Ile", -83.15, 42.13), ("North Manitou", -86.02, 45.12), ("South Manitou", -86.12, 45.02), ("Sugar", -84.2, 46.43), ("Neebish", -84.15, 46.28), ("North Fox", -85.78, 45.48)];
        (string, double, double)[] canadian = [("Manitoulin", -82.3, 45.75), ("Cockburn", -83.33, 45.92), ("St. Joseph", -83.95, 46.22), ("Michipicoten", -85.75, 47.75), ("Pelee", -82.67, 41.78), ("Wolfe", -76.45, 44.17), ("Amherst", -76.7, 44.15), ("Walpole", -82.5, 42.55), ("St. Ignace", -87.9, 48.8), ("Slate", -87.0, 48.66)];
        Assert.All(american, i => Assert.Equal((i.Item1, US), (i.Item1, Owner(i.Item2, i.Item3, year))));
        Assert.All(canadian, i => Assert.Equal((i.Item1, canada), (i.Item1, Owner(i.Item2, i.Item3, year))));
    }

    /// <summary>A grid over the United States of today: every place has one owner in every year, not none and not two. Oregon had none before 1819.</summary>
    [MapTheory]
    [InlineData(1783), InlineData(1800), InlineData(1805), InlineData(1819), InlineData(1821), InlineData(1836), InlineData(1840), InlineData(1846), InlineData(1848), InlineData(1854), InlineData(1861), InlineData(1863), InlineData(1865), InlineData(1870), InlineData(1890), InlineData(1920), InlineData(1960), InlineData(2026)]
    public void TheUnitedStatesHasNoGapsAndNoOverlaps(int year)
    {
        var wrong = from lon in Enumerable.Range(0, 60).Select(i => -124.03 + i)
                    from lat in Enumerable.Range(0, 24).Select(i => 25.53 + i)
                    where Map.Value.Any(s => s.Name == US && s.To == 2026 && s.Geometry.EnvelopeInternal.Contains(lon, lat) && SimplePointInAreaLocator.Locate(new Coordinate(lon, lat), s.Geometry) != Location.Exterior)
                    let owner = Owner(lon, lat, year)
                    where owner.Contains(" + ") || owner == "" && !(year < 1819 && lat > 42 && lon < -106)
                    select $"{lon} {lat}: {(owner == "" ? "nobody" : owner)}";
        Assert.Empty(wrong);
    }

    [MapFact]
    public void NoFortIsLeftInNorthAmerica()
    {
        var land = new Envelope(-125, -60, 31, 60);
        Assert.DoesNotContain(Map.Value, s => s.Name == "North West Company");
        Assert.DoesNotContain(Map.Value.Where(s => s.From >= 1783 && s.Name is US or Britain or Spain).SelectMany(s => TreatyZones.Parts(s.Geometry), (s, p) => (s, p)),
            x => land.Contains(x.p.EnvelopeInternal) && x.p.NumPoints is 5 && TreatyZones.Km2(x.p) is > 100 and < 3000);
    }
}

file static class MapData
{
    public static string? Missing => File.Exists(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders", "index.json")) ? null : "The map data has not been made yet.";
}

public sealed class MapTheoryAttribute : TheoryAttribute { public MapTheoryAttribute() => Skip = MapData.Missing; }
public sealed class MapFactAttribute : FactAttribute { public MapFactAttribute() => Skip = MapData.Missing; }
