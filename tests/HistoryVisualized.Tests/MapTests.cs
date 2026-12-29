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
        NewCaledonia = "New Caledonia (Hudson's Bay Company)", Union = "Province of Canada", Rupert = "Rupert's Land", Northwest = "North-Western Territory", Columbia = "British Columbia",
        Oregon = "Oregon Country: open to the United States and Britain", Mexico1824 = "Federated Republic of Mexico", Mexico1836 = "Centralist Republic of Mexico", Mexico1846 = "Second Federal Republic of Mexico";

    private sealed record Shape(string Name, int From, int To, bool Umbrella, double Km2, Geometry Geometry);

    private static readonly Lazy<List<Shape>> Map = new(() => Read(1783)), AllYears = new(() => Read(int.MinValue));

    private static List<Shape> Read(int since)
    {
        string folder = Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders");
        using var index = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "index.json")));
        var chunks = new Dictionary<int, JsonDocument>();
        return index.RootElement.GetProperty("borders").EnumerateArray().Where(b => b.GetProperty("to").GetInt32() >= since).Select(b =>
        {
            int chunk = b.GetProperty("chunk").GetInt32();
            if (!chunks.TryGetValue(chunk, out var doc)) chunks[chunk] = doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, $"{chunk}.json")));
            return new Shape(b.GetProperty("name").GetString()!, b.GetProperty("from").GetInt32(), b.GetProperty("to").GetInt32(), b.GetProperty("umbrella").GetBoolean(), b.GetProperty("area").GetDouble(), GeoJson.ToGeometry(doc.RootElement.GetProperty(b.GetProperty("id").GetInt32().ToString())));
        }).ToList();
    }

    private static string Owner(double lon, double lat, int year, bool umbrella = false)
    {
        var point = new Coordinate(lon, lat);
        return string.Join(" + ", Map.Value.Where(s => s.Umbrella == umbrella && s.From <= year && year <= s.To && s.Geometry.EnvelopeInternal.Contains(point)
            && SimplePointInAreaLocator.Locate(point, s.Geometry) != Location.Exterior).Select(s => s.Name).Order());
    }

    [MapTheory]
    // Treaty of Paris, 1783
    [InlineData("Detroit", -83.1, 42.4, 1783, US), InlineData("Detroit", -83.1, 42.4, 1795, US)]
    [InlineData("Chicago", -87.7, 41.8, 1783, US), InlineData("Montreal", -73.6, 45.5, 1783, "Quebec"), InlineData("Toronto", -79.4, 43.7, 1783, "Quebec")]
    [InlineData("Saint Louis", -90.4, 38.6, 1783, "Louisiana"), InlineData("Vermont", -72.7, 44, 1790, "Vermont Republic"), InlineData("Vermont", -72.7, 44, 1791, US)]
    // Treaty of San Lorenzo
    [InlineData("Natchez", -91.2, 31.6, 1795, SpainUS), InlineData("Natchez", -91.2, 31.6, 1796, US)]
    // Louisiana
    [InlineData("New Orleans", -90.08, 29.93, 1800, "Louisiana"), InlineData("New Orleans", -90.08, 29.93, 1803, "Louisiana"), InlineData("New Orleans", -90.08, 29.93, 1804, US)]
    [InlineData("Nebraska", -99, 41, 1800, "Louisiana"), InlineData("Nebraska", -99, 41, 1803, "Louisiana"), InlineData("Nebraska", -99, 41, 1804, US)]
    // Convention of 1818
    [InlineData("Fargo", -97, 46.9, 1818, Rupert), InlineData("Fargo", -97, 46.9, 1819, US)]
    [InlineData("Portland", -122.7, 45.5, 1818, ""), InlineData("Portland", -122.7, 45.5, 1819, Oregon)]
    // West Florida and Florida
    [InlineData("Mobile", -88.1, 30.7, 1803, "Spanish Florida"), InlineData("Mobile", -88.1, 30.7, 1804, SpainUS), InlineData("Mobile", -88.1, 30.7, 1821, US)]
    [InlineData("Orlando", -81.4, 28.5, 1820, "Spanish Florida"), InlineData("Orlando", -81.4, 28.5, 1821, US), InlineData("Everglades", -81, 26.3, 1842, US)]
    // Texas
    [InlineData("Austin", -97.7, 30.3, 1821, "New Spain"), InlineData("Austin", -97.7, 30.3, 1835, Mexico1824), InlineData("Austin", -97.7, 30.3, 1836, "Republic of Texas")]
    [InlineData("Austin", -97.7, 30.3, 1845, "Republic of Texas"), InlineData("Austin", -97.7, 30.3, 1846, US), InlineData("Austin", -97.7, 30.3, 1862, "Confederate States of America"), InlineData("Austin", -97.7, 30.3, 1866, US)]
    [InlineData("Laredo", -99.3, 27.7, 1835, Mexico1824), InlineData("Laredo", -99.3, 27.7, 1836, TexasMexico), InlineData("Laredo", -99.3, 27.7, 1847, MexicoUS), InlineData("Laredo", -99.3, 27.7, 1848, US)]
    // Webster-Ashburton
    [InlineData("Fort Kent", -68.6, 47.2, 1842, BritainUS), InlineData("Fort Kent", -68.6, 47.2, 1843, US), InlineData("Lake Temiscouata", -68.8, 47.65, 1842, BritainUS), InlineData("Lake Temiscouata", -68.8, 47.65, 1843, Union)]
    // Oregon Treaty
    [InlineData("Portland", -122.7, 45.5, 1846, Oregon), InlineData("Portland", -122.7, 45.5, 1847, US), InlineData("Kamloops", -120.3, 50.7, 1846, Oregon), InlineData("Kamloops", -120.3, 50.7, 1847, NewCaledonia)]
    [InlineData("Victoria", -123.5, 48.5, 1847, NewCaledonia), InlineData("San Juan Islands", -122.9, 48.63, 1860, BritainUS), InlineData("San Juan Islands", -122.9, 48.63, 1873, US)]
    // Guadalupe Hidalgo
    [InlineData("Los Angeles", -118.2, 34.05, 1847, Mexico1846), InlineData("Los Angeles", -118.2, 34.05, 1848, US), InlineData("Salt Lake City", -111.9, 40.6, 1847, Mexico1846), InlineData("Salt Lake City", -111.9, 40.6, 1848, US)]
    // Gadsden
    [InlineData("Tucson", -110.9, 32.2, 1853, Mexico1846), InlineData("Tucson", -110.9, 32.2, 1854, US), InlineData("Mesilla", -107.5, 32.2, 1853, MexicoUS), InlineData("Mesilla", -107.5, 32.2, 1854, US)]
    [InlineData("Nogales, Mexico", -110.9, 31.1, 1853, Mexico1846), InlineData("Nogales, Mexico", -110.9, 31.1, 1854, Mexico1846)]
    // Alaska
    [InlineData("Fairbanks", -147.7, 64.8, 1826, "Russian America"), InlineData("Fairbanks", -147.7, 64.8, 1866, "Russian America"), InlineData("Fairbanks", -147.7, 64.8, 1867, US), InlineData("Attu", 173, 52.9, 1867, US)]
    [InlineData("Haida Gwaii", -132.2, 53.6, 1846, Oregon), InlineData("Haida Gwaii", -132.2, 53.6, 1867, Columbia), InlineData("Haida Gwaii", -132.2, 53.6, 2026, "Canada"), InlineData("Prince of Wales Island", -132.8, 55.6, 1867, US)]
    // Treaty of Paris, 1898
    [InlineData("Puerto Rico", -66.4, 18.2, 1898, "Puerto Rico"), InlineData("Puerto Rico", -66.4, 18.2, 1899, "Puerto Rico"), InlineData("Manila", 121.1, 14.7, 1898, "Philippines"), InlineData("Manila", 121.1, 14.7, 1899, "Philippines")]
    [InlineData("Guam", 144.78, 13.45, 1898, "Guam"), InlineData("Guam", 144.78, 13.45, 1899, "Guam"), InlineData("Cuba", -79, 22, 1899, "Cuba"), InlineData("Cuba", -79, 22, 1902, "Republic of Cuba")]
    // Constitutional Act, 1791, Act of Union, 1840, and Confederation, 1867
    [InlineData("Toronto", -79.4, 43.7, 1791, "Quebec"), InlineData("Toronto", -79.4, 43.7, 1792, "Upper Canada"), InlineData("Toronto", -79.4, 43.7, 1840, "Upper Canada"), InlineData("Toronto", -79.4, 43.7, 1841, Union), InlineData("Toronto", -79.4, 43.7, 1866, Union), InlineData("Toronto", -79.4, 43.7, 1867, "Canada")]
    [InlineData("Montreal", -73.6, 45.5, 1792, "Lower Canada"), InlineData("Montreal", -73.6, 45.5, 1840, "Lower Canada"), InlineData("Montreal", -73.6, 45.5, 1841, Union), InlineData("Montreal", -73.6, 45.5, 1867, "Canada")]
    [InlineData("Ottawa", -75.8, 45.3, 1800, "Upper Canada"), InlineData("Gatineau", -75.8, 45.6, 1800, "Lower Canada"), InlineData("Thunder Bay", -89.4, 48.5, 1800, "Upper Canada"), InlineData("Kenora", -94.5, 49.9, 1800, Rupert), InlineData("Anticosti", -63, 49.5, 1800, "Lower Canada")]
    // The Maritimes and Newfoundland
    [InlineData("Fredericton", -66.7, 45.95, 1783, "Nova Scotia"), InlineData("Fredericton", -66.7, 45.95, 1784, "New Brunswick"), InlineData("Fredericton", -66.7, 45.95, 1867, "Canada"), InlineData("Halifax", -63.7, 44.7, 1866, "Nova Scotia"), InlineData("Halifax", -63.7, 44.7, 1867, "Canada")]
    [InlineData("Cape Breton", -60.7, 46.4, 1820, "Cape Breton Island"), InlineData("Cape Breton", -60.7, 46.4, 1821, "Nova Scotia"), InlineData("Edmundston", -68.3, 47.5, 1842, BritainUS), InlineData("Edmundston", -68.3, 47.5, 1843, "New Brunswick")]
    [InlineData("Charlottetown", -63.2, 46.3, 1798, "St. John's Island"), InlineData("Charlottetown", -63.2, 46.3, 1872, "Prince Edward Island"), InlineData("Charlottetown", -63.2, 46.3, 1873, "Canada")]
    [InlineData("Labrador", -61, 53.5, 1808, "Lower Canada"), InlineData("Labrador", -61, 53.5, 1809, "Newfoundland"), InlineData("Labrador", -61, 53.5, 1948, "Newfoundland"), InlineData("Labrador", -61, 53.5, 1949, "Canada"), InlineData("Gander", -54.6, 48.9, 1948, "Newfoundland"), InlineData("Gander", -54.6, 48.9, 1949, "Canada"), InlineData("Resolution Island", -65, 61.55, 1860, Rupert)]
    // The later annexations
    [InlineData("Winnipeg", -97.2, 49.9, 1870, Rupert), InlineData("Winnipeg", -97.2, 49.9, 1871, "Canada"), InlineData("Moose Factory", -80.8, 51.1, 1870, Rupert), InlineData("Yellowknife", -114, 62.7, 1870, Northwest), InlineData("Yellowknife", -114, 62.7, 1871, "Canada"), InlineData("Whitehorse", -135.2, 60.8, 1871, "Canada")]
    [InlineData("Victoria", -123.5, 48.5, 1849, "Vancouver Island"), InlineData("Victoria", -123.5, 48.5, 1866, "Vancouver Island"), InlineData("Victoria", -123.5, 48.5, 1867, Columbia), InlineData("Victoria", -123.5, 48.5, 1871, Columbia), InlineData("Victoria", -123.5, 48.5, 1872, "Canada")]
    [InlineData("Kamloops", -120.3, 50.7, 1858, NewCaledonia), InlineData("Kamloops", -120.3, 50.7, 1859, Columbia), InlineData("Kamloops", -120.3, 50.7, 1872, "Canada"), InlineData("Dease Lake", -130, 58.4, 1863, Northwest), InlineData("Dease Lake", -130, 58.4, 1864, Columbia)]
    [InlineData("Baffin Island", -70, 68, 1881, "Canada"), InlineData("Ellesmere Island", -78, 80, 1900, "Canada"), InlineData("Victoria Island", -110, 71, 1931, "Canada"), InlineData("Ellesmere Island", -78, 80, 2026, "Canada")]
    // The Civil War
    [InlineData("Atlanta", -84.4, 33.7, 1861, "Confederate States of America"), InlineData("Atlanta", -84.4, 33.7, 1866, US), InlineData("Denver", -105, 39.7, 1862, US)]
    public void EachPlaceHasTheOwnerSetByTreaty(string place, double lon, double lat, int year, string owner) => Assert.Equal((place, year, owner), (place, year, Owner(lon, lat, year)));

    [MapTheory]
    [InlineData(1783, "Quebec"), InlineData(1800, "Upper Canada"), InlineData(1850, Union), InlineData(1900, "Canada"), InlineData(1931, "Canada"), InlineData(1932, "Canada"), InlineData(2026, "Canada")]
    public void EveryIslandInTheGreatLakesBelongsToOneSide(int year, string canada)
    {
        (string, double, double)[] american = [("Isle Royale", -88.9, 48.0), ("Beaver", -85.55, 45.66), ("Drummond", -83.6, 46.0), ("Mackinac", -84.62, 45.865), ("Washington", -86.9, 45.38), ("Madeline", -90.7, 46.82), ("Stockton", -90.55, 46.94),
            ("South Bass", -82.82, 41.65), ("Kelleys", -82.7, 41.605), ("Grand Island, New York", -78.96, 43.02), ("Harsens", -82.58, 42.6), ("Grosse Ile", -83.15, 42.13), ("North Manitou", -86.02, 45.12), ("South Manitou", -86.12, 45.02), ("Sugar", -84.2, 46.43), ("Neebish", -84.15, 46.28), ("North Fox", -85.78, 45.48)];
        (string, double, double)[] canadian = [("Manitoulin", -82.3, 45.75), ("Cockburn", -83.33, 45.92), ("St. Joseph", -83.95, 46.22), ("Michipicoten", -85.75, 47.75), ("Pelee", -82.67, 41.78), ("Wolfe", -76.45, 44.17), ("Amherst", -76.7, 44.15), ("Walpole", -82.5, 42.55), ("St. Ignace", -87.9, 48.8), ("Slate", -87.0, 48.66)];
        Assert.All(american, i => Assert.Equal((i.Item1, US), (i.Item1, Owner(i.Item2, i.Item3, year))));
        Assert.All(canadian, i => Assert.Equal((i.Item1, canada), (i.Item1, Owner(i.Item2, i.Item3, year))));
    }

    /// <summary>A land under an overlord, or beside an empire, is drawn on its own and not as a part of the empire.</summary>
    [MapTheory]
    [InlineData("Bucharest", 26.1, 44.4, 1835, "Principality of Wallachia"), InlineData("Iasi", 27.3, 47.1, 1835, "Principality of Moldavia"), InlineData("Kragujevac", 20.9, 44, 1835, "Principality of Serbia")]
    [InlineData("Alba Iulia", 23.6, 46.1, 1650, "Principality of Transylvania"), InlineData("Crimea", 34.2, 45.3, 1700, "Crimean Khanate"), InlineData("Tunis", 9.8, 36.3, 1800, "Beylik of Tunis"), InlineData("Sofia", 23.6, 42.7, 1890, "Principality of Bulgaria")]
    [InlineData("Kayseri", 35.5, 38.7, -10, "Kingdom of Cappadocia"), InlineData("Rennes", -2.5, 48.2, 830, "Kingdom of Brittany"), InlineData("Rouen", 0.7, 49.3, 1030, "Duchy of Normandy"), InlineData("Corte", 9.1, 42.3, 1760, "Corsican Republic")]
    public void TheLandIsDrawnOnItsOwn(string place, double lon, double lat, int year, string owner)
    {
        Assert.Equal((place, owner), (place, string.Join(" + ", AllYears.Value.Where(s => Covers(s, lon, lat, year)).Select(s => s.Name))));
    }

    private static bool Covers(Shape s, double lon, double lat, int year) => !s.Umbrella && s.From <= year && year <= s.To
        && s.Geometry.EnvelopeInternal.Contains(lon, lat) && SimplePointInAreaLocator.Locate(new Coordinate(lon, lat), s.Geometry) != Location.Exterior;

    /// <summary>A grid over the United States of today: every place has one owner in every year, not none and not two. Oregon had none before 1819.</summary>
    [MapTheory]
    [InlineData(1783), InlineData(1800), InlineData(1805), InlineData(1819), InlineData(1821), InlineData(1836), InlineData(1840), InlineData(1846), InlineData(1848), InlineData(1854), InlineData(1861), InlineData(1863), InlineData(1865), InlineData(1870), InlineData(1890), InlineData(1920), InlineData(1960), InlineData(2026)]
    public void TheUnitedStatesHasNoGapsAndNoOverlaps(int year)
    {
        var wrong = from lon in Enumerable.Range(0, 60).Select(i => -124.03 + i)
                    from lat in Enumerable.Range(0, 24).Select(i => 25.53 + i)
                    where Map.Value.Any(s => !s.Umbrella && s.Name == US && s.To == 2026 && s.Geometry.EnvelopeInternal.Contains(lon, lat) && SimplePointInAreaLocator.Locate(new Coordinate(lon, lat), s.Geometry) != Location.Exterior)
                    let owner = Owner(lon, lat, year)
                    where owner.Contains(" + ") || owner == "" && !(year < 1819 && lat > 42 && lon < -106)
                    select $"{lon} {lat}: {(owner == "" ? "nobody" : owner)}";
        Assert.Empty(wrong);
    }

    /// <summary>The same for the mainland of Canada south of 60 degrees. The far west and north-west had no owner by treaty before 1819 and 1825.</summary>
    [MapTheory]
    [InlineData(1783), InlineData(1790), InlineData(1800), InlineData(1819), InlineData(1826), InlineData(1841), InlineData(1848), InlineData(1859), InlineData(1865), InlineData(1867), InlineData(1871), InlineData(1872), InlineData(1890), InlineData(1931), InlineData(1932), InlineData(1949), InlineData(2026)]
    public void CanadaHasNoGapsAndNoOverlaps(int year)
    {
        var wrong = from lon in Enumerable.Range(0, 87).Select(i => -139.03 + i)
                    from lat in Enumerable.Range(0, 17).Select(i => 43.53 + i)
                    where Owner(lon, lat, 2026) == "Canada"
                    let owner = Owner(lon, lat, year)
                    where owner.Contains(" + ") || owner == "" && !(year < 1825 && lon < -101)
                    select $"{lon} {lat}: {(owner == "" ? "nobody" : owner)}";
        Assert.Empty(wrong);
    }

    [MapTheory]
    [InlineData(1800, "British Empire"), InlineData(1866, "British Empire"), InlineData(1931, "British Empire"), InlineData(1932, "")]
    public void CanadaIsInTheOutlineOfTheBritishEmpireUntil1931(int year, string empire) => Assert.Equal(empire, Owner(-79.4, 43.7, year, umbrella: true).Trim('(', ')'));

    [MapFact]
    public void EachColonyHasOneCapitalOnItsOwnLandInEveryYear()
    {
        var listed = CityTables.ReadCapitals(File.ReadLines(Repository.File("data", "treaties", "capitals.csv"))).Select(c => c.Capital).ToList();
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "cities", "places.json")));
        var shown = doc.RootElement.GetProperty("places").EnumerateArray().SelectMany(p => p.GetProperty("capitals").EnumerateArray()
            .Select(c => (State: c.GetProperty("state").GetString()!, From: c.GetProperty("from").GetInt32(), To: c.GetProperty("to").GetInt32(), Tier: c.GetProperty("tier").GetInt32(),
                City: p.GetProperty("name").GetString()!, Lon: p.GetProperty("at")[0].GetDouble(), Lat: p.GetProperty("at")[1].GetDouble()))).ToLookup(c => c.State);
        var wrong = new List<string>();
        foreach (string state in listed.Select(c => c.State).Distinct())
            foreach (var shape in Map.Value.Where(s => s.Name == state && !s.Umbrella))
                for (int year = shape.From; year <= Math.Min(shape.To, 2026); year++)
                {
                    if (state is "New Brunswick" or "Cape Breton Island" && year == 1784) continue; // founded the year after
                    var capitals = shown[state].Where(c => c.From <= year && year <= c.To).ToList();
                    if (capitals.Count != 1) { wrong.Add($"{state} {year}: {capitals.Count} capitals"); continue; }
                    var c = capitals[0];
                    if (!shape.Geometry.IsWithinDistance(new Point(c.Lon, c.Lat), 0.02)) wrong.Add($"{state} {year}: {c.City} is outside");
                    double km2 = shape.Km2;
                    if (state != "Canada" && c.Tier != (km2 >= 300_000 ? 1 : km2 >= 30_000 ? 2 : 3)) wrong.Add($"{state} {year}: size {c.Tier} for {km2:F0} km2");
                }
        Assert.Empty(wrong);
        foreach (var c in listed) if (!Map.Value.Any(s => s.Name == c.State && s.From <= c.To && c.From <= s.To)) Assert.Fail($"{c.State} is not on the map.");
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
    public static string? Missing => File.Exists(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders", "index.json")) && File.Exists(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "provinces", "index.json")) ? null : "The map data has not been made yet.";
}

public sealed class MapTheoryAttribute : TheoryAttribute { public MapTheoryAttribute() => Skip = MapData.Missing; }
public sealed class MapFactAttribute : FactAttribute { public MapFactAttribute() => Skip = MapData.Missing; }
