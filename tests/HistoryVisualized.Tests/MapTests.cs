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
    // Upper Silesia, divided on 20 June 1922
    [InlineData("Katowice", 19.02, 50.26, 1921, "Weimar Republic"), InlineData("Katowice", 19.02, 50.26, 1922, "Second Polish Republic"), InlineData("Katowice", 19.02, 50.26, 1939, "Second Polish Republic"), InlineData("Katowice", 19.02, 50.26, 1940, "Nazi Germany")]
    [InlineData("Bytom", 18.92, 50.35, 1922, "Weimar Republic"), InlineData("Bytom", 18.92, 50.35, 1938, "Nazi Germany"), InlineData("Sosnowiec", 19.13, 50.29, 1919, "Second Polish Republic"), InlineData("Bielsko", 19.04, 49.82, 1930, "Second Polish Republic"), InlineData("Ostrava", 18.29, 49.83, 1930, "Czechoslovakia")]
    // The Holy Roman Empire from 1390 to 1414, traced from the map of 1400
    [InlineData("Trier", 6.64, 49.76, 1390, "Electorate of Trier"), InlineData("Trier", 6.64, 49.76, 1414, "Electorate of Trier"), InlineData("Münster", 7.63, 51.96, 1400, "Prince-Bishopric of Münster"), InlineData("Bremen", 8.81, 53.08, 1400, "Free Imperial City of Bremen")]
    [InlineData("Stuttgart", 9.18, 48.78, 1400, "County of Württemberg"), InlineData("Bayreuth", 11.58, 49.95, 1397, "Burgraviate of Nuremberg"), InlineData("Bayreuth", 11.58, 49.95, 1398, "Principality of Bayreuth"), InlineData("Osnabrück", 8.05, 52.28, 1410, "Prince-Bishopric of Osnabrück")]
    // The Holy Roman Empire from 1460 to 1500, traced from Droysen's map of the 15th century
    [InlineData("Münster", 7.63, 51.96, 1460, "Prince-Bishopric of Münster"), InlineData("Münster", 7.63, 51.96, 1500, "Prince-Bishopric of Münster"), InlineData("Cologne", 6.96, 50.94, 1475, "Free Imperial City of Cologne"), InlineData("Landshut", 12.15, 48.54, 1475, "Bavaria-Landshut")]
    [InlineData("Munich", 11.57, 48.14, 1475, "Bavaria-Munich"), InlineData("Darmstadt", 8.65, 49.87, 1479, "County of Katzenelnbogen"), InlineData("Darmstadt", 8.65, 49.87, 1480, "Landgraviate of Hesse"), InlineData("Weimar", 11.33, 50.98, 1482, "Landgraviate of Thuringia")]
    [InlineData("Weimar", 11.33, 50.98, 1483, "Electorate of Saxony"), InlineData("Stuttgart", 9.18, 48.78, 1494, "County of Württemberg"), InlineData("Stuttgart", 9.18, 48.78, 1495, "Duchy of Württemberg"), InlineData("Amberg", 11.86, 49.44, 1475, "Electoral Palatinate")]
    [InlineData("Trento", 11.12, 46.07, 1475, "Prince-Bishopric of Trent"), InlineData("Lienz", 12.77, 46.83, 1499, "County of Gorizia"), InlineData("Lienz", 12.77, 46.83, 1500, "Austria"), InlineData("Innsbruck", 11.39, 47.27, 1475, "Austria")]
    // The Holy Roman Empire from 1618 to 1648, traced from Droysen's map of the Thirty Years War
    [InlineData("Trier", 6.64, 49.76, 1618, "Electorate of Trier"), InlineData("Trier", 6.64, 49.76, 1648, "Electorate of Trier"), InlineData("Hanover", 9.73, 52.37, 1634, "Brunswick-Wolfenbüttel"), InlineData("Hanover", 9.73, 52.37, 1635, "Duchy of Brunswick-Lüneburg")]
    [InlineData("Amberg", 11.86, 49.44, 1621, "Electoral Palatinate"), InlineData("Amberg", 11.86, 49.44, 1622, "Duchy of Bavaria"), InlineData("Halberstadt", 11.05, 51.9, 1630, "Prince-Bishopric of Halberstadt"), InlineData("Minden", 8.92, 52.29, 1630, "Prince-Bishopric of Minden")]
    [InlineData("Pinneberg", 9.8, 53.66, 1640, "County of Schaumburg"), InlineData("Pinneberg", 9.8, 53.66, 1641, "Duchy of Holstein"), InlineData("Güstrow", 12.18, 53.79, 1625, "Mecklenburg-Güstrow"), InlineData("Porrentruy", 7.08, 47.41, 1630, "Prince-Bishopric of Basel")]
    [InlineData("Nuremberg", 11.08, 49.45, 1632, "Free Imperial City of Nuremberg"), InlineData("Berlin", 13.4, 52.52, 1618, "Electorate of Brandenburg")]
    // The Holy Roman Empire from 1649 to 1700, traced from the map of 1648
    [InlineData("Trier", 6.64, 49.76, 1649, "Electorate of Trier"), InlineData("Trier", 6.64, 49.76, 1700, "Electorate of Trier"), InlineData("Mainz", 8.25, 49.98, 1670, "Electorate of Mainz"), InlineData("Güstrow", 12.18, 53.79, 1670, "Mecklenburg-Güstrow")]
    [InlineData("Magdeburg", 11.63, 52.13, 1679, "Prince-Archbishopric of Magdeburg"), InlineData("Magdeburg", 11.63, 52.13, 1680, "Brandenburg-Prussia"), InlineData("Oldenburg", 8.21, 53.14, 1667, "County of Oldenburg"), InlineData("Oldenburg", 8.21, 53.14, 1668, "Denmark-Norway")]
    // The Holy Roman Empire from 1701 to 1762, with the shapes of 1648 until 1719 and those of 1789 from 1720
    // Mecklenburg after the treaty of 1701 and the end of the Swedish duchies
    [InlineData("Neustrelitz", 13.06, 53.36, 1710, "Mecklenburg-Strelitz"), InlineData("Güstrow", 12.18, 53.79, 1701, "Mecklenburg-Schwerin"), InlineData("Bremervörde", 9.14, 53.49, 1714, "Swedish Empire"), InlineData("Bremervörde", 9.14, 53.49, 1715, "Electorate of Hanover")]
    [InlineData("Stettin", 14.55, 53.43, 1719, "Swedish Empire"), InlineData("Stettin", 14.55, 53.43, 1720, "Kingdom of Prussia")]
    [InlineData("Berlin", 13.4, 52.5, 1701, "Brandenburg-Prussia"), InlineData("Berlin", 13.4, 52.5, 1702, "Kingdom of Prussia"), InlineData("Lingen", 7.32, 52.52, 1702, "Kingdom of Prussia"), InlineData("Tecklenburg", 7.81, 52.22, 1706, "County of Tecklenburg")]
    [InlineData("Tecklenburg", 7.81, 52.22, 1707, "Kingdom of Prussia"), InlineData("Geldern", 6.33, 51.52, 1713, "Spanish Netherlands"), InlineData("Geldern", 6.33, 51.52, 1714, "Kingdom of Prussia")]
    [InlineData("Aurich", 7.48, 53.47, 1743, "County of East Frisia"), InlineData("Aurich", 7.48, 53.47, 1744, "Kingdom of Prussia"), InlineData("Hanau", 8.92, 50.13, 1735, "County of Hanau"), InlineData("Hanau", 8.92, 50.13, 1736, "Hesse-Kassel")]
    [InlineData("Sulzbach", 11.74, 49.5, 1740, "Palatinate-Sulzbach"), InlineData("Glauchau", 12.54, 50.82, 1739, "Lordship of Schönburg"), InlineData("Glauchau", 12.54, 50.82, 1740, "Electorate of Saxony")]
    // States that kept their land while armies marched through
    [InlineData("Trier", 6.64, 49.76, 1701, "Electorate of Trier"), InlineData("Trier", 6.64, 49.76, 1762, "Electorate of Trier"), InlineData("Stuttgart", 9.18, 48.78, 1742, "Duchy of Württemberg"), InlineData("Ulm", 9.99, 48.4, 1742, "Free Imperial City of Ulm")]
    [InlineData("Kassel", 9.5, 51.32, 1762, "Hesse-Kassel"), InlineData("Cologne", 6.96, 50.94, 1760, "Free Imperial City of Cologne"), InlineData("Kiel", 10.13, 54.32, 1740, "Duchy of Holstein-Gottorp"), InlineData("Landau", 8.12, 49.2, 1750, "Kingdom of France")]
    // The Holy Roman Empire from 1763 to 1792, traced from the map of 1789
    [InlineData("Trier", 6.64, 49.76, 1770, "Electorate of Trier"), InlineData("Trier", 6.64, 49.76, 1792, "Electorate of Trier"), InlineData("Münster", 7.63, 51.96, 1763, "Prince-Bishopric of Münster"), InlineData("Hildesheim", 9.95, 52.15, 1789, "Prince-Bishopric of Hildesheim")]
    [InlineData("Weimar", 11.33, 50.98, 1775, "Duchy of Saxe-Weimar"), InlineData("Karlsruhe", 8.4, 49.01, 1789, "Margraviate of Baden"), InlineData("Darmstadt", 8.65, 49.87, 1789, "Hesse-Darmstadt"), InlineData("Braunschweig", 10.52, 52.26, 1789, "Brunswick-Wolfenbüttel")]
    [InlineData("Mannheim", 8.47, 49.49, 1777, "Electoral Palatinate"), InlineData("Mannheim", 8.47, 49.49, 1778, "Duchy of Bavaria"), InlineData("Bayreuth", 11.58, 49.95, 1791, "Principality of Bayreuth"), InlineData("Bayreuth", 11.58, 49.95, 1792, "Kingdom of Prussia")]
    [InlineData("Oldenburg", 8.21, 53.14, 1770, "Denmark-Norway"), InlineData("Oldenburg", 8.21, 53.14, 1780, "Duchy of Oldenburg"), InlineData("Freiburg", 7.85, 47.99, 1789, "Austria"), InlineData("Schwerin", 11.41, 53.63, 1789, "Mecklenburg-Schwerin")]
    [InlineData("Liège", 5.57, 50.64, 1790, "Republic of Liège"), InlineData("Cottbus", 14.33, 51.76, 1789, "Kingdom of Prussia"), InlineData("Porrentruy", 7.08, 47.41, 1789, "Prince-Bishopric of Basel")]
    // Small states that the map of 1789 leaves out, with the shapes of 1648
    [InlineData("Cologne", 6.96, 50.94, 1763, "Free Imperial City of Cologne"), InlineData("Cologne", 6.96, 50.94, 1792, "Free Imperial City of Cologne"), InlineData("Regensburg", 12.1, 49.02, 1790, "Free Imperial City of Regensburg"), InlineData("Bentheim", 7.16, 52.3, 1780, "County of Bentheim")]
    [InlineData("Trento", 11.12, 46.07, 1792, "Prince-Bishopric of Trent"), InlineData("west of Brixen", 11.59, 46.73, 1770, "Prince-Bishopric of Brixen"), InlineData("Kiel", 10.13, 54.32, 1773, "Duchy of Holstein-Gottorp"), InlineData("Kiel", 10.13, 54.32, 1774, "Denmark-Norway")]
    [InlineData("Neuburg", 11.18, 48.73, 1777, "Palatinate-Neuburg"), InlineData("Neuburg", 11.18, 48.73, 1778, "Duchy of Bavaria"), InlineData("Braunau", 13.04, 48.25, 1778, "Duchy of Bavaria"), InlineData("Braunau", 13.04, 48.25, 1779, "Austria")]
    [InlineData("Eisleben", 11.55, 51.53, 1779, "County of Mansfeld"), InlineData("Landau", 8.12, 49.2, 1791, "Kingdom of France"), InlineData("Landau", 8.12, 49.2, 1792, "French First Republic")]
    // Small states from 1763 to 1792, traced from Droysen's map of the 18th century
    [InlineData("Reutlingen", 9.21, 48.49, 1770, "Free Imperial City of Reutlingen"), InlineData("Esslingen", 9.31, 48.74, 1790, "Free Imperial City of Esslingen"), InlineData("Nordhausen", 10.79, 51.5, 1770, "Free Imperial City of Nordhausen"), InlineData("Salem", 9.28, 47.78, 1780, "Imperial Abbey of Salem")]
    // The Holy Roman Empire from 1803 to 1805, traced from Putzger's map of 1803. The left bank of the Rhine was French
    [InlineData("Stuttgart", 9.18, 48.78, 1803, "Electorate of Württemberg"), InlineData("Heidelberg", 8.7, 49.41, 1805, "Electorate of Baden"), InlineData("Würzburg", 9.93, 49.79, 1805, "Duchy of Bavaria"), InlineData("Münster", 7.63, 51.96, 1804, "Kingdom of Prussia")]
    [InlineData("Landshut", 12.15, 48.54, 1503, "Bavaria-Landshut"), InlineData("München", 11.58, 48.14, 1503, "Bavaria-Munich")]
    [InlineData("München", 11.58, 48.14, 1510, "Duchy of Bavaria"), InlineData("Neuburg", 11.18, 48.73, 1510, "Palatinate-Neuburg"), InlineData("Hildesheim", 9.95, 52.15, 1510, "Prince-Bishopric of Hildesheim")]
    [InlineData("Stuttgart", 9.18, 48.78, 1525, "Austria"), InlineData("Weimar", 11.33, 50.98, 1525, "Electorate of Saxony"), InlineData("Kassel", 9.5, 51.31, 1525, "Landgraviate of Hesse"), InlineData("Groningen", 6.57, 53.22, 1525, "Lordship of Groningen")]
    [InlineData("Stuttgart", 9.18, 48.78, 1550, "Duchy of Württemberg"), InlineData("Weimar", 11.33, 50.98, 1550, "Ernestine duchies"), InlineData("Dresden", 13.74, 51.05, 1550, "Electorate of Saxony"), InlineData("Plauen", 12.13, 50.5, 1550, "Burgraviate of Meissen")]
    [InlineData("Groningen", 6.57, 53.22, 1550, "Burgundian Circle"), InlineData("Lingen", 7.32, 52.52, 1550, "Burgundian Circle"), InlineData("Metz", 6.18, 49.12, 1550, "Free Imperial City of Metz")]
    [InlineData("Metz", 6.18, 49.12, 1555, "Kingdom of France"), InlineData("Münster", 7.63, 51.96, 1555, "Prince-Bishopric of Münster"), InlineData("Nuremberg", 11.08, 49.45, 1555, "Free Imperial City of Nuremberg"), InlineData("Meldorf", 9.07, 54.09, 1555, "Dithmarschen")]
    [InlineData("Köslin", 16.18, 54.19, 1555, "Prince-Bishopric of Cammin")]
    [InlineData("Kassel", 9.5, 51.31, 1580, "Hesse-Kassel"), InlineData("Darmstadt", 8.65, 49.87, 1580, "Hesse-Darmstadt"), InlineData("Meldorf", 9.07, 54.09, 1580, "Duchy of Holstein"), InlineData("Hoya", 9.14, 52.81, 1580, "County of Hoya")]
    [InlineData("Hoya", 9.14, 52.81, 1600, "Duchy of Brunswick-Lüneburg"), InlineData("Jever", 7.9, 53.57, 1600, "County of Oldenburg"), InlineData("Berlin", 13.4, 52.52, 1600, "Electorate of Brandenburg"), InlineData("Ansbach", 10.57, 49.3, 1600, "Principality of Ansbach")]
    [InlineData("Stuttgart", 9.18, 48.78, 1795, "Duchy of Württemberg"), InlineData("Münster", 7.63, 51.96, 1795, "Prince-Bishopric of Münster"), InlineData("Würzburg", 9.93, 49.79, 1795, "Prince-Bishopric of Würzburg")]
    [InlineData("Cologne", 6.9, 50.93, 1800, "French Consulate"), InlineData("Münster", 7.63, 51.96, 1800, "Prince-Bishopric of Münster"), InlineData("Weimar", 11.33, 50.98, 1800, "Duchy of Saxe-Weimar")]
    [InlineData("Osijek", 18.69, 45.5, -5, "Roman Empire"), InlineData("Osijek", 18.69, 45.5, 20, "Roman Empire"), InlineData("Sarajevo", 18.4, 43.86, 11, "Roman Empire"), InlineData("Budapest", 19.04, 47.48, 20, "")]
    [InlineData("Stuttgart", 9.18, 48.78, 250, "Roman Empire"), InlineData("Stuttgart", 9.18, 48.78, 300, "Alamanni"), InlineData("Stuttgart", 9.18, 48.78, 470, "Kingdom of Alamannia")]
    [InlineData("Augsburg", 10.9, 48.37, 480, "Kingdom of Alamannia"), InlineData("Chur", 9.53, 46.85, 480, "Kingdom of Odoacer"), InlineData("Klagenfurt", 14.31, 46.62, 480, "Kingdom of Odoacer"), InlineData("Salzburg", 13.05, 47.8, 480, "Rugiland"), InlineData("Salzburg", 13.05, 47.8, 488, "Kingdom of Odoacer")]
    [InlineData("Split", 16.45, 43.51, 478, "Western Roman Empire"), InlineData("Split", 16.45, 43.51, 480, "Western Roman Empire"), InlineData("Split", 16.45, 43.51, 485, "Kingdom of Odoacer")]
    [InlineData("Toledo", -4.02, 39.86, 711, "Visigothic Kingdom"), InlineData("Toledo", -4.02, 39.86, 712, "Umayyad Caliphate"), InlineData("Córdoba", -4.78, 37.89, 712, "Umayyad Caliphate"), InlineData("Seville", -5.98, 37.39, 712, "Visigothic Kingdom"), InlineData("Seville", -5.98, 37.39, 713, "Umayyad Caliphate")]
    [InlineData("Mérida", -6.34, 38.92, 713, "Umayyad Caliphate"), InlineData("Zaragoza", -0.88, 41.65, 713, "Visigothic Kingdom"), InlineData("Zaragoza", -0.88, 41.65, 714, "Umayyad Caliphate"), InlineData("Coimbra", -8.4, 40.2, 714, "Visigothic Kingdom"), InlineData("Coimbra", -8.4, 40.2, 715, "Umayyad Caliphate")]
    [InlineData("Barcelona", 2.1, 41.42, 715, "Visigothic Kingdom"), InlineData("Barcelona", 2.1, 41.42, 716, "Umayyad Caliphate"), InlineData("Narbonne", 2.95, 43.18, 716, "Visigothic Kingdom"), InlineData("Narbonne", 2.95, 43.18, 720, "Umayyad Caliphate")]
    [InlineData("Oviedo", -5.84, 43.36, 716, "Umayyad Caliphate"), InlineData("Oviedo", -5.84, 43.36, 718, "Kingdom of Asturias"), InlineData("León", -5.57, 42.6, 722, "Umayyad Caliphate"), InlineData("León", -5.57, 42.6, 730, "Umayyad Caliphate"), InlineData("León", -5.57, 42.6, 745, "Kingdom of Asturias")]
    [InlineData("Praeneste", 12.87, 41.84, -700, "Latins"), InlineData("Alba Longa", 12.7, 41.74, -600, "Latins"), InlineData("Antium", 12.66, 41.49, -520, "Latins"), InlineData("Antium", 12.66, 41.49, -450, "Volsci"), InlineData("Rome", 12.49, 41.89, -700, "Roman Kingdom")]
    [InlineData("Reate", 12.86, 42.4, -700, "Sabines"), InlineData("Reate", 12.86, 42.4, -450, "Sabines"), InlineData("Nursia", 13.09, 42.79, -700, "Sabines"), InlineData("Arpinum", 13.61, 41.65, -450, "Volsci"), InlineData("Anagnia", 13.2, 41.75, -450, "Hernici")]
    [InlineData("Bovianum", 14.47, 41.48, -450, "Samnites"), InlineData("Beneventum", 14.78, 41.13, -350, "Samnites"), InlineData("Bovianum", 14.47, 41.48, -280, "Roman Republic"), InlineData("Alba Fucens", 13.41, 42.08, -450, "Aequi"), InlineData("Praeneste", 12.87, 41.84, -330, "Roman Republic")]
    [InlineData("Spoletium", 12.74, 42.74, -450, "Umbrians"), InlineData("Perusia", 12.36, 43.11, -450, "Etruscans"), InlineData("Pisaurum", 12.88, 43.88, -450, "Umbrians"), InlineData("Pisaurum", 12.88, 43.88, -345, "Senones"), InlineData("Asculum", 13.58, 42.85, -400, "Picentes")]
    [InlineData("Corfinium", 13.84, 42.12, -400, "Paeligni"), InlineData("Alba Fucens", 13.55, 42.0, -400, "Marsi"), InlineData("Capua", 14.25, 41.09, -450, "Etruscans"), InlineData("Capua", 14.25, 41.09, -400, "Campanians"), InlineData("Capua", 14.25, 41.09, -300, "Roman Republic")]
    [InlineData("Luceria", 15.33, 41.5, -450, "Daunians"), InlineData("Barium", 16.8, 41.08, -400, "Peucetians"), InlineData("Tarentum", 17.25, 40.48, -400, "Greek City-States"), InlineData("Lupiae", 18.17, 40.35, -400, "Messapians"), InlineData("Potentia", 15.8, 40.64, -700, "Oenotrians")]
    [InlineData("Potentia", 15.8, 40.64, -345, "Lucanians"), InlineData("Consentia", 16.25, 39.3, -345, "Bruttians"), InlineData("Croton", 17.1, 39.07, -345, "Greek City-States"), InlineData("Asculum", 13.58, 42.85, -268, "Roman Republic"), InlineData("Pisaurum", 12.88, 43.88, -280, "Roman Republic")]
    [InlineData("Brussels", 4.36, 50.85, 1814, "Provisional Government of Belgium"), InlineData("Ghent", 3.73, 51.05, 1814, "Provisional Government of Belgium"), InlineData("Namur", 4.87, 50.46, 1814, "Provisional Government of Belgium"), InlineData("Brussels", 4.36, 50.85, 1813, "First French Empire"), InlineData("Brussels", 4.36, 50.85, 1815, "Netherlands")]
    [InlineData("Hannover", 9.73, 52.37, 1814, "Kingdom of Hanover"), InlineData("Emden", 7.21, 53.37, 1814, "Kingdom of Prussia"), InlineData("Wittenberg", 12.64, 51.87, 1814, "Kingdom of Saxony"), InlineData("Warsaw", 21.01, 52.23, 1814, "Russian Empire")]
    [InlineData("Emden", 7.21, 53.37, 1816, "Kingdom of Hanover"), InlineData("Wittenberg", 12.64, 51.87, 1816, "Kingdom of Prussia"), InlineData("Warsaw", 21.01, 52.23, 1816, "Congress Poland"), InlineData("Landau", 8.12, 49.2, 1816, "Kingdom of Bavaria")]
    [InlineData("Warsaw", 21.01, 52.23, 1832, "Congress Poland"), InlineData("Kraków", 19.94, 50.06, 1832, "Free City of Krakow"), InlineData("Schwerin", 11.41, 53.63, 1832, "Mecklenburg-Schwerin"), InlineData("Neustrelitz", 13.06, 53.36, 1832, "Mecklenburg-Strelitz")]
    [InlineData("Detmold", 8.88, 51.94, 1832, "Principality of Lippe"), InlineData("Bückeburg", 9.05, 52.26, 1832, "Principality of Schaumburg-Lippe"), InlineData("Greiz", 12.2, 50.66, 1832, "Principality of Reuss-Greiz")]
    [InlineData("Dessau", 12.24, 51.83, 1845, "Duchy of Anhalt"), InlineData("Braunschweig", 10.52, 52.26, 1845, "Duchy of Brunswick"), InlineData("Birkenfeld", 7.17, 49.65, 1845, "Duchy of Oldenburg"), InlineData("north of Sankt Wendel", 7.17, 49.56, 1845, "Kingdom of Prussia")]
    [InlineData("Itzehoe", 9.52, 53.92, 1845, "Denmark"), InlineData("Sondershausen", 10.87, 51.37, 1845, "Principality of Schwarzburg-Sondershausen"), InlineData("Rudolstadt", 11.33, 50.72, 1845, "Principality of Schwarzburg-Rudolstadt"), InlineData("Heidelberg", 8.71, 49.41, 1845, "Grand Duchy of Baden")]
    [InlineData("Mainz", 8.24, 49.98, 1845, "Grand Duchy of Hesse")]
    [InlineData("Brandenburg", 12.56, 52.41, 975, "Northern March"), InlineData("Schwerin", 11.45, 53.6, 975, "Billung March"), InlineData("Graz", 15.4, 47.07, 970, "Duchy of Bavaria"), InlineData("Graz", 15.4, 47.07, 1000, "Duchy of Carinthia")]
    [InlineData("Augsburg", 10.87, 48.36, 1000, "Duchy of Swabia"), InlineData("Zwickau", 12.49, 50.72, 975, "March of Zeitz"), InlineData("Zwickau", 12.49, 50.72, 1000, "March of Meissen"), InlineData("Verona", 10.99, 45.44, 1000, "March of Verona")]
    [InlineData("Bayreuth", 11.57, 49.94, 1240, "Duchy of Merania"), InlineData("Bayreuth", 11.57, 49.94, 1255, "Burgraviate of Nuremberg"), InlineData("Kassel", 9.5, 51.31, 1240, "Landgraviate of Thuringia"), InlineData("Kassel", 9.5, 51.31, 1270, "Landgraviate of Hesse")]
    [InlineData("Memmingen", 10.18, 47.98, 1240, "Duchy of Swabia"), InlineData("Memmingen", 10.18, 47.98, 1280, "Holy Roman Empire"), InlineData("Zürich", 8.55, 47.37, 1240, "County of Kyburg"), InlineData("Zürich", 8.55, 47.37, 1270, "County of Habsburg")]
    [InlineData("Limburg", 5.94, 50.61, 1280, "Duchy of Limburg"), InlineData("Limburg", 5.94, 50.61, 1290, "Duchy of Brabant"), InlineData("Bautzen", 14.43, 51.18, 1240, "Kingdom of Bohemia"), InlineData("Bautzen", 14.43, 51.18, 1260, "Margraviate of Brandenburg")]
    [InlineData("Wittenberg", 12.64, 51.87, 1290, "Duchy of Saxony"), InlineData("Wittenberg", 12.64, 51.87, 1298, "Duchy of Saxe-Wittenberg"), InlineData("Aix", 5.45, 43.53, 1270, "County of Provence"), InlineData("Schwyz", 8.65, 47.02, 1295, "Swiss Confederation"), InlineData("Vienna", 16.37, 48.21, 1240, "Duchy of Austria")]
    [InlineData("Tübingen", 9.06, 48.52, 1320, "County Palatine of Tübingen"), InlineData("Tübingen", 9.06, 48.52, 1345, "County of Württemberg"), InlineData("Heidelberg", 8.71, 49.41, 1320, "Duchy of Bavaria"), InlineData("Heidelberg", 8.71, 49.41, 1330, "Electoral Palatinate")]
    [InlineData("Straubing", 12.57, 48.88, 1335, "Duchy of Lower Bavaria"), InlineData("Straubing", 12.57, 48.88, 1345, "Duchy of Bavaria"), InlineData("Cottbus", 14.33, 51.76, 1302, "Margraviate of Lusatia"), InlineData("Cottbus", 14.33, 51.76, 1320, "Margraviate of Brandenburg")]
    [InlineData("Bautzen", 14.43, 51.18, 1310, "Margraviate of Brandenburg"), InlineData("Bautzen", 14.43, 51.18, 1325, "Kingdom of Bohemia"), InlineData("Lyon", 4.84, 45.76, 1305, "Prince-Archbishopric of Lyon"), InlineData("Lyon", 4.84, 45.76, 1320, "Kingdom of France")]
    [InlineData("Klagenfurt", 14.3, 46.62, 1320, "Duchy of Carinthia"), InlineData("Klagenfurt", 14.3, 46.62, 1340, "Austria"), InlineData("Rostock", 12.13, 54.09, 1310, "Lordship of Rostock"), InlineData("Rostock", 12.13, 54.09, 1330, "Lordship of Mecklenburg"), InlineData("Vesoul", 6.15, 47.62, 1310, "Free County of Burgundy")]
    [InlineData("Innsbruck", 11.39, 47.27, 1355, "County of Tyrol"), InlineData("Innsbruck", 11.39, 47.27, 1370, "Austria"), InlineData("Berlin", 13.4, 52.52, 1370, "Margraviate of Brandenburg"), InlineData("Munich", 11.58, 48.14, 1370, "Duchy of Bavaria")]
    [InlineData("Cottbus", 14.33, 51.76, 1370, "Kingdom of Bohemia"), InlineData("Prague", 14.42, 50.09, 1370, "Kingdom of Bohemia"), InlineData("Wittenberg", 12.64, 51.87, 1370, "Electorate of Saxony"), InlineData("Stuttgart", 9.18, 48.78, 1385, "County of Württemberg")]
    [InlineData("Münster", 7.63, 51.96, 1355, "Prince-Bishopric of Münster"), InlineData("Stuttgart", 9.18, 48.78, 1796, "Duchy of Württemberg"), InlineData("Munich", 11.58, 48.14, 1796, "Duchy of Bavaria")]
    [InlineData("Warsaw", 21.01, 52.23, 1867, "Congress Poland"), InlineData("Hannover", 9.73, 52.37, 1867, "North German Confederation"), InlineData("Braunschweig", 10.52, 52.26, 1867, "Duchy of Brunswick")]
    [InlineData("Warsaw", 21.01, 52.23, 1868, "Russian Empire")]
    [InlineData("Freiburg", 7.85, 47.99, 1803, "Duchy of Breisgau"), InlineData("Weimar", 11.33, 50.98, 1804, "Duchy of Saxe-Weimar"), InlineData("Braunschweig", 10.52, 52.26, 1805, "Brunswick-Wolfenbüttel"), InlineData("Bocholt", 6.62, 51.84, 1804, "Principality of Salm-Salm")]
    [InlineData("Cologne", 6.9, 50.93, 1803, "French Consulate"), InlineData("Cologne", 6.9, 50.93, 1805, "First French Empire"), InlineData("Koblenz", 7.59, 50.36, 1804, "French Consulate"), InlineData("Regensburg", 12.1, 49.02, 1804, "Principality of Regensburg")]
    [InlineData("Cologne", 6.96, 50.94, 1060, "Duchy of Lower Lotharingia"), InlineData("Erfurt", 11.03, 50.98, 1060, "Duchy of Thuringia"), InlineData("Erfurt", 11.03, 50.98, 1150, "Landgraviate of Thuringia"), InlineData("Nancy", 6.18, 48.69, 1060, "Duchy of Upper Lotharingia"), InlineData("Nancy", 6.18, 48.69, 1150, "Duchy of Lorraine")]
    [InlineData("Cottbus", 14.33, 51.76, 1060, "Saxon Eastern March"), InlineData("Cottbus", 14.33, 51.76, 1150, "Margraviate of Lusatia"), InlineData("Brandenburg", 12.55, 52.41, 1170, "Margraviate of Brandenburg"), InlineData("Schwerin", 11.41, 53.63, 1170, "Lordship of Mecklenburg")]
    [InlineData("Braunschweig", 10.52, 52.26, 1170, "Duchy of Saxony"), InlineData("Braunschweig", 10.52, 52.26, 1190, "House of Welf"), InlineData("Braunschweig", 10.52, 52.26, 1235, "Duchy of Brunswick-Lüneburg"), InlineData("Bern", 7.45, 46.95, 1200, "House of Zähringen"), InlineData("Bern", 7.45, 46.95, 1225, "Lesser Burgundy")]
    [InlineData("Heidelberg", 8.71, 49.41, 1200, "County Palatine of the Rhine"), InlineData("Heidelberg", 8.71, 49.41, 1225, "Duchy of Bavaria"), InlineData("Dessau", 12.24, 51.83, 1190, "Duchy of Saxony"), InlineData("Dessau", 12.24, 51.83, 1220, "County of Anhalt"), InlineData("Itzehoe", 9.52, 53.92, 1230, "County of Holstein")]
    [InlineData("Leipzig", 12.37, 51.34, 1420, "Margraviate of Meissen"), InlineData("Leipzig", 12.37, 51.34, 1430, "Electorate of Saxony"), InlineData("Brussels", 4.36, 50.85, 1425, "Duchy of Brabant"), InlineData("Brussels", 4.36, 50.85, 1440, "Burgundian State"), InlineData("Bar", 5.16, 48.77, 1440, "Duchy of Bar")]
    [InlineData("Luxembourg", 6.13, 49.61, 1440, "Duchy of Luxembourg"), InlineData("Luxembourg", 6.13, 49.61, 1450, "Burgundian State"), InlineData("Ziegenhain", 9.24, 50.91, 1445, "County of Ziegenhain"), InlineData("Ziegenhain", 9.24, 50.91, 1455, "Landgraviate of Hesse")]
    [InlineData("Hannover", 9.73, 52.37, 1806, "Electorate of Hanover"), InlineData("Kassel", 9.5, 51.31, 1806, "Electorate of Hesse"), InlineData("Kassel", 9.5, 51.31, 1807, "Kingdom of Westphalia"), InlineData("Hanau", 8.92, 50.15, 1806, "Electorate of Hesse"), InlineData("Hanau", 8.92, 50.15, 1807, "Principality of Hanau"), InlineData("Fulda", 9.68, 50.55, 1807, "Principality of Fulda"), InlineData("Erfurt", 11.03, 50.98, 1806, "Kingdom of Prussia"), InlineData("Erfurt", 11.03, 50.98, 1807, "Principality of Erfurt"), InlineData("Münster", 7.63, 51.96, 1807, "Grand Duchy of Berg"), InlineData("Hamm", 7.82, 51.68, 1807, "Grand Duchy of Berg"), InlineData("Bayreuth", 11.58, 49.95, 1806, "Kingdom of Prussia"), InlineData("Bayreuth", 11.58, 49.95, 1807, "Principality of Bayreuth"), InlineData("Berlin", 13.4, 52.52, 1807, "Kingdom of Prussia"), InlineData("Fulda", 9.68, 50.55, 1806, "Principality of Nassau-Orange-Fulda"), InlineData("Braunschweig", 10.52, 52.26, 1806, "Brunswick-Wolfenbüttel"), InlineData("Braunschweig", 10.52, 52.26, 1807, "Kingdom of Westphalia"), InlineData("Magdeburg", 11.55, 52.13, 1807, "Kingdom of Westphalia"), InlineData("Göttingen", 9.93, 51.53, 1807, "Kingdom of Westphalia"), InlineData("Rodenberg", 9.33, 52.2, 1807, "Kingdom of Westphalia"), InlineData("Rodenberg", 9.35, 52.31, 1808, "Kingdom of Westphalia"), InlineData("Rodenberg", 9.35, 52.31, 1809, "Kingdom of Westphalia"), InlineData("Rodenberg", 9.35, 52.31, 1810, "Kingdom of Westphalia"), InlineData("Uchte", 8.94, 52.53, 1807, "Kingdom of Westphalia"), InlineData("Uchte", 8.94, 52.53, 1808, "Kingdom of Westphalia"), InlineData("Uchte", 8.94, 52.53, 1809, "Kingdom of Westphalia"), InlineData("Münster", 7.63, 51.96, 1806, "Kingdom of Prussia")]
    [InlineData("Frankfurt", 8.68, 50.11, 1807, "States of the Prince-Primate"), InlineData("Gera", 12.08, 50.88, 1806, "Principalities of Reuss"), InlineData("Koblenz", 7.59, 50.36, 1807, "First French Empire"), InlineData("Cologne", 6.9, 50.93, 1807, "First French Empire"), InlineData("Arnstadt", 10.95, 50.84, 1795, "Principality of Schwarzburg-Sondershausen")]
    // States of Italy from 1160 to 1798, drawn after Shepherd's map of Italy about 1494
    [InlineData("Turin", 7.65, 45.07, 1310, "County of Savoy"), InlineData("Turin", 7.65, 45.07, 1390, "County of Savoy"), InlineData("Turin", 7.65, 45.07, 1405, "Duchy of Savoy"), InlineData("Turin", 7.65, 45.07, 1530, "Duchy of Savoy")]
    [InlineData("Turin", 7.65, 45.07, 1550, "Kingdom of France"), InlineData("Turin", 7.65, 45.07, 1570, "Duchy of Savoy"), InlineData("Turin", 7.65, 45.07, 1700, "Duchy of Savoy"), InlineData("Turin", 7.65, 45.07, 1730, "Kingdom of Sardinia")]
    [InlineData("Turin", 7.65, 45.07, 1780, "Kingdom of Sardinia"), InlineData("Aosta", 7.3, 45.74, 1310, "County of Savoy"), InlineData("Aosta", 7.3, 45.74, 1390, "County of Savoy"), InlineData("Aosta", 7.3, 45.74, 1405, "Duchy of Savoy")]
    [InlineData("Aosta", 7.3, 45.74, 1700, "Duchy of Savoy"), InlineData("Aosta", 7.3, 45.74, 1730, "Kingdom of Sardinia"), InlineData("Aosta", 7.3, 45.74, 1780, "Kingdom of Sardinia"), InlineData("Vercelli", 8.38, 45.35, 1405, "Duchy of Savoy")]
    [InlineData("Vercelli", 8.38, 45.35, 1700, "Duchy of Savoy"), InlineData("Vercelli", 8.38, 45.35, 1730, "Kingdom of Sardinia"), InlineData("Vercelli", 8.38, 45.35, 1780, "Kingdom of Sardinia"), InlineData("Cuneo", 7.55, 44.4, 1390, "County of Savoy")]
    [InlineData("Cuneo", 7.55, 44.4, 1405, "Duchy of Savoy"), InlineData("Cuneo", 7.55, 44.4, 1700, "Duchy of Savoy"), InlineData("Cuneo", 7.55, 44.4, 1730, "Kingdom of Sardinia"), InlineData("Cuneo", 7.55, 44.4, 1780, "Kingdom of Sardinia")]
    [InlineData("Nice", 7.24, 43.75, 1250, "Republic of Genoa"), InlineData("Nice", 7.24, 43.75, 1350, "Republic of Genoa"), InlineData("Nice", 7.24, 43.75, 1390, "County of Savoy"), InlineData("Nice", 7.24, 43.75, 1405, "Duchy of Savoy")]
    [InlineData("Nice", 7.24, 43.75, 1700, "Duchy of Savoy"), InlineData("Nice", 7.24, 43.75, 1730, "Kingdom of Sardinia"), InlineData("Nice", 7.24, 43.75, 1780, "Kingdom of Sardinia"), InlineData("Mondovi", 7.8, 44.38, 1405, "Duchy of Savoy")]
    [InlineData("Mondovi", 7.8, 44.38, 1530, "Duchy of Savoy"), InlineData("Mondovi", 7.8, 44.38, 1550, "Kingdom of France"), InlineData("Mondovi", 7.8, 44.38, 1570, "Duchy of Savoy"), InlineData("Mondovi", 7.8, 44.38, 1700, "Duchy of Savoy")]
    [InlineData("Mondovi", 7.8, 44.38, 1730, "Kingdom of Sardinia"), InlineData("Mondovi", 7.8, 44.38, 1780, "Kingdom of Sardinia"), InlineData("Saluzzo", 7.48, 44.65, 1250, "Marquisate of Saluzzo"), InlineData("Saluzzo", 7.48, 44.65, 1530, "Marquisate of Saluzzo")]
    [InlineData("Saluzzo", 7.48, 44.65, 1550, "Duchy of Savoy"), InlineData("Saluzzo", 7.48, 44.65, 1700, "Duchy of Savoy"), InlineData("Saluzzo", 7.48, 44.65, 1730, "Kingdom of Sardinia"), InlineData("Saluzzo", 7.48, 44.65, 1780, "Kingdom of Sardinia")]
    [InlineData("Casale", 8.42, 45.13, 1310, "March of Montferrat"), InlineData("Casale", 8.42, 45.13, 1700, "March of Montferrat"), InlineData("Casale", 8.42, 45.13, 1730, "Kingdom of Sardinia"), InlineData("Casale", 8.42, 45.13, 1780, "Kingdom of Sardinia")]
    [InlineData("Alba", 8.03, 44.7, 1310, "March of Montferrat"), InlineData("Alba", 8.03, 44.7, 1530, "March of Montferrat"), InlineData("Alba", 8.03, 44.7, 1550, "Kingdom of France"), InlineData("Alba", 8.03, 44.7, 1570, "March of Montferrat")]
    [InlineData("Alba", 8.03, 44.7, 1620, "March of Montferrat"), InlineData("Alba", 8.03, 44.7, 1650, "Duchy of Savoy"), InlineData("Alba", 8.03, 44.7, 1700, "Duchy of Savoy"), InlineData("Alba", 8.03, 44.7, 1730, "Kingdom of Sardinia")]
    [InlineData("Alba", 8.03, 44.7, 1780, "Kingdom of Sardinia"), InlineData("Acqui", 8.45, 44.65, 1310, "March of Montferrat"), InlineData("Acqui", 8.45, 44.65, 1700, "March of Montferrat"), InlineData("Acqui", 8.45, 44.65, 1730, "Kingdom of Sardinia")]
    [InlineData("Acqui", 8.45, 44.65, 1780, "Kingdom of Sardinia"), InlineData("Asti", 8.2, 44.9, 1250, "County of Asti"), InlineData("Asti", 8.2, 44.9, 1494, "County of Asti"), InlineData("Asti", 8.2, 44.9, 1505, "Kingdom of France")]
    [InlineData("Asti", 8.2, 44.9, 1518, "Kingdom of France"), InlineData("Asti", 8.2, 44.9, 1530, "Duchy of Milan"), InlineData("Asti", 8.2, 44.9, 1550, "Kingdom of France"), InlineData("Asti", 8.2, 44.9, 1570, "Duchy of Savoy")]
    [InlineData("Asti", 8.2, 44.9, 1700, "Duchy of Savoy"), InlineData("Asti", 8.2, 44.9, 1730, "Kingdom of Sardinia"), InlineData("Asti", 8.2, 44.9, 1780, "Kingdom of Sardinia"), InlineData("Alessandria", 8.65, 44.92, 1405, "Duchy of Milan")]
    [InlineData("Alessandria", 8.65, 44.92, 1700, "Duchy of Milan"), InlineData("Alessandria", 8.65, 44.92, 1730, "Kingdom of Sardinia"), InlineData("Alessandria", 8.65, 44.92, 1780, "Kingdom of Sardinia"), InlineData("Novara", 8.62, 45.45, 1405, "Duchy of Milan")]
    [InlineData("Novara", 8.62, 45.45, 1700, "Duchy of Milan"), InlineData("Novara", 8.62, 45.45, 1730, "Kingdom of Sardinia"), InlineData("Novara", 8.62, 45.45, 1780, "Kingdom of Sardinia"), InlineData("Genoa", 8.95, 44.45, 1250, "Republic of Genoa")]
    [InlineData("Genoa", 8.95, 44.45, 1390, "Republic of Genoa"), InlineData("Genoa", 8.95, 44.45, 1405, "Kingdom of France"), InlineData("Genoa", 8.95, 44.45, 1430, "Duchy of Milan"), InlineData("Genoa", 8.95, 44.45, 1460, "Kingdom of France")]
    [InlineData("Genoa", 8.95, 44.45, 1482, "Republic of Genoa"), InlineData("Genoa", 8.95, 44.45, 1494, "Duchy of Milan"), InlineData("Genoa", 8.95, 44.45, 1505, "Kingdom of France"), InlineData("Genoa", 8.95, 44.45, 1518, "Kingdom of France")]
    [InlineData("Genoa", 8.95, 44.45, 1530, "Republic of Genoa"), InlineData("Genoa", 8.95, 44.45, 1780, "Republic of Genoa"), InlineData("Savona", 8.45, 44.33, 1310, "Republic of Genoa"), InlineData("Savona", 8.45, 44.33, 1390, "Republic of Genoa")]
    [InlineData("Savona", 8.45, 44.33, 1405, "Kingdom of France"), InlineData("Savona", 8.45, 44.33, 1430, "Duchy of Milan"), InlineData("Savona", 8.45, 44.33, 1460, "Kingdom of France"), InlineData("Savona", 8.45, 44.33, 1482, "Republic of Genoa")]
    [InlineData("Savona", 8.45, 44.33, 1494, "Duchy of Milan"), InlineData("Savona", 8.45, 44.33, 1505, "Kingdom of France"), InlineData("Savona", 8.45, 44.33, 1518, "Kingdom of France"), InlineData("Savona", 8.45, 44.33, 1530, "Republic of Genoa")]
    [InlineData("Savona", 8.45, 44.33, 1780, "Republic of Genoa"), InlineData("Albenga", 8.2, 44.07, 1310, "Republic of Genoa"), InlineData("Albenga", 8.2, 44.07, 1390, "Republic of Genoa"), InlineData("Albenga", 8.2, 44.07, 1405, "Kingdom of France")]
    [InlineData("Albenga", 8.2, 44.07, 1430, "Duchy of Milan"), InlineData("Albenga", 8.2, 44.07, 1460, "Republic of Genoa"), InlineData("Albenga", 8.2, 44.07, 1482, "Republic of Genoa"), InlineData("Albenga", 8.2, 44.07, 1494, "Duchy of Milan")]
    [InlineData("Albenga", 8.2, 44.07, 1505, "Kingdom of France"), InlineData("Albenga", 8.2, 44.07, 1518, "Kingdom of France"), InlineData("Albenga", 8.2, 44.07, 1530, "Republic of Genoa"), InlineData("Albenga", 8.2, 44.07, 1780, "Republic of Genoa")]
    [InlineData("Spezia", 9.85, 44.13, 1310, "Republic of Genoa"), InlineData("Spezia", 9.85, 44.13, 1390, "Republic of Genoa"), InlineData("Spezia", 9.85, 44.13, 1405, "Kingdom of France"), InlineData("Spezia", 9.85, 44.13, 1430, "Duchy of Milan")]
    [InlineData("Spezia", 9.85, 44.13, 1460, "Republic of Genoa"), InlineData("Spezia", 9.85, 44.13, 1482, "Republic of Genoa"), InlineData("Spezia", 9.85, 44.13, 1494, "Duchy of Milan"), InlineData("Spezia", 9.85, 44.13, 1505, "Kingdom of France")]
    [InlineData("Spezia", 9.85, 44.13, 1518, "Kingdom of France"), InlineData("Spezia", 9.85, 44.13, 1530, "Republic of Genoa"), InlineData("Spezia", 9.85, 44.13, 1780, "Republic of Genoa"), InlineData("Lucca", 10.5, 43.85, 1250, "Republic of Lucca")]
    [InlineData("Lucca", 10.5, 43.85, 1390, "Republic of Lucca"), InlineData("Lucca", 10.5, 43.85, 1405, "Lordship of Lucca"), InlineData("Lucca", 10.5, 43.85, 1430, "Lordship of Lucca"), InlineData("Lucca", 10.5, 43.85, 1460, "Republic of Lucca")]
    [InlineData("Lucca", 10.5, 43.85, 1780, "Republic of Lucca"), InlineData("Pisa", 10.42, 43.72, 1250, "Republic of Pisa"), InlineData("Pisa", 10.42, 43.72, 1390, "Republic of Pisa"), InlineData("Pisa", 10.42, 43.72, 1405, "Republic of Florence")]
    [InlineData("Pisa", 10.42, 43.72, 1570, "Republic of Florence"), InlineData("Pisa", 10.42, 43.72, 1596, "Grand Duchy of Tuscany"), InlineData("Pisa", 10.42, 43.72, 1780, "Grand Duchy of Tuscany"), InlineData("Piombino", 10.55, 42.95, 1405, "Lordship of Piombino")]
    [InlineData("Piombino", 10.55, 42.95, 1570, "Lordship of Piombino"), InlineData("Piombino", 10.55, 42.95, 1596, "Principality of Piombino"), InlineData("Piombino", 10.55, 42.95, 1780, "Principality of Piombino"), InlineData("Elba", 10.25, 42.78, 1250, "Republic of Pisa")]
    [InlineData("Elba", 10.25, 42.78, 1390, "Republic of Pisa"), InlineData("Elba", 10.25, 42.78, 1405, "Lordship of Piombino"), InlineData("Elba", 10.25, 42.78, 1530, "Lordship of Piombino"), InlineData("Elba", 10.25, 42.78, 1550, "Republic of Florence")]
    [InlineData("Elba", 10.25, 42.78, 1570, "Republic of Florence"), InlineData("Elba", 10.25, 42.78, 1596, "Grand Duchy of Tuscany"), InlineData("Elba", 10.25, 42.78, 1620, "Iberian Union"), InlineData("Elba", 10.25, 42.78, 1650, "Kingdom of Spain")]
    [InlineData("Elba", 10.25, 42.78, 1700, "Kingdom of Spain"), InlineData("Elba", 10.25, 42.78, 1780, "Kingdom of Naples"), InlineData("Grosseto", 11.12, 42.77, 1310, "Republic of Siena"), InlineData("Grosseto", 11.12, 42.77, 1550, "Republic of Siena")]
    [InlineData("Grosseto", 11.12, 42.77, 1570, "Republic of Florence"), InlineData("Grosseto", 11.12, 42.77, 1596, "Grand Duchy of Tuscany"), InlineData("Grosseto", 11.12, 42.77, 1780, "Grand Duchy of Tuscany"), InlineData("Ferrara", 11.62, 44.84, 1310, "Papal States")]
    [InlineData("Ferrara", 11.62, 44.84, 1350, "Lordship of Ferrara"), InlineData("Ferrara", 11.62, 44.84, 1460, "Lordship of Ferrara"), InlineData("Ferrara", 11.62, 44.84, 1482, "Duchy of Ferrara"), InlineData("Ferrara", 11.62, 44.84, 1596, "Duchy of Ferrara")]
    [InlineData("Ferrara", 11.62, 44.84, 1620, "Papal States"), InlineData("Ferrara", 11.62, 44.84, 1780, "Papal States"), InlineData("Comacchio", 12.17, 44.72, 1310, "Papal States"), InlineData("Comacchio", 12.17, 44.72, 1350, "Lordship of Ferrara")]
    [InlineData("Comacchio", 12.17, 44.72, 1460, "Lordship of Ferrara"), InlineData("Comacchio", 12.17, 44.72, 1482, "Duchy of Ferrara"), InlineData("Comacchio", 12.17, 44.72, 1596, "Duchy of Ferrara"), InlineData("Comacchio", 12.17, 44.72, 1620, "Papal States")]
    [InlineData("Comacchio", 12.17, 44.72, 1780, "Papal States"), InlineData("Ravenna", 12.19, 44.42, 1310, "Papal States"), InlineData("Ravenna", 12.19, 44.42, 1430, "Papal States"), InlineData("Ravenna", 12.19, 44.42, 1460, "Republic of Venice")]
    [InlineData("Ravenna", 12.19, 44.42, 1505, "Republic of Venice"), InlineData("Ravenna", 12.19, 44.42, 1518, "Papal States"), InlineData("Ravenna", 12.19, 44.42, 1780, "Papal States"), InlineData("Bologna", 11.34, 44.49, 1310, "Papal States")]
    [InlineData("Bologna", 11.34, 44.49, 1780, "Papal States"), InlineData("Modena", 10.92, 44.65, 1460, "Duchy of Modena and Reggio"), InlineData("Modena", 10.92, 44.65, 1780, "Duchy of Modena and Reggio"), InlineData("Mantua", 10.79, 45.13, 1460, "Margraviate of Mantua")]
    [InlineData("Mantua", 10.79, 45.13, 1518, "Margraviate of Mantua"), InlineData("Mantua", 10.79, 45.13, 1530, "Duchy of Mantua"), InlineData("Mantua", 10.79, 45.13, 1700, "Duchy of Mantua"), InlineData("Mantua", 10.79, 45.13, 1730, "Austria")]
    [InlineData("Mantua", 10.79, 45.13, 1780, "Austria")]
    // Prussia, Warmia and the Duchy of Warsaw, drawn after maps of 1688 and 1809, and the Palatinate
    [InlineData("Rutbah", 40.3, 33.0, 1920, "Mandatory Iraq"), InlineData("Samawah desert", 45, 30.3, 1920, "Mandatory Iraq"), InlineData("Arar", 41, 30.9, 1920, "Emirate of Jabal Shammar"), InlineData("Hafar al-Batin", 45.96, 28.43, 1920, "Third Saudi State")]
    [InlineData("West of Kuwait", 47.0, 29.3, 1920, "Emirate of Kuwait"), InlineData("Rutbah", 40.3, 33.0, 1921, "Mandatory Iraq"), InlineData("Samawah desert", 45, 30.3, 1921, "Mandatory Iraq"), InlineData("Arar", 41, 30.9, 1921, "Emirate of Jabal Shammar")]
    [InlineData("Hafar al-Batin", 45.96, 28.43, 1921, "Third Saudi State"), InlineData("West of Kuwait", 47.0, 29.3, 1921, "Emirate of Kuwait"), InlineData("Rutbah", 40.3, 33.0, 1922, "Kingdom of Iraq"), InlineData("Arar", 41, 30.9, 1922, "Third Saudi State")]
    [InlineData("Ahvaz", 48.68, 31.32, 1915, "Qajar Dynasty"), InlineData("Ahvaz", 48.68, 31.32, 1918, "Qajar Dynasty"), InlineData("Ahvaz", 48.68, 31.32, 1919, "Qajar Dynasty"), InlineData("Ahvaz", 48.68, 31.32, 1921, "Qajar Dynasty")]
    [InlineData("Ahvaz", 48.68, 31.32, 1922, "Qajar Dynasty"), InlineData("Abadan", 48.3, 30.34, 1915, "Qajar Dynasty"), InlineData("Abadan", 48.3, 30.34, 1919, "Qajar Dynasty"), InlineData("Abadan", 48.3, 30.34, 1921, "Qajar Dynasty")]
    [InlineData("Bushehr", 50.84, 28.97, 1916, "Qajar Dynasty"), InlineData("Bushehr", 50.84, 28.97, 1920, "Qajar Dynasty"), InlineData("Hamadan", 48.5, 34.8, 1918, "Qajar Dynasty"), InlineData("Hamadan", 48.5, 34.8, 1919, "Qajar Dynasty")]
    [InlineData("Rasht", 49.58, 37.28, 1915, "Qajar Dynasty"), InlineData("Rasht", 49.58, 37.28, 1916, "Qajar Dynasty"), InlineData("Rasht", 49.58, 37.28, 1918, "Qajar Dynasty"), InlineData("Rasht", 49.58, 37.28, 1919, "Qajar Dynasty")]
    [InlineData("Shatt al-Arab mouth", 48.75, 29.93, 1921, "Qajar Dynasty"), InlineData("Shatt al-Arab mouth", 48.75, 29.93, 1922, "Qajar Dynasty"), InlineData("Shatt al-Arab mouth", 48.75, 29.93, 1925, "Qajar Dynasty"), InlineData("Basra", 47.8, 30.5, 1918, "British Colonial Empire")]
    [InlineData("Baku", 49.8, 40.4, 1915, "Russian Empire")]
    [InlineData("Baghdad", 44.4, 33.3, 1919, "British Colonial Empire"), InlineData("Mosul", 43.1, 36.3, 1919, "British Colonial Empire"), InlineData("Aleppo", 37.2, 36.2, 1918, "British Colonial Empire"), InlineData("Aleppo", 37.2, 36.2, 1919, "British Colonial Empire")]
    [InlineData("Gaza", 34.45, 31.45, 1917, "British Colonial Empire"), InlineData("Beersheba", 34.8, 31.2, 1917, "British Colonial Empire"), InlineData("Jaffa", 34.8, 32.0, 1917, "Ottoman Empire"), InlineData("Jaffa", 34.8, 32.0, 1918, "Mandatory Palestine"), InlineData("Tehran", 51.4, 35.7, 1923, "Qajar Dynasty"), InlineData("Tehran", 51.4, 35.7, 1924, "Qajar Dynasty")]
    [InlineData("Tehran", 51.4, 35.7, 1925, "Qajar Dynasty"), InlineData("Tehran", 51.4, 35.7, 1926, "Pahlavi Dynasty")]
    // The war in Syria and Iraq from 2013, and Gaza
    [InlineData("Raqqa", 39.01, 35.95, 2015, "Islamic State")]
    [InlineData("Raqqa", 39.01, 35.95, 2018, "Autonomous Administration of North and East Syria")]
    [InlineData("Raqqa", 39.01, 35.95, 2026, "Syrian transitional government")]
    [InlineData("Mosul", 43.13, 36.34, 2012, "Republic of Iraq")]
    [InlineData("Mosul", 43.13, 36.34, 2015, "Islamic State")]
    [InlineData("Mosul", 43.13, 36.34, 2018, "Republic of Iraq")]
    [InlineData("Baghdad", 44.4, 33.3, 2010, "Republic of Iraq")]
    [InlineData("Baghdad", 44.4, 33.3, 2015, "Republic of Iraq")]
    [InlineData("Erbil", 44.01, 36.19, 2015, "Republic of Iraq")]
    [InlineData("Qamishli", 41.23, 37.03, 2015, "Autonomous Administration of North and East Syria")]
    [InlineData("Qamishli", 41.23, 37.03, 2026, "Autonomous Administration of North and East Syria")]
    [InlineData("Kobani", 38.35, 36.88, 2018, "Autonomous Administration of North and East Syria")]
    [InlineData("Afrin", 36.87, 36.51, 2015, "Autonomous Administration of North and East Syria")]
    [InlineData("Afrin", 36.87, 36.51, 2019, "Turkish-held northern Syria")]
    [InlineData("Afrin", 36.87, 36.51, 2026, "Syrian transitional government")]
    [InlineData("Idlib", 36.63, 35.93, 2014, "Syrian Arab Republic")]
    [InlineData("Idlib", 36.63, 35.93, 2017, "Syrian opposition")]
    [InlineData("Idlib", 36.63, 35.93, 2025, "Syrian transitional government")]
    [InlineData("Damascus", 36.3, 33.51, 2012, "Syrian Arab Republic")]
    [InlineData("Damascus", 36.3, 33.51, 2024, "Syrian Arab Republic")]
    [InlineData("Damascus", 36.3, 33.51, 2025, "Syrian transitional government")]
    [InlineData("Daraa", 36.1, 32.63, 2016, "Syrian opposition")]
    [InlineData("Daraa", 36.1, 32.63, 2019, "Syrian Arab Republic")]
    [InlineData("Suwayda", 36.57, 32.71, 2024, "Syrian Arab Republic")]
    [InlineData("Suwayda", 36.57, 32.71, 2025, "Druze forces in Suwayda")]
    [InlineData("Salkhad", 36.71, 32.49, 2026, "Druze forces in Suwayda")]
    [InlineData("Khalkhalah", 36.53, 33.06, 2026, "Syrian transitional government")]
    [InlineData("Palmyra", 38.28, 34.55, 2014, "Syrian Arab Republic")]
    [InlineData("Palmyra", 38.28, 34.55, 2015, "Islamic State")]
    [InlineData("Palmyra", 38.28, 34.55, 2016, "Syrian Arab Republic")]
    [InlineData("Gaza", 34.45, 31.5, 1951, "Kingdom of Egypt")]
    [InlineData("Gaza", 34.45, 31.5, 1955, "Republic of Egypt")]
    [InlineData("Gaza", 34.45, 31.5, 1990, "State of Israel")]
    [InlineData("Gaza", 34.45, 31.5, 2010, "Gaza/Hamas")]
    [InlineData("Khan Yunis", 34.3, 31.34, 2020, "Gaza/Hamas")]
    [InlineData("Ramallah", 35.2, 31.9, 2020, "State of Israel")]
    [InlineData("Golan", 35.69, 32.99, 1919, "Kingdom of Hejaz")]
    [InlineData("Golan", 35.69, 32.99, 1920, "Arab Kingdom of Syria")]
    [InlineData("Golan", 35.69, 32.99, 1930, "Syria")]
    [InlineData("Golan", 35.69, 32.99, 1947, "Second Syrian Republic")]
    [InlineData("Golan", 35.69, 32.99, 1948, "Second Syrian Republic")]
    [InlineData("Golan", 35.69, 32.99, 1966, "Syrian Arab Republic")]
    [InlineData("Golan", 35.69, 32.99, 1970, "State of Israel")]
    [InlineData("Safed", 35.5, 32.96, 1930, "Mandatory Palestine")]
    [InlineData("Quneitra", 35.824, 33.126, 1970, "State of Israel")]
    [InlineData("Quneitra", 35.824, 33.126, 1980, "Syrian Arab Republic")]
    [InlineData("Ein Gev", 35.64, 32.78, 1955, "State of Israel")]
    [InlineData("Rafah", 34.25, 31.29, 1980, "State of Israel")]
    [InlineData("Rafah", 34.25, 31.29, 2010, "Gaza/Hamas")]
    [InlineData("Rafah", 34.25, 31.28, 2025, "Gaza/Hamas")]
    [InlineData("Rafah", 34.25, 31.28, 2026, "State of Israel")]
    [InlineData("Beit Hanoun", 34.54, 31.54, 2026, "State of Israel")]
    [InlineData("Gaza City", 34.44, 31.52, 2026, "Gaza/Hamas")]
    [InlineData("Gaza City", 34.44, 31.52, 1948, "Kingdom of Egypt")]
    [InlineData("Beit Hanoun", 34.54, 31.54, 1950, "Kingdom of Egypt")]
    [InlineData("Beit Hanoun", 34.54, 31.54, 1963, "United Arab Republic")]
    [InlineData("Nirim", 34.4, 31.35, 1963, "State of Israel")]
    [InlineData("Coast north of Netanya", 34.89, 32.5, 1948, "State of Israel")]
    [InlineData("Coast north of Netanya", 34.89, 32.5, 1949, "State of Israel")]
    [InlineData("Coast north of Netanya", 34.89, 32.5, 1957, "State of Israel")]
    [InlineData("Coast north of Netanya", 34.89, 32.5, 1963, "State of Israel")]
    [InlineData("Tira", 34.95, 32.23, 1950, "State of Israel")]
    [InlineData("Tira", 34.95, 32.23, 1957, "State of Israel")]
    [InlineData("Tira", 34.95, 32.23, 1965, "State of Israel")]
    [InlineData("Eilat", 34.94, 29.58, 1950, "State of Israel")]
    [InlineData("Eilat", 34.94, 29.58, 1954, "State of Israel")]
    [InlineData("Eilat", 34.94, 29.58, 1974, "State of Israel")]
    [InlineData("Eilat", 34.94, 29.58, 1990, "State of Israel")]
    [InlineData("Eilat", 34.94, 29.58, 2020, "State of Israel")]
    [InlineData("Aqaba", 35.02, 29.54, 1954, "Kingdom of Jordan")]
    [InlineData("Kabul", 69.17, 34.53, 1979, "Afghanistan")]
    [InlineData("Kabul", 69.17, 34.53, 1980, "Union of Soviet Socialist Republics")]
    [InlineData("Kabul", 69.17, 34.53, 1988, "Afghanistan")]
    [InlineData("Kabul", 69.17, 34.53, 1991, "Afghanistan")]
    [InlineData("Kabul", 69.17, 34.53, 1992, "Afghanistan Mujahideen")]
    [InlineData("Kabul", 69.17, 34.53, 1996, "Afghanistan")]
    [InlineData("Kabul", 69.17, 34.53, 1997, "Taliban")]
    [InlineData("Kabul", 69.17, 34.53, 2002, "Afghanistan")]
    [InlineData("Kabul", 69.17, 34.53, 2021, "Afghanistan")]
    [InlineData("Kabul", 69.17, 34.53, 2022, "Taliban")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 1979, "Afghanistan")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 1988, "Union of Soviet Socialist Republics")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 1989, "Afghanistan")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 1991, "Afghanistan")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 1998, "Afghanistan")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 1999, "Taliban")]
    [InlineData("Mazar-i-Sharif", 67.11, 36.7, 2003, "Afghanistan")]
    [InlineData("Kandahar", 65.7, 31.62, 1990, "Afghanistan")]
    [InlineData("Kandahar", 65.7, 31.62, 1992, "Afghanistan Mujahideen")]
    [InlineData("Kandahar", 65.7, 31.62, 1996, "Taliban")]
    [InlineData("Kandahar", 65.7, 31.62, 2002, "Afghanistan")]
    [InlineData("Kandahar", 65.7, 31.62, 2026, "Taliban")]
    [InlineData("Bamyan", 67.83, 34.82, 1998, "Afghanistan")]
    [InlineData("Bamyan", 67.83, 34.82, 1999, "Taliban")]
    [InlineData("Panjshir", 69.6, 35.4, 2001, "Afghanistan")]
    [InlineData("Panjshir", 69.6, 35.4, 2026, "Taliban")]
    [InlineData("Khost", 69.95, 33.34, 1990, "Afghanistan")]
    [InlineData("Khost", 69.95, 33.34, 1991, "Afghanistan Mujahideen")]
    [InlineData("Near Qalqilya", 35.03, 32.1, 1948, "Palestinians")]
    [InlineData("Near Qalqilya", 35.03, 32.1, 1950, "Kingdom of Jordan")]
    [InlineData("Near Qalqilya", 35.03, 32.1, 1959, "Arab Federation")]
    [InlineData("Near Qalqilya", 35.03, 32.1, 1965, "Kingdom of Jordan")]
    [InlineData("Nablus", 35.26, 32.22, 1950, "Kingdom of Jordan")]
    [InlineData("Tyre", 35.25, 33.25, 1930, "Lebanon")]
    [InlineData("Tyre", 35.25, 33.25, 2006, "Lebanon")]
    [InlineData("Tyre", 35.25, 33.25, 2013, "Lebanon")]
    [InlineData("Naqoura", 35.14, 33.12, 1928, "Lebanon")]
    [InlineData("Naqoura", 35.14, 33.12, 1935, "Lebanon")]
    [InlineData("Naqoura", 35.14, 33.12, 1943, "Lebanon")]
    [InlineData("Naqoura", 35.14, 33.12, 1970, "Lebanon")]
    [InlineData("Naqoura", 35.14, 33.12, 2026, "Lebanon")]
    [InlineData("Bint Jbeil", 35.43, 33.12, 2010, "Lebanon")]
    [InlineData("Nirim, east of Gaza", 34.42, 31.35, 2026, "State of Israel")]
    [InlineData("Farasan Islands", 41.98, 16.72, 1916, "Ottoman Empire")]
    [InlineData("Farasan Islands", 41.98, 16.72, 1920, "Emirate of Asir")]
    [InlineData("Farasan Islands", 41.98, 16.72, 1930, "Kingdom of Hejaz and Nejd")]
    [InlineData("Farasan Islands", 41.98, 16.72, 1950, "Kingdom of Saudi Arabia")]
    [InlineData("Farasan Islands", 41.98, 16.72, 2026, "Kingdom of Saudi Arabia")]
    // The Kurdish north of Iraq, Somalia and Tigray
    [InlineData("Erbil", 44.01, 36.19, 1991, "Iraqi Republic")]
    [InlineData("Erbil", 44.01, 36.19, 1992, "Kurdistan Region")]
    [InlineData("Erbil", 44.01, 36.19, 2002, "Kurdistan Region")]
    [InlineData("Erbil", 44.01, 36.19, 2003, "Coalition Provisional Authority")]
    [InlineData("Erbil", 44.01, 36.19, 2004, "Republic of Iraq")]
    [InlineData("Sulaymaniyah", 45.43, 35.56, 2000, "Kurdistan Region")]
    [InlineData("Sulaymaniyah", 45.43, 35.56, 2006, "Republic of Iraq")]
    [InlineData("Kirkuk", 44.39, 35.47, 1995, "Iraqi Republic")]
    [InlineData("Mosul", 43.13, 36.34, 1995, "Iraqi Republic")]
    [InlineData("Hargeisa", 44.06, 9.56, 1990, "Federal Republic of Somalia")]
    [InlineData("Hargeisa", 44.06, 9.56, 1991, "Somaliland")]
    [InlineData("Hargeisa", 44.06, 9.56, 2026, "Somaliland")]
    [InlineData("Las Anod", 47.36, 8.48, 1995, "Federal Republic of Somalia")]
    [InlineData("Las Anod", 47.36, 8.48, 2005, "Puntland")]
    [InlineData("Las Anod", 47.36, 8.48, 2010, "Somaliland")]
    [InlineData("Las Anod", 47.36, 8.48, 2024, "Federal Republic of Somalia")]
    [InlineData("Garowe", 48.48, 8.4, 1998, "Federal Republic of Somalia")]
    [InlineData("Garowe", 48.48, 8.4, 1999, "Puntland")]
    [InlineData("Garowe", 48.48, 8.4, 2026, "Puntland")]
    [InlineData("Bosaso", 49.18, 11.27, 2010, "Puntland")]
    [InlineData("Mogadishu", 45.33, 2.05, 2000, "Federal Republic of Somalia")]
    [InlineData("Mogadishu airport", 45.305, 2.02, 2010, "Federal Republic of Somalia")]
    [InlineData("Mogadishu", 45.33, 2.05, 2026, "Federal Republic of Somalia")]
    [InlineData("Baidoa", 43.65, 3.11, 2008, "Federal Republic of Somalia")]
    [InlineData("Baidoa", 43.65, 3.11, 2009, "Al-Shabaab")]
    [InlineData("Baidoa", 43.65, 3.11, 2012, "Federal Republic of Somalia")]
    [InlineData("Kismayo", 42.54, -0.34, 2012, "Al-Shabaab")]
    [InlineData("Kismayo", 42.54, -0.34, 2014, "Federal Republic of Somalia")]
    [InlineData("Kismayo", 42.54, -0.34, 2025, "Jubaland")]
    [InlineData("Jilib", 42.77, 0.49, 2010, "Al-Shabaab")]
    [InlineData("Jilib", 42.77, 0.49, 2026, "Al-Shabaab")]
    [InlineData("Bardera", 42.28, 2.34, 2015, "Al-Shabaab")]
    [InlineData("Bardera", 42.28, 2.34, 2016, "Federal Republic of Somalia")]
    [InlineData("Bardera", 42.28, 2.34, 2026, "Jubaland")]
    [InlineData("Mekelle", 39.48, 13.5, 2020, "Ethiopia")]
    [InlineData("Mekelle", 39.48, 13.5, 2021, "Tigray")]
    [InlineData("Mekelle", 39.48, 13.5, 2022, "Tigray")]
    [InlineData("Mekelle", 39.48, 13.5, 2024, "Ethiopia")]
    [InlineData("Mekelle", 39.48, 13.5, 2026, "Tigray")]
    [InlineData("Humera", 36.62, 14.28, 2022, "Ethiopia")]
    [InlineData("Alamata", 39.56, 12.42, 2021, "Ethiopia")]
    [InlineData("Alamata", 39.56, 12.42, 2022, "Tigray")]
    [InlineData("Addis Ababa", 38.74, 9.03, 2022, "Ethiopia")]
    // The wars in Yemen and Sudan, and South Sudan from its independence
    [InlineData("Sanaa", 44.21, 15.35, 2013, "Republic of Yemen")]
    [InlineData("Sanaa", 44.21, 15.35, 2016, "Houthis")]
    [InlineData("Sanaa", 44.21, 15.35, 2026, "Houthis")]
    [InlineData("Sa'dah", 43.76, 16.94, 2010, "Republic of Yemen")]
    [InlineData("Sa'dah", 43.76, 16.94, 2012, "Houthis")]
    [InlineData("Sa'dah", 43.76, 16.94, 2026, "Houthis")]
    [InlineData("Hodeidah", 42.98, 14.79, 2014, "Republic of Yemen")]
    [InlineData("Hodeidah", 42.98, 14.79, 2018, "Houthis")]
    [InlineData("Hodeidah", 42.98, 14.79, 2026, "Houthis")]
    [InlineData("Aden", 45.02, 12.8, 2014, "Republic of Yemen")]
    [InlineData("Aden", 45.02, 12.8, 2017, "Republic of Yemen")]
    [InlineData("Aden", 45.02, 12.8, 2021, "Southern Transitional Council")]
    [InlineData("Aden", 45.02, 12.8, 2026, "Republic of Yemen")]
    [InlineData("Marib", 45.33, 15.46, 2015, "Republic of Yemen")]
    [InlineData("Marib", 45.33, 15.46, 2022, "Republic of Yemen")]
    [InlineData("Marib", 45.33, 15.46, 2026, "Republic of Yemen")]
    [InlineData("Al Hazm", 44.78, 16.16, 2018, "Republic of Yemen")]
    [InlineData("Al Hazm", 44.78, 16.16, 2021, "Houthis")]
    [InlineData("Taiz", 44.02, 13.58, 2016, "Republic of Yemen")]
    [InlineData("Taiz", 44.02, 13.58, 2026, "Republic of Yemen")]
    [InlineData("Mukalla", 49.13, 14.54, 2014, "Republic of Yemen")]
    [InlineData("Mukalla", 49.13, 14.54, 2015, "Al-Qaeda in Yemen")]
    [InlineData("Mukalla", 49.13, 14.54, 2017, "Republic of Yemen")]
    [InlineData("Mukalla", 49.13, 14.54, 2024, "Southern Transitional Council")]
    [InlineData("Mukalla", 49.13, 14.54, 2026, "Republic of Yemen")]
    [InlineData("Seiyun", 48.79, 15.94, 2015, "Republic of Yemen")]
    [InlineData("Seiyun", 48.79, 15.94, 2025, "Republic of Yemen")]
    [InlineData("Seiyun", 48.79, 15.94, 2026, "Republic of Yemen")]
    [InlineData("Ataq", 46.83, 14.54, 2021, "Republic of Yemen")]
    [InlineData("Ataq", 46.83, 14.54, 2024, "Southern Transitional Council")]
    [InlineData("Zinjibar", 45.38, 13.13, 2016, "Al-Qaeda in Yemen")]
    [InlineData("Zinjibar", 45.38, 13.13, 2021, "Southern Transitional Council")]
    [InlineData("Socotra", 53.9, 12.5, 2019, "Republic of Yemen")]
    [InlineData("Socotra", 53.9, 12.5, 2021, "Southern Transitional Council")]
    [InlineData("Socotra", 53.9, 12.5, 2026, "Republic of Yemen")]
    [InlineData("Khartoum", 32.54, 15.57, 2022, "Republic of Sudan")]
    [InlineData("Khartoum", 32.54, 15.57, 2023, "Rapid Support Forces")]
    [InlineData("Khartoum", 32.54, 15.57, 2024, "Rapid Support Forces")]
    [InlineData("Khartoum", 32.54, 15.57, 2025, "Republic of Sudan")]
    [InlineData("Port Sudan", 37.2, 19.6, 2026, "Republic of Sudan")]
    [InlineData("El Geneina", 22.45, 13.45, 2022, "Republic of Sudan")]
    [InlineData("El Geneina", 22.45, 13.45, 2023, "Rapid Support Forces")]
    [InlineData("El Geneina", 22.45, 13.45, 2026, "Rapid Support Forces")]
    [InlineData("Nyala", 24.88, 12.05, 2023, "Republic of Sudan")]
    [InlineData("Nyala", 24.88, 12.05, 2024, "Rapid Support Forces")]
    [InlineData("El Fasher", 25.35, 13.63, 2025, "Republic of Sudan")]
    [InlineData("El Fasher", 25.35, 13.63, 2026, "Rapid Support Forces")]
    [InlineData("Wad Madani", 33.52, 14.4, 2023, "Republic of Sudan")]
    [InlineData("Wad Madani", 33.52, 14.4, 2024, "Rapid Support Forces")]
    [InlineData("Wad Madani", 33.52, 14.4, 2025, "Republic of Sudan")]
    [InlineData("El Obeid", 30.22, 13.18, 2024, "Republic of Sudan")]
    [InlineData("El Obeid", 30.22, 13.18, 2026, "Republic of Sudan")]
    [InlineData("Kauda", 30.52, 11.1, 2011, "Republic of Sudan")]
    [InlineData("Kauda", 30.52, 11.1, 2013, "SPLM-N")]
    [InlineData("Kauda", 30.52, 11.1, 2026, "SPLM-N")]
    [InlineData("West of Kurmuk", 34.2, 10.55, 2013, "SPLM-N")]
    [InlineData("Jebel Marra", 24.27, 12.95, 2022, "Republic of Sudan")]
    [InlineData("Jebel Marra", 24.27, 12.95, 2024, "Sudan Liberation Movement (al-Nur)")]
    [InlineData("Juba", 31.58, 4.85, 2011, "Republic of Sudan")]
    [InlineData("Juba", 31.58, 4.85, 2012, "South Sudan")]
    [InlineData("Juba", 31.58, 4.85, 2026, "South Sudan")]
    // The border of Argentina, Paraguay and Bolivia is the Pilcomayo, and that with Brazil the rivers around Misiones
    [InlineData("Pilcomayo, south bank", -62.1, -22.9, 1850, "Paraguay")]
    [InlineData("Pilcomayo, south bank", -62.1, -22.9, 1900, "Argentine Republic")]
    [InlineData("Pilcomayo, south bank", -62.1, -22.9, 2026, "Argentine Republic")]
    [InlineData("Pilcomayo, south bank", -61.1, -23.7, 1950, "Argentine Republic")]
    [InlineData("Formosa opposite Asunción", -57.7, -25.4, 2026, "Argentine Republic")]
    [InlineData("Pilcomayo, north bank", -61.5, -22.9, 2026, "Paraguay")]
    [InlineData("Pilcomayo, north bank", -61.5, -22.9, 1900, "Bolivia")]
    [InlineData("East of Misiones", -53.8, -26.3, 1900, "Argentine Republic")]
    [InlineData("East of Misiones", -53.8, -26.3, 2026, "Argentine Republic")]
    [InlineData("Zugdidi", 41.87, 42.51, 1710, "Principality of Mingrelia"), InlineData("Zugdidi", 41.87, 42.51, 1795, "Principality of Mingrelia"), InlineData("Zugdidi", 41.87, 42.51, 1840, "Principality of Mingrelia"), InlineData("Zugdidi", 41.87, 42.51, 1865, "Principality of Mingrelia")]
    [InlineData("Zugdidi", 41.87, 42.51, 1867, "Russian Empire"), InlineData("Anaklia", 41.6, 42.37, 1806, "Principality of Mingrelia"), InlineData("Anaklia", 41.6, 42.37, 1840, "Principality of Mingrelia"), InlineData("Redut Kale", 41.68, 42.27, 1806, "Principality of Mingrelia")]
    [InlineData("Redut Kale", 41.68, 42.27, 1840, "Principality of Mingrelia"), InlineData("Gali", 41.73, 42.63, 1840, "Principality of Abkhazia"), InlineData("Ochamchire", 41.5, 42.72, 1840, "Principality of Abkhazia"), InlineData("Poti", 41.7, 42.14, 1820, "Ottoman Empire")]
    [InlineData("Poti", 41.7, 42.14, 1840, "Russian Empire")]
    [InlineData("Algiers", 3.06, 36.75, 1829, "Regency of Algiers"), InlineData("Algiers", 3.06, 36.75, 1831, "French Algeria"), InlineData("Constantine", 6.61, 36.36, 1830, "Regency of Algiers"), InlineData("Constantine", 6.61, 36.36, 1835, "Beylik of Constantine")]
    [InlineData("Constantine", 6.61, 36.36, 1838, "French Algeria"), InlineData("Mascara", 0.14, 35.4, 1835, "Emirate of Abdelkader"), InlineData("Mascara", 0.14, 35.4, 1844, "French Algeria"), InlineData("Jaghbub", 24.5, 29.75, 1860, "Senussi Order")]
    [InlineData("Kufra", 23.3, 24.2, 1900, "Senussi Order"), InlineData("Kufra", 23.3, 24.2, 1908, "Senussi Order"), InlineData("Kufra", 23.3, 24.2, 1912, "Libya"), InlineData("Erfurt", 11.03, 50.98, 600, "Kingdom of the Franks")]
    [InlineData("Erfurt", 11.03, 50.98, 635, "Duchy of Thuringia"), InlineData("Erfurt", 11.03, 50.98, 700, "Duchy of Thuringia"), InlineData("Erfurt", 11.03, 50.98, 722, "Kingdom of the Franks"), InlineData("Regensburg", 12.1, 49.0, 750, "Bavarians")]
    [InlineData("Regensburg", 12.1, 49.0, 800, "Kingdom of the Franks"), InlineData("Regensburg", 12.1, 49.0, 820, "Bavaria (Carolingian kingdom)"), InlineData("Visoko", 18.18, 43.99, 1160, "Banate of Bosnia"), InlineData("Visoko", 18.18, 43.99, 1185, "Banate of Bosnia")]
    [InlineData("Visoko", 18.18, 43.99, 1377, "Banate of Bosnia"), InlineData("Visoko", 18.18, 43.99, 1378, "Kingdom of Bosnia"), InlineData("Livno", 17.0, 43.83, 1350, "Banate of Bosnia"), InlineData("Knin", 16.2, 44.04, 1385, "Kingdom of Hungary")]
    [InlineData("Knin", 16.2, 44.04, 1392, "Kingdom of Bosnia"), InlineData("Tbilisi", 44.8, 41.7, 1245, "Kingdom of Georgia"), InlineData("Tbilisi", 44.8, 41.7, 1300, "Kingdom of Georgia"), InlineData("Tbilisi", 44.8, 41.7, 1400, "Kingdom of Georgia")]
    [InlineData("Kutaisi", 42.7, 42.25, 1245, "Kingdom of Georgia"), InlineData("Kutaisi", 42.7, 42.25, 1300, "Kingdom of Western Georgia"), InlineData("Kutaisi", 42.7, 42.25, 1331, "Kingdom of Georgia"), InlineData("Kutaisi", 42.7, 42.25, 1590, "Kingdom of Imereti")]
    [InlineData("Akhaltsikhe", 43.0, 41.64, 1262, "Kingdom of Georgia"), InlineData("Akhaltsikhe", 43.0, 41.64, 1300, "Samtskhe-Saatabago"), InlineData("Zugdidi", 41.87, 42.51, 1590, "Principality of Mingrelia")]
    [InlineData("Bielsko", 19.03, 49.82, 1745, "Kingdom of Bohemia"), InlineData("Bielsko", 19.03, 49.82, 1760, "Austria"), InlineData("Bielsko", 19.03, 49.82, 1780, "Austria"), InlineData("Bielsko", 19.03, 49.82, 1807, "Austrian Empire")]
    [InlineData("Bielsko", 19.03, 49.82, 1850, "Austrian Empire"), InlineData("Bielsko", 19.03, 49.82, 1867, "Austrian Empire"), InlineData("Bielsko", 19.03, 49.82, 1869, "Austria-Hungary"), InlineData("Bielsko", 19.03, 49.82, 1900, "Austria-Hungary")]
    [InlineData("Bielsko", 19.03, 49.82, 1916, "Austria-Hungary"), InlineData("Cieszyn", 18.63, 49.75, 1745, "Kingdom of Bohemia"), InlineData("Cieszyn", 18.63, 49.75, 1760, "Austria"), InlineData("Cieszyn", 18.63, 49.75, 1780, "Austria")]
    [InlineData("Cieszyn", 18.63, 49.75, 1807, "Austrian Empire"), InlineData("Cieszyn", 18.63, 49.75, 1850, "Austrian Empire"), InlineData("Cieszyn", 18.63, 49.75, 1867, "Austrian Empire"), InlineData("Cieszyn", 18.63, 49.75, 1869, "Austria-Hungary")]
    [InlineData("Cieszyn", 18.63, 49.75, 1900, "Austria-Hungary"), InlineData("Cieszyn", 18.63, 49.75, 1916, "Austria-Hungary"), InlineData("Sosnowiec", 19.14, 50.29, 1448, "Kingdom of Poland"), InlineData("Sosnowiec", 19.14, 50.29, 1500, "House of Jagiellon")]
    [InlineData("Sosnowiec", 19.14, 50.29, 1600, "Polish-Lithuanian Commonwealth"), InlineData("Sosnowiec", 19.14, 50.29, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Sosnowiec", 19.14, 50.29, 1800, "Kingdom of Prussia"), InlineData("Sosnowiec", 19.14, 50.29, 1814, "Russian Empire")]
    [InlineData("Sosnowiec", 19.14, 50.29, 1850, "Congress Poland"), InlineData("Sosnowiec", 19.14, 50.29, 1867, "Congress Poland"), InlineData("Sosnowiec", 19.14, 50.29, 1869, "Russian Empire"), InlineData("Sosnowiec", 19.14, 50.29, 1900, "Russian Empire")]
    [InlineData("Pszczyna", 18.95, 49.99, 1745, "Kingdom of Prussia"), InlineData("Pszczyna", 18.95, 49.99, 1850, "Kingdom of Prussia"), InlineData("Pszczyna", 18.95, 49.99, 1900, "German Empire"), InlineData("Amberg", 11.86, 49.44, 1707, "Duchy of Bavaria")]
    [InlineData("Amberg", 11.86, 49.44, 1710, "Electoral Palatinate"), InlineData("Amberg", 11.86, 49.44, 1715, "Duchy of Bavaria"), InlineData("Porto Tolle", 12.33, 44.95, 1856, "Austrian Empire"), InlineData("Porto Tolle", 12.33, 44.95, 1865, "Austrian Empire")]
    [InlineData("Kandy", 80.63, 7.29, 1580, "Portuguese Ceylon"), InlineData("Kandy", 80.63, 7.29, 1600, "Kingdom of Kandy"), InlineData("Kandy", 80.63, 7.29, 1700, "Kingdom of Kandy"), InlineData("Kandy", 80.63, 7.29, 1800, "Kingdom of Kandy")]
    [InlineData("Kandy", 80.63, 7.29, 1814, "Kingdom of Kandy"), InlineData("Kandy", 80.63, 7.29, 1815, "British Ceylon"), InlineData("Colombo", 79.9, 6.95, 1600, "Portuguese Ceylon"), InlineData("Colombo", 79.9, 6.95, 1700, "Dutch Ceylon")]
    [InlineData("Colombo", 79.9, 6.95, 1800, "British Ceylon")]
    [InlineData("South of the Vistula", 20.24, 50.0, 1816, "Austrian Empire"), InlineData("South of the Vistula", 20.24, 50.0, 1840, "Austrian Empire"), InlineData("South of the Vistula", 20.24, 50.0, 1850, "Austrian Empire"), InlineData("South of the Vistula", 20.24, 50.0, 1867, "Austrian Empire")]
    [InlineData("South of the Vistula", 20.24, 50.0, 1900, "Austria-Hungary"), InlineData("Myslowitz border", 19.16, 50.12, 1830, "Free City of Krakow"), InlineData("Myslowitz border", 19.16, 50.12, 1850, "Austrian Empire"), InlineData("Myslowitz border", 19.16, 50.12, 1900, "Austria-Hungary")]
    [InlineData("West of Kety", 19.17, 49.88, 1830, "Austrian Empire"), InlineData("West of Kety", 19.17, 49.88, 1850, "Austrian Empire"), InlineData("West of Kety", 19.17, 49.88, 1867, "Austrian Empire"), InlineData("West of Kety", 19.17, 49.88, 1869, "Austria-Hungary")]
    [InlineData("West of Kety", 19.17, 49.88, 1900, "Austria-Hungary"), InlineData("Northeast of Krakow", 20.72, 50.31, 1850, "Congress Poland")]
    [InlineData("Aigle", 6.97, 46.32, 1803, "Swiss Confederation"), InlineData("Aigle", 6.97, 46.32, 1808, "Swiss Confederation"), InlineData("Aigle", 6.97, 46.32, 1812, "Swiss Confederation"), InlineData("Kandersteg", 7.67, 46.49, 1803, "Swiss Confederation")]
    [InlineData("Kandersteg", 7.67, 46.49, 1808, "Swiss Confederation"), InlineData("Kandersteg", 7.67, 46.49, 1812, "Swiss Confederation"), InlineData("North of the Goms", 8.206, 46.544, 1808, "Swiss Confederation"), InlineData("Sion", 7.36, 46.23, 1808, "Valais Republic")]
    [InlineData("Sion", 7.36, 46.23, 1812, "First French Empire"), InlineData("Tilsit", 21.9, 55.05, 1806, "Kingdom of Prussia"), InlineData("Tilsit", 21.9, 55.05, 1807, "Kingdom of Prussia"), InlineData("Tilsit", 21.9, 55.05, 1808, "Kingdom of Prussia")]
    [InlineData("Tilsit", 21.9, 55.05, 1809, "Kingdom of Prussia"), InlineData("Labiau", 21.2, 54.9, 1807, "Kingdom of Prussia"), InlineData("Tauroggen", 22.29, 55.25, 1807, "Russian Empire"), InlineData("North of the Neman", 23.066, 55.159, 1807, "Russian Empire")]
    [InlineData("Oswiecim", 19.22, 50.03, 1770, "Polish-Lithuanian Commonwealth"), InlineData("Oswiecim", 19.22, 50.03, 1780, "Austria"), InlineData("Oswiecim", 19.22, 50.03, 1796, "Austria"), InlineData("Oswiecim", 19.22, 50.03, 1807, "Austrian Empire")]
    [InlineData("Oswiecim", 19.22, 50.03, 1811, "Austrian Empire"), InlineData("Oswiecim", 19.22, 50.03, 1814, "Austrian Empire"), InlineData("Oswiecim", 19.22, 50.03, 1830, "Austrian Empire"), InlineData("Oswiecim", 19.22, 50.03, 1850, "Austrian Empire")]
    [InlineData("Zator", 19.44, 49.99, 1770, "Polish-Lithuanian Commonwealth"), InlineData("Zator", 19.44, 49.99, 1780, "Austria"), InlineData("Zator", 19.44, 49.99, 1796, "Austria"), InlineData("Zator", 19.44, 49.99, 1807, "Austrian Empire")]
    [InlineData("Zator", 19.44, 49.99, 1811, "Austrian Empire"), InlineData("Zator", 19.44, 49.99, 1814, "Austrian Empire"), InlineData("Zator", 19.44, 49.99, 1830, "Austrian Empire"), InlineData("Zator", 19.44, 49.99, 1850, "Austrian Empire")]
    [InlineData("Kety", 19.22, 49.88, 1770, "Polish-Lithuanian Commonwealth"), InlineData("Kety", 19.22, 49.88, 1780, "Austria"), InlineData("Kety", 19.22, 49.88, 1796, "Austria"), InlineData("Kety", 19.22, 49.88, 1807, "Austrian Empire")]
    [InlineData("Kety", 19.22, 49.88, 1811, "Austrian Empire"), InlineData("Kety", 19.22, 49.88, 1814, "Austrian Empire"), InlineData("Kety", 19.22, 49.88, 1830, "Austrian Empire"), InlineData("Kety", 19.22, 49.88, 1850, "Austrian Empire")]
    [InlineData("Wadowice", 19.49, 49.88, 1830, "Austrian Empire"), InlineData("Wieliczka", 20.06, 49.98, 1830, "Austrian Empire"), InlineData("Chrzanow", 19.4, 50.14, 1811, "Duchy of Warsaw"), InlineData("Chrzanow", 19.4, 50.14, 1830, "Free City of Krakow")]
    [InlineData("Chrzanow", 19.4, 50.14, 1850, "Austrian Empire"), InlineData("Chrzanow", 19.4, 50.14, 1900, "Austria-Hungary")]
    [InlineData("Hamburg", 9.99, 53.55, 1807, "Free City of Hamburg"), InlineData("Hamburg", 9.99, 53.55, 1808, "Free City of Hamburg"), InlineData("Hamburg", 9.99, 53.55, 1810, "Free City of Hamburg"), InlineData("Bremen", 8.81, 53.08, 1807, "Free City of Bremen")]
    [InlineData("Bremen", 8.81, 53.08, 1808, "Free City of Bremen"), InlineData("Bremen", 8.81, 53.08, 1810, "Free City of Bremen"), InlineData("Lübeck", 10.69, 53.87, 1807, "Free City of Lübeck"), InlineData("Lübeck", 10.69, 53.87, 1808, "Free City of Lübeck")]
    [InlineData("Lübeck", 10.69, 53.87, 1810, "Free City of Lübeck"), InlineData("Hamburg", 9.99, 53.55, 1811, "First French Empire"), InlineData("Ratzeburg", 10.95, 53.75, 1808, "Mecklenburg-Strelitz"), InlineData("East of Hamburg", 10.242, 53.665, 1810, "Kingdom of Westphalia")]
    [InlineData("Zywiec", 18.934, 49.581, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Zywiec", 18.934, 49.581, 1780, "Austria"), InlineData("Zywiec", 18.934, 49.581, 1794, "Austria"), InlineData("Zywiec", 18.934, 49.581, 1805, "Austria")]
    [InlineData("Zywiec", 18.934, 49.581, 1806, "Austrian Empire"), InlineData("Zywiec", 18.934, 49.581, 1807, "Austrian Empire")]
    [InlineData("Zywiec", 18.934, 49.581, 1808, "Austrian Empire"), InlineData("North of the Bug", 21.847, 52.707, 1808, "Duchy of Warsaw"), InlineData("South of the Neman", 23.323, 55.084, 1808, "Duchy of Warsaw"), InlineData("North of the Neman", 23.066, 55.159, 1808, "Russian Empire")]
    [InlineData("North of the Elbe", 11.679, 53.101, 1808, "Kingdom of Prussia"), InlineData("Rees", 6.493, 51.841, 1808, "Grand Duchy of Berg"), InlineData("Emmerich", 6.239, 51.861, 1808, "Grand Duchy of Berg"), InlineData("Dithmarschen", 8.743, 53.964, 1808, "Denmark-Norway")]
    [InlineData("East of Hamburg", 10.242, 53.665, 1808, "Electorate of Hanover"), InlineData("East of Hamburg", 10.242, 53.665, 1809, "Electorate of Hanover"), InlineData("Near Cuxhaven", 8.503, 53.915, 1808, "Free City of Hamburg"), InlineData("Southwest of Lübeck", 10.453, 53.806, 1808, "Free City of Lübeck")]
    [InlineData("Warsaw", 21, 52.23, 1807, "Duchy of Warsaw"), InlineData("Posen", 16.93, 52.41, 1807, "Duchy of Warsaw"), InlineData("Bromberg", 18, 53.12, 1807, "Duchy of Warsaw"), InlineData("Culm", 18.45, 53.35, 1807, "Duchy of Warsaw")]
    [InlineData("Thorn", 18.6, 53.01, 1807, "Duchy of Warsaw"), InlineData("Suwalki", 22.93, 54.1, 1807, "Duchy of Warsaw"), InlineData("Kalisz", 18.08, 51.76, 1807, "Duchy of Warsaw"), InlineData("Graudenz", 18.77, 53.48, 1807, "Kingdom of Prussia")]
    [InlineData("Danzig", 18.6, 54.35, 1807, "Free City of Danzig"), InlineData("Konigsberg", 20.5, 54.7, 1807, "Kingdom of Prussia"), InlineData("Breslau", 17.03, 51.11, 1807, "Kingdom of Prussia"), InlineData("Bialystok", 23.16, 53.13, 1807, "Russian Empire")]
    [InlineData("Lublin", 22.57, 51.25, 1807, "Austrian Empire"), InlineData("Warsaw", 21, 52.23, 1806, "Kingdom of Prussia")]
    [InlineData("Konigsberg", 20.5, 54.7, 1500, "Teutonic Order"), InlineData("Konigsberg", 20.5, 54.7, 1550, "Duchy of Prussia"), InlineData("Konigsberg", 20.5, 54.7, 1640, "Duchy of Prussia"), InlineData("Konigsberg", 20.5, 54.7, 1690, "Brandenburg-Prussia")]
    [InlineData("Konigsberg", 20.5, 54.7, 1708, "Kingdom of Prussia"), InlineData("Konigsberg", 20.5, 54.7, 1750, "Kingdom of Prussia"), InlineData("Konigsberg", 20.5, 54.7, 1762, "Russian Empire"), InlineData("Konigsberg", 20.5, 54.7, 1808, "Kingdom of Prussia")]
    [InlineData("Konigsberg", 20.5, 54.7, 1860, "Kingdom of Prussia"), InlineData("Konigsberg", 20.5, 54.7, 1900, "German Empire"), InlineData("Memel", 21.15, 55.7, 1500, "Teutonic Order"), InlineData("Memel", 21.15, 55.7, 1550, "Duchy of Prussia")]
    [InlineData("Memel", 21.15, 55.7, 1640, "Duchy of Prussia"), InlineData("Memel", 21.15, 55.7, 1690, "Brandenburg-Prussia"), InlineData("Memel", 21.15, 55.7, 1708, "Kingdom of Prussia"), InlineData("Memel", 21.15, 55.7, 1750, "Kingdom of Prussia")]
    [InlineData("Memel", 21.15, 55.7, 1762, "Russian Empire"), InlineData("Memel", 21.15, 55.7, 1808, "Kingdom of Prussia"), InlineData("Memel", 21.15, 55.7, 1860, "Kingdom of Prussia"), InlineData("Memel", 21.15, 55.7, 1900, "German Empire")]
    [InlineData("Marienwerder", 18.95, 53.73, 1500, "Teutonic Order"), InlineData("Marienwerder", 18.95, 53.73, 1550, "Duchy of Prussia"), InlineData("Marienwerder", 18.95, 53.73, 1640, "Duchy of Prussia"), InlineData("Marienwerder", 18.95, 53.73, 1690, "Brandenburg-Prussia")]
    [InlineData("Marienwerder", 18.95, 53.73, 1708, "Kingdom of Prussia"), InlineData("Marienwerder", 18.95, 53.73, 1860, "Kingdom of Prussia"), InlineData("Marienwerder", 18.95, 53.73, 1900, "German Empire"), InlineData("Osterode", 19.97, 53.7, 1500, "Teutonic Order")]
    [InlineData("Osterode", 19.97, 53.7, 1550, "Duchy of Prussia"), InlineData("Osterode", 19.97, 53.7, 1640, "Duchy of Prussia"), InlineData("Osterode", 19.97, 53.7, 1690, "Brandenburg-Prussia"), InlineData("Osterode", 19.97, 53.7, 1708, "Kingdom of Prussia")]
    [InlineData("Osterode", 19.97, 53.7, 1750, "Kingdom of Prussia"), InlineData("Osterode", 19.97, 53.7, 1762, "Russian Empire"), InlineData("Osterode", 19.97, 53.7, 1808, "Kingdom of Prussia"), InlineData("Osterode", 19.97, 53.7, 1860, "Kingdom of Prussia")]
    [InlineData("Osterode", 19.97, 53.7, 1900, "German Empire"), InlineData("Lyck", 22.35, 53.83, 1500, "Teutonic Order"), InlineData("Lyck", 22.35, 53.83, 1550, "Duchy of Prussia"), InlineData("Lyck", 22.35, 53.83, 1640, "Duchy of Prussia")]
    [InlineData("Lyck", 22.35, 53.83, 1690, "Brandenburg-Prussia"), InlineData("Lyck", 22.35, 53.83, 1708, "Kingdom of Prussia"), InlineData("Lyck", 22.35, 53.83, 1750, "Kingdom of Prussia"), InlineData("Lyck", 22.35, 53.83, 1762, "Russian Empire")]
    [InlineData("Lyck", 22.35, 53.83, 1808, "Kingdom of Prussia"), InlineData("Lyck", 22.35, 53.83, 1860, "Kingdom of Prussia"), InlineData("Lyck", 22.35, 53.83, 1900, "German Empire"), InlineData("Elbing", 19.4, 54.16, 1500, "House of Jagiellon")]
    [InlineData("Elbing", 19.4, 54.16, 1550, "House of Jagiellon"), InlineData("Elbing", 19.4, 54.16, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Elbing", 19.4, 54.16, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Elbing", 19.4, 54.16, 1708, "Pro-Swedish Poland")]
    [InlineData("Elbing", 19.4, 54.16, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Elbing", 19.4, 54.16, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Elbing", 19.4, 54.16, 1808, "Kingdom of Prussia"), InlineData("Elbing", 19.4, 54.16, 1860, "Kingdom of Prussia")]
    [InlineData("Elbing", 19.4, 54.16, 1900, "German Empire"), InlineData("Marienburg", 19.05, 54.03, 1500, "House of Jagiellon"), InlineData("Marienburg", 19.05, 54.03, 1550, "House of Jagiellon"), InlineData("Marienburg", 19.05, 54.03, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Marienburg", 19.05, 54.03, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Marienburg", 19.05, 54.03, 1708, "Pro-Swedish Poland"), InlineData("Marienburg", 19.05, 54.03, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Marienburg", 19.05, 54.03, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Marienburg", 19.05, 54.03, 1808, "Kingdom of Prussia"), InlineData("Marienburg", 19.05, 54.03, 1860, "Kingdom of Prussia"), InlineData("Marienburg", 19.05, 54.03, 1900, "German Empire"), InlineData("Braunsberg", 19.85, 54.38, 1500, "House of Jagiellon")]
    [InlineData("Braunsberg", 19.85, 54.38, 1550, "House of Jagiellon"), InlineData("Braunsberg", 19.85, 54.38, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Braunsberg", 19.85, 54.38, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Braunsberg", 19.85, 54.38, 1708, "Pro-Swedish Poland")]
    [InlineData("Braunsberg", 19.85, 54.38, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Braunsberg", 19.85, 54.38, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Braunsberg", 19.85, 54.38, 1808, "Kingdom of Prussia"), InlineData("Braunsberg", 19.85, 54.38, 1860, "Kingdom of Prussia")]
    [InlineData("Braunsberg", 19.85, 54.38, 1900, "German Empire"), InlineData("Heilsberg", 20.58, 54.13, 1500, "House of Jagiellon"), InlineData("Heilsberg", 20.58, 54.13, 1550, "House of Jagiellon"), InlineData("Heilsberg", 20.58, 54.13, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Heilsberg", 20.58, 54.13, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Heilsberg", 20.58, 54.13, 1708, "Pro-Swedish Poland"), InlineData("Heilsberg", 20.58, 54.13, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Heilsberg", 20.58, 54.13, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Heilsberg", 20.58, 54.13, 1808, "Kingdom of Prussia"), InlineData("Heilsberg", 20.58, 54.13, 1860, "Kingdom of Prussia"), InlineData("Heilsberg", 20.58, 54.13, 1900, "German Empire"), InlineData("Allenstein", 20.48, 53.78, 1500, "House of Jagiellon")]
    [InlineData("Allenstein", 20.48, 53.78, 1550, "House of Jagiellon"), InlineData("Allenstein", 20.48, 53.78, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Allenstein", 20.48, 53.78, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Allenstein", 20.48, 53.78, 1708, "Pro-Swedish Poland")]
    [InlineData("Allenstein", 20.48, 53.78, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Allenstein", 20.48, 53.78, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Allenstein", 20.48, 53.78, 1808, "Kingdom of Prussia"), InlineData("Allenstein", 20.48, 53.78, 1860, "Kingdom of Prussia")]
    [InlineData("Allenstein", 20.48, 53.78, 1900, "German Empire"), InlineData("Danzig", 18.6, 54.35, 1500, "House of Jagiellon"), InlineData("Danzig", 18.6, 54.35, 1550, "House of Jagiellon"), InlineData("Danzig", 18.6, 54.35, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Danzig", 18.6, 54.35, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Danzig", 18.6, 54.35, 1708, "Pro-Swedish Poland"), InlineData("Danzig", 18.6, 54.35, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Danzig", 18.6, 54.35, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Danzig", 18.6, 54.35, 1808, "Free City of Danzig"), InlineData("Danzig", 18.6, 54.35, 1811, "Free City of Danzig"), InlineData("Danzig", 18.6, 54.35, 1814, "Kingdom of Prussia"), InlineData("Danzig", 18.6, 54.35, 1860, "Kingdom of Prussia")]
    [InlineData("Danzig", 18.6, 54.35, 1900, "German Empire"), InlineData("Bromberg", 18, 53.12, 1500, "House of Jagiellon"), InlineData("Bromberg", 18, 53.12, 1550, "House of Jagiellon"), InlineData("Bromberg", 18, 53.12, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Bromberg", 18, 53.12, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Bromberg", 18, 53.12, 1708, "Pro-Swedish Poland"), InlineData("Bromberg", 18, 53.12, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Bromberg", 18, 53.12, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Bromberg", 18, 53.12, 1808, "Duchy of Warsaw"), InlineData("Bromberg", 18, 53.12, 1811, "Duchy of Warsaw"), InlineData("Bromberg", 18, 53.12, 1814, "Kingdom of Prussia"), InlineData("Bromberg", 18, 53.12, 1860, "Kingdom of Prussia")]
    [InlineData("Bromberg", 18, 53.12, 1900, "German Empire"), InlineData("Culm", 18.45, 53.35, 1500, "House of Jagiellon"), InlineData("Culm", 18.45, 53.35, 1550, "House of Jagiellon"), InlineData("Culm", 18.45, 53.35, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Culm", 18.45, 53.35, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Culm", 18.45, 53.35, 1708, "Pro-Swedish Poland"), InlineData("Culm", 18.45, 53.35, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Culm", 18.45, 53.35, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Culm", 18.45, 53.35, 1808, "Duchy of Warsaw"), InlineData("Culm", 18.45, 53.35, 1811, "Duchy of Warsaw"), InlineData("Culm", 18.45, 53.35, 1814, "Kingdom of Prussia"), InlineData("Culm", 18.45, 53.35, 1860, "Kingdom of Prussia")]
    [InlineData("Culm", 18.45, 53.35, 1900, "German Empire"), InlineData("Graudenz", 18.77, 53.48, 1500, "House of Jagiellon"), InlineData("Graudenz", 18.77, 53.48, 1550, "House of Jagiellon"), InlineData("Graudenz", 18.77, 53.48, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Graudenz", 18.77, 53.48, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Graudenz", 18.77, 53.48, 1708, "Pro-Swedish Poland"), InlineData("Graudenz", 18.77, 53.48, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Graudenz", 18.77, 53.48, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Graudenz", 18.77, 53.48, 1808, "Kingdom of Prussia"), InlineData("Graudenz", 18.77, 53.48, 1860, "Kingdom of Prussia"), InlineData("Graudenz", 18.77, 53.48, 1900, "German Empire"), InlineData("Thorn", 18.6, 53.01, 1500, "House of Jagiellon")]
    [InlineData("Thorn", 18.6, 53.01, 1550, "House of Jagiellon"), InlineData("Thorn", 18.6, 53.01, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Thorn", 18.6, 53.01, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Thorn", 18.6, 53.01, 1708, "Pro-Swedish Poland")]
    [InlineData("Thorn", 18.6, 53.01, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Thorn", 18.6, 53.01, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Thorn", 18.6, 53.01, 1808, "Duchy of Warsaw"), InlineData("Thorn", 18.6, 53.01, 1811, "Duchy of Warsaw")]
    [InlineData("Thorn", 18.6, 53.01, 1814, "Russian Empire"), InlineData("Thorn", 18.6, 53.01, 1830, "Kingdom of Prussia"), InlineData("Thorn", 18.6, 53.01, 1860, "Kingdom of Prussia"), InlineData("Thorn", 18.6, 53.01, 1900, "German Empire")]
    [InlineData("Posen", 16.93, 52.41, 1500, "House of Jagiellon"), InlineData("Posen", 16.93, 52.41, 1550, "House of Jagiellon"), InlineData("Posen", 16.93, 52.41, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Posen", 16.93, 52.41, 1690, "Polish-Lithuanian Commonwealth")]
    [InlineData("Posen", 16.93, 52.41, 1708, "Pro-Swedish Poland"), InlineData("Posen", 16.93, 52.41, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Posen", 16.93, 52.41, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Posen", 16.93, 52.41, 1808, "Duchy of Warsaw")]
    [InlineData("Posen", 16.93, 52.41, 1811, "Duchy of Warsaw"), InlineData("Posen", 16.93, 52.41, 1814, "Russian Empire"), InlineData("Posen", 16.93, 52.41, 1830, "Kingdom of Prussia"), InlineData("Posen", 16.93, 52.41, 1860, "Kingdom of Prussia")]
    [InlineData("Posen", 16.93, 52.41, 1900, "German Empire"), InlineData("Warsaw", 21, 52.23, 1500, "House of Jagiellon"), InlineData("Warsaw", 21, 52.23, 1550, "House of Jagiellon"), InlineData("Warsaw", 21, 52.23, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Warsaw", 21, 52.23, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Warsaw", 21, 52.23, 1708, "Pro-Swedish Poland"), InlineData("Warsaw", 21, 52.23, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Warsaw", 21, 52.23, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Warsaw", 21, 52.23, 1808, "Duchy of Warsaw"), InlineData("Warsaw", 21, 52.23, 1811, "Duchy of Warsaw"), InlineData("Warsaw", 21, 52.23, 1814, "Russian Empire"), InlineData("Warsaw", 21, 52.23, 1830, "Congress Poland")]
    [InlineData("Warsaw", 21, 52.23, 1860, "Congress Poland"), InlineData("Warsaw", 21, 52.23, 1900, "Russian Empire"), InlineData("Suwalki", 22.93, 54.1, 1500, "House of Jagiellon"), InlineData("Suwalki", 22.93, 54.1, 1550, "House of Jagiellon")]
    [InlineData("Suwalki", 22.93, 54.1, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Suwalki", 22.93, 54.1, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Suwalki", 22.93, 54.1, 1708, "Pro-Swedish Poland"), InlineData("Suwalki", 22.93, 54.1, 1750, "Polish-Lithuanian Commonwealth")]
    [InlineData("Suwalki", 22.93, 54.1, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Suwalki", 22.93, 54.1, 1808, "Duchy of Warsaw"), InlineData("Suwalki", 22.93, 54.1, 1811, "Duchy of Warsaw"), InlineData("Suwalki", 22.93, 54.1, 1814, "Russian Empire")]
    [InlineData("Suwalki", 22.93, 54.1, 1830, "Congress Poland"), InlineData("Suwalki", 22.93, 54.1, 1860, "Congress Poland"), InlineData("Suwalki", 22.93, 54.1, 1900, "Russian Empire"), InlineData("Bialystok", 23.16, 53.13, 1500, "House of Jagiellon")]
    [InlineData("Bialystok", 23.16, 53.13, 1550, "House of Jagiellon"), InlineData("Bialystok", 23.16, 53.13, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Bialystok", 23.16, 53.13, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Bialystok", 23.16, 53.13, 1708, "Pro-Swedish Poland")]
    [InlineData("Bialystok", 23.16, 53.13, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Bialystok", 23.16, 53.13, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Bialystok", 23.16, 53.13, 1808, "Russian Empire"), InlineData("Bialystok", 23.16, 53.13, 1900, "Russian Empire")]
    [InlineData("Lublin", 22.57, 51.25, 1500, "House of Jagiellon"), InlineData("Lublin", 22.57, 51.25, 1550, "House of Jagiellon"), InlineData("Lublin", 22.57, 51.25, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Lublin", 22.57, 51.25, 1690, "Polish-Lithuanian Commonwealth")]
    [InlineData("Lublin", 22.57, 51.25, 1708, "Pro-Swedish Poland"), InlineData("Lublin", 22.57, 51.25, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Lublin", 22.57, 51.25, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Lublin", 22.57, 51.25, 1808, "Austrian Empire")]
    [InlineData("Lublin", 22.57, 51.25, 1811, "Duchy of Warsaw"), InlineData("Lublin", 22.57, 51.25, 1814, "Russian Empire"), InlineData("Lublin", 22.57, 51.25, 1830, "Congress Poland"), InlineData("Lublin", 22.57, 51.25, 1860, "Congress Poland")]
    [InlineData("Lublin", 22.57, 51.25, 1900, "Russian Empire"), InlineData("Zamosc", 23.25, 50.72, 1500, "House of Jagiellon"), InlineData("Zamosc", 23.25, 50.72, 1550, "House of Jagiellon"), InlineData("Zamosc", 23.25, 50.72, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Zamosc", 23.25, 50.72, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Zamosc", 23.25, 50.72, 1808, "Austrian Empire"), InlineData("Zamosc", 23.25, 50.72, 1811, "Duchy of Warsaw"), InlineData("Zamosc", 23.25, 50.72, 1814, "Russian Empire")]
    [InlineData("Zamosc", 23.25, 50.72, 1830, "Congress Poland"), InlineData("Zamosc", 23.25, 50.72, 1860, "Congress Poland"), InlineData("Zamosc", 23.25, 50.72, 1900, "Russian Empire"), InlineData("Tomaszow", 23.4, 50.45, 1500, "House of Jagiellon")]
    [InlineData("Tomaszow", 23.4, 50.45, 1550, "House of Jagiellon"), InlineData("Tomaszow", 23.4, 50.45, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Tomaszow", 23.4, 50.45, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Tomaszow", 23.4, 50.45, 1808, "Austrian Empire")]
    [InlineData("Tomaszow", 23.4, 50.45, 1811, "Duchy of Warsaw"), InlineData("Tomaszow", 23.4, 50.45, 1814, "Russian Empire"), InlineData("Tomaszow", 23.4, 50.45, 1830, "Congress Poland"), InlineData("Tomaszow", 23.4, 50.45, 1860, "Congress Poland")]
    [InlineData("Tomaszow", 23.4, 50.45, 1900, "Russian Empire"), InlineData("Sandomierz", 21.75, 50.68, 1500, "House of Jagiellon"), InlineData("Sandomierz", 21.75, 50.68, 1550, "House of Jagiellon"), InlineData("Sandomierz", 21.75, 50.68, 1640, "Polish-Lithuanian Commonwealth")]
    [InlineData("Sandomierz", 21.75, 50.68, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Sandomierz", 21.75, 50.68, 1708, "Pro-Swedish Poland"), InlineData("Sandomierz", 21.75, 50.68, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Sandomierz", 21.75, 50.68, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Sandomierz", 21.75, 50.68, 1808, "Austrian Empire"), InlineData("Sandomierz", 21.75, 50.68, 1811, "Duchy of Warsaw"), InlineData("Sandomierz", 21.75, 50.68, 1814, "Russian Empire"), InlineData("Sandomierz", 21.75, 50.68, 1830, "Congress Poland")]
    [InlineData("Sandomierz", 21.75, 50.68, 1860, "Congress Poland"), InlineData("Sandomierz", 21.75, 50.68, 1900, "Russian Empire"), InlineData("Kielce", 20.62, 50.87, 1500, "House of Jagiellon"), InlineData("Kielce", 20.62, 50.87, 1550, "House of Jagiellon")]
    [InlineData("Kielce", 20.62, 50.87, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Kielce", 20.62, 50.87, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Kielce", 20.62, 50.87, 1708, "Pro-Swedish Poland"), InlineData("Kielce", 20.62, 50.87, 1750, "Polish-Lithuanian Commonwealth")]
    [InlineData("Kielce", 20.62, 50.87, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Kielce", 20.62, 50.87, 1808, "Austrian Empire"), InlineData("Kielce", 20.62, 50.87, 1811, "Duchy of Warsaw"), InlineData("Kielce", 20.62, 50.87, 1814, "Russian Empire")]
    [InlineData("Kielce", 20.62, 50.87, 1830, "Congress Poland"), InlineData("Kielce", 20.62, 50.87, 1860, "Congress Poland"), InlineData("Kielce", 20.62, 50.87, 1900, "Russian Empire"), InlineData("Krakow", 19.94, 50.06, 1500, "House of Jagiellon")]
    [InlineData("Krakow", 19.94, 50.06, 1550, "House of Jagiellon"), InlineData("Krakow", 19.94, 50.06, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Krakow", 19.94, 50.06, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Krakow", 19.94, 50.06, 1708, "Pro-Swedish Poland")]
    [InlineData("Krakow", 19.94, 50.06, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Krakow", 19.94, 50.06, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Krakow", 19.94, 50.06, 1808, "Austrian Empire"), InlineData("Krakow", 19.94, 50.06, 1811, "Duchy of Warsaw")]
    [InlineData("Krakow", 19.94, 50.06, 1814, "Russian Empire"), InlineData("Krakow", 19.94, 50.06, 1830, "Free City of Krakow"), InlineData("Krakow", 19.94, 50.06, 1860, "Austrian Empire"), InlineData("Krakow", 19.94, 50.06, 1900, "Austria-Hungary")]
    [InlineData("Lemberg", 24.03, 49.84, 1500, "House of Jagiellon"), InlineData("Lemberg", 24.03, 49.84, 1550, "House of Jagiellon"), InlineData("Lemberg", 24.03, 49.84, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Lemberg", 24.03, 49.84, 1762, "Polish-Lithuanian Commonwealth")]
    [InlineData("Lemberg", 24.03, 49.84, 1808, "Austrian Empire"), InlineData("Lemberg", 24.03, 49.84, 1860, "Austrian Empire"), InlineData("Lemberg", 24.03, 49.84, 1900, "Austria-Hungary"), InlineData("Tarnow", 20.99, 50.01, 1500, "House of Jagiellon")]
    [InlineData("Tarnow", 20.99, 50.01, 1550, "House of Jagiellon"), InlineData("Tarnow", 20.99, 50.01, 1640, "Polish-Lithuanian Commonwealth"), InlineData("Tarnow", 20.99, 50.01, 1690, "Polish-Lithuanian Commonwealth"), InlineData("Tarnow", 20.99, 50.01, 1708, "Pro-Swedish Poland")]
    [InlineData("Tarnow", 20.99, 50.01, 1750, "Polish-Lithuanian Commonwealth"), InlineData("Tarnow", 20.99, 50.01, 1762, "Polish-Lithuanian Commonwealth"), InlineData("Tarnow", 20.99, 50.01, 1808, "Austrian Empire"), InlineData("Tarnow", 20.99, 50.01, 1860, "Austrian Empire")]
    [InlineData("Tarnow", 20.99, 50.01, 1900, "Austria-Hungary"), InlineData("Breslau", 17.03, 51.11, 1500, "Kingdom of Bohemia"), InlineData("Breslau", 17.03, 51.11, 1708, "Kingdom of Bohemia"), InlineData("Breslau", 17.03, 51.11, 1750, "Kingdom of Prussia")]
    [InlineData("Breslau", 17.03, 51.11, 1860, "Kingdom of Prussia"), InlineData("Breslau", 17.03, 51.11, 1900, "German Empire"), InlineData("Kattowitz", 19.02, 50.26, 1500, "Kingdom of Bohemia"), InlineData("Kattowitz", 19.02, 50.26, 1708, "Kingdom of Bohemia")]
    [InlineData("Kattowitz", 19.02, 50.26, 1750, "Kingdom of Prussia"), InlineData("Kattowitz", 19.02, 50.26, 1860, "Kingdom of Prussia"), InlineData("Kattowitz", 19.02, 50.26, 1900, "German Empire"), InlineData("Landau", 8.12, 49.2, 1814, "Kingdom of Bavaria")]
    [InlineData("Landau", 8.12, 49.2, 1815, "Kingdom of Bavaria"), InlineData("Landau", 8.12, 49.2, 1850, "Kingdom of Bavaria"), InlineData("Landau", 8.12, 49.2, 1870, "Kingdom of Bavaria"), InlineData("Bergzabern", 8.0, 49.1, 1814, "Kingdom of Bavaria")]
    [InlineData("Bergzabern", 8.0, 49.1, 1815, "Kingdom of Bavaria"), InlineData("Bergzabern", 8.0, 49.1, 1850, "Kingdom of Bavaria"), InlineData("Bergzabern", 8.0, 49.1, 1870, "Kingdom of Bavaria"), InlineData("Kandel", 8.2, 49.08, 1814, "Kingdom of Bavaria")]
    [InlineData("Kandel", 8.2, 49.08, 1815, "Kingdom of Bavaria"), InlineData("Kandel", 8.2, 49.08, 1850, "Kingdom of Bavaria"), InlineData("Kandel", 8.2, 49.08, 1870, "Kingdom of Bavaria")]
    // India from 1765 to 1946, traced from the maps in the Imperial Gazetteer of India
    [InlineData("Delhi", 77.2, 28.6, 1766, "Mughal Empire"), InlineData("Delhi", 77.2, 28.6, 1802, "Mughal Empire"), InlineData("Delhi", 77.2, 28.6, 1805, "British East India Company"), InlineData("Delhi", 77.2, 28.6, 1857, "British East India Company")]
    [InlineData("Delhi", 77.2, 28.6, 1870, "British Raj"), InlineData("Delhi", 77.2, 28.6, 1930, "British Raj"), InlineData("Agra", 78, 27.2, 1766, "Mughal Empire"), InlineData("Agra", 78, 27.2, 1802, "Mughal Empire")]
    [InlineData("Agra", 78, 27.2, 1805, "British East India Company"), InlineData("Agra", 78, 27.2, 1857, "British East India Company"), InlineData("Agra", 78, 27.2, 1870, "British Raj"), InlineData("Agra", 78, 27.2, 1930, "British Raj")]
    [InlineData("Lucknow", 80.95, 26.85, 1766, "Nawab of Awadh"), InlineData("Lucknow", 80.95, 26.85, 1850, "Nawab of Awadh"), InlineData("Lucknow", 80.95, 26.85, 1857, "British East India Company"), InlineData("Lucknow", 80.95, 26.85, 1870, "British Raj")]
    [InlineData("Lucknow", 80.95, 26.85, 1930, "British Raj"), InlineData("Patna", 85.1, 25.6, 1766, "British East India Company"), InlineData("Patna", 85.1, 25.6, 1857, "British East India Company"), InlineData("Patna", 85.1, 25.6, 1870, "British Raj")]
    [InlineData("Patna", 85.1, 25.6, 1930, "British Raj"), InlineData("Calcutta", 88.4, 22.65, 1766, "British East India Company"), InlineData("Calcutta", 88.4, 22.65, 1857, "British East India Company"), InlineData("Calcutta", 88.4, 22.65, 1870, "British Raj")]
    [InlineData("Calcutta", 88.4, 22.65, 1930, "British Raj"), InlineData("Dacca", 90.4, 23.8, 1766, "British East India Company"), InlineData("Dacca", 90.4, 23.8, 1857, "British East India Company"), InlineData("Dacca", 90.4, 23.8, 1870, "British Raj")]
    [InlineData("Dacca", 90.4, 23.8, 1930, "British Raj"), InlineData("Gauhati", 91.7, 26.1, 1766, "Ahom Kingdom"), InlineData("Gauhati", 91.7, 26.1, 1820, "Ahom Kingdom"), InlineData("Gauhati", 91.7, 26.1, 1837, "British East India Company")]
    [InlineData("Gauhati", 91.7, 26.1, 1857, "British East India Company"), InlineData("Gauhati", 91.7, 26.1, 1870, "British Raj"), InlineData("Gauhati", 91.7, 26.1, 1930, "British Raj"), InlineData("Agartala", 91.3, 23.8, 1766, "Tippera State")]
    [InlineData("Agartala", 91.3, 23.8, 1930, "Tippera State"), InlineData("Imphal", 93.9, 24.8, 1766, "Manipur"), InlineData("Imphal", 93.9, 24.8, 1816, "Manipur"), InlineData("Imphal", 93.9, 24.8, 1820, "Burma")]
    [InlineData("Imphal", 93.9, 24.8, 1837, "Manipur"), InlineData("Imphal", 93.9, 24.8, 1930, "Manipur"), InlineData("Srinagar", 74.8, 34.1, 1766, "Durrani Empire"), InlineData("Srinagar", 74.8, 34.1, 1816, "Durrani Empire")]
    [InlineData("Srinagar", 74.8, 34.1, 1820, "Sikh Empire"), InlineData("Srinagar", 74.8, 34.1, 1837, "Sikh Empire"), InlineData("Srinagar", 74.8, 34.1, 1847, "Kashmir and Jammu"), InlineData("Srinagar", 74.8, 34.1, 1930, "Kashmir and Jammu")]
    [InlineData("Leh", 77.6, 34.2, 1766, "Durrani Empire"), InlineData("Leh", 77.6, 34.2, 1816, "Durrani Empire"), InlineData("Leh", 77.6, 34.2, 1820, "Sikh Empire"), InlineData("Leh", 77.6, 34.2, 1837, "Sikh Empire")]
    [InlineData("Leh", 77.6, 34.2, 1847, "Kashmir and Jammu"), InlineData("Leh", 77.6, 34.2, 1930, "Kashmir and Jammu"), InlineData("Gilgit", 74.3, 35.9, 1766, "Durrani Empire"), InlineData("Gilgit", 74.3, 35.9, 1816, "Durrani Empire")]
    [InlineData("Gilgit", 74.3, 35.9, 1820, "Sikh Empire"), InlineData("Gilgit", 74.3, 35.9, 1837, "Sikh Empire"), InlineData("Gilgit", 74.3, 35.9, 1847, "Kashmir and Jammu"), InlineData("Gilgit", 74.3, 35.9, 1930, "Kashmir and Jammu")]
    [InlineData("Peshawar", 71.6, 34, 1766, "Durrani Empire"), InlineData("Peshawar", 71.6, 34, 1816, "Durrani Empire"), InlineData("Peshawar", 71.6, 34, 1820, "Sikh Empire"), InlineData("Peshawar", 71.6, 34, 1847, "Sikh Empire")]
    [InlineData("Peshawar", 71.6, 34, 1850, "British East India Company"), InlineData("Peshawar", 71.6, 34, 1857, "British East India Company"), InlineData("Peshawar", 71.6, 34, 1870, "British Raj"), InlineData("Peshawar", 71.6, 34, 1930, "British Raj")]
    [InlineData("Lahore", 74.3, 31.6, 1766, "Sikh Confederacy"), InlineData("Lahore", 74.3, 31.6, 1785, "Sikh Confederacy"), InlineData("Lahore", 74.3, 31.6, 1802, "Sikh Empire"), InlineData("Lahore", 74.3, 31.6, 1847, "Sikh Empire")]
    [InlineData("Lahore", 74.3, 31.6, 1850, "British East India Company"), InlineData("Lahore", 74.3, 31.6, 1857, "British East India Company"), InlineData("Lahore", 74.3, 31.6, 1870, "British Raj"), InlineData("Lahore", 74.3, 31.6, 1930, "British Raj")]
    [InlineData("Multan", 71.5, 30.2, 1766, "Durrani Empire"), InlineData("Multan", 71.5, 30.2, 1816, "Durrani Empire"), InlineData("Multan", 71.5, 30.2, 1820, "Sikh Empire"), InlineData("Multan", 71.5, 30.2, 1847, "Sikh Empire")]
    [InlineData("Multan", 71.5, 30.2, 1850, "British East India Company"), InlineData("Multan", 71.5, 30.2, 1857, "British East India Company"), InlineData("Multan", 71.5, 30.2, 1870, "British Raj"), InlineData("Multan", 71.5, 30.2, 1930, "British Raj")]
    [InlineData("Patiala", 76.4, 30.3, 1766, "Mughal Empire"), InlineData("Patiala", 76.4, 30.3, 1785, "Sikh Confederacy"), InlineData("Patiala", 76.4, 30.3, 1802, "Cis-Sutlej States"), InlineData("Patiala", 76.4, 30.3, 1847, "Cis-Sutlej States")]
    [InlineData("Patiala", 76.4, 30.3, 1850, "Punjab States"), InlineData("Patiala", 76.4, 30.3, 1930, "Punjab States"), InlineData("Simla", 77.2, 31.1, 1766, "Mughal Empire"), InlineData("Simla", 77.2, 31.1, 1785, "Sikh Confederacy")]
    [InlineData("Simla", 77.2, 31.1, 1802, "Sikh Empire"), InlineData("Simla", 77.2, 31.1, 1805, "Sikh Empire"), InlineData("Simla", 77.2, 31.1, 1816, "Simla Hill States"), InlineData("Simla", 77.2, 31.1, 1930, "Simla Hill States")]
    [InlineData("Almora", 79.7, 29.6, 1766, "Kingdom of Kumaon"), InlineData("Almora", 79.7, 29.6, 1785, "Kingdom of Kumaon"), InlineData("Almora", 79.7, 29.6, 1802, "Kingdom of Nepal"), InlineData("Almora", 79.7, 29.6, 1805, "Kingdom of Nepal")]
    [InlineData("Almora", 79.7, 29.6, 1816, "British East India Company"), InlineData("Almora", 79.7, 29.6, 1857, "British East India Company"), InlineData("Almora", 79.7, 29.6, 1870, "British Raj"), InlineData("Almora", 79.7, 29.6, 1930, "British Raj")]
    [InlineData("Bahawalpur", 71.7, 29.4, 1766, "Bahawalpur"), InlineData("Bahawalpur", 71.7, 29.4, 1930, "Bahawalpur"), InlineData("Hyderabad in Sindh", 68.4, 25.4, 1766, "Durrani Empire"), InlineData("Hyderabad in Sindh", 68.4, 25.4, 1785, "Talpur Dynasty")]
    [InlineData("Hyderabad in Sindh", 68.4, 25.4, 1837, "Talpur Dynasty"), InlineData("Hyderabad in Sindh", 68.4, 25.4, 1847, "British East India Company"), InlineData("Hyderabad in Sindh", 68.4, 25.4, 1857, "British East India Company"), InlineData("Hyderabad in Sindh", 68.4, 25.4, 1870, "British Raj")]
    [InlineData("Hyderabad in Sindh", 68.4, 25.4, 1930, "British Raj"), InlineData("Karachi", 67.1, 25, 1766, "Durrani Empire"), InlineData("Karachi", 67.1, 25, 1785, "Talpur Dynasty"), InlineData("Karachi", 67.1, 25, 1837, "Talpur Dynasty")]
    [InlineData("Karachi", 67.1, 25, 1847, "British East India Company"), InlineData("Karachi", 67.1, 25, 1857, "British East India Company"), InlineData("Karachi", 67.1, 25, 1870, "British Raj"), InlineData("Karachi", 67.1, 25, 1930, "British Raj")]
    [InlineData("Kalat", 66.6, 29, 1766, "Durrani Empire"), InlineData("Kalat", 66.6, 29, 1816, "Durrani Empire"), InlineData("Kalat", 66.6, 29, 1820, "Khanate of Kalat"), InlineData("Kalat", 66.6, 29, 1930, "Khanate of Kalat")]
    [InlineData("Quetta", 67, 30.2, 1766, "Durrani Empire"), InlineData("Quetta", 67, 30.2, 1820, "Durrani Empire"), InlineData("Quetta", 67, 30.2, 1837, "Emirate of Afghanistan"), InlineData("Quetta", 67, 30.2, 1870, "Emirate of Afghanistan")]
    [InlineData("Quetta", 67, 30.2, 1890, "British Raj"), InlineData("Quetta", 67, 30.2, 1930, "British Raj"), InlineData("Bhuj", 69.7, 23.2, 1766, "Cutch State"), InlineData("Bhuj", 69.7, 23.2, 1930, "Cutch State")]
    [InlineData("Rajkot", 70.8, 22.3, 1766, "Maratha Empire"), InlineData("Rajkot", 70.8, 22.3, 1816, "Maratha Empire"), InlineData("Rajkot", 70.8, 22.3, 1820, "Kathiawar"), InlineData("Rajkot", 70.8, 22.3, 1930, "Kathiawar")]
    [InlineData("Ahmedabad", 72.6, 23, 1766, "Maratha Empire"), InlineData("Ahmedabad", 72.6, 23, 1816, "Maratha Empire"), InlineData("Ahmedabad", 72.6, 23, 1820, "British East India Company"), InlineData("Ahmedabad", 72.6, 23, 1857, "British East India Company")]
    [InlineData("Ahmedabad", 72.6, 23, 1870, "British Raj"), InlineData("Ahmedabad", 72.6, 23, 1930, "British Raj"), InlineData("Baroda", 73.2, 22.3, 1766, "Maratha Empire"), InlineData("Baroda", 73.2, 22.3, 1816, "Maratha Empire")]
    [InlineData("Baroda", 73.2, 22.3, 1820, "Baroda and Gujarat States"), InlineData("Baroda", 73.2, 22.3, 1930, "Baroda and Gujarat States"), InlineData("Jodhpur", 73, 26.3, 1766, "Rajput States"), InlineData("Jodhpur", 73, 26.3, 1820, "Rajput States")]
    [InlineData("Jodhpur", 73, 26.3, 1837, "Rajputana Agency"), InlineData("Jodhpur", 73, 26.3, 1930, "Rajputana Agency"), InlineData("Jaipur", 75.8, 26.9, 1766, "Rajput States"), InlineData("Jaipur", 75.8, 26.9, 1820, "Rajput States")]
    [InlineData("Jaipur", 75.8, 26.9, 1837, "Rajputana Agency"), InlineData("Jaipur", 75.8, 26.9, 1930, "Rajputana Agency"), InlineData("Udaipur", 73.7, 24.6, 1766, "Rajput States"), InlineData("Udaipur", 73.7, 24.6, 1820, "Rajput States")]
    [InlineData("Udaipur", 73.7, 24.6, 1837, "Rajputana Agency"), InlineData("Udaipur", 73.7, 24.6, 1930, "Rajputana Agency"), InlineData("Jaisalmer", 70.9, 26.9, 1766, "Rajput States"), InlineData("Jaisalmer", 70.9, 26.9, 1820, "Rajput States")]
    [InlineData("Jaisalmer", 70.9, 26.9, 1837, "Rajputana Agency"), InlineData("Jaisalmer", 70.9, 26.9, 1930, "Rajputana Agency"), InlineData("Bikaner", 73.3, 28, 1766, "Rajput States"), InlineData("Bikaner", 73.3, 28, 1820, "Rajput States")]
    [InlineData("Bikaner", 73.3, 28, 1837, "Rajputana Agency"), InlineData("Bikaner", 73.3, 28, 1930, "Rajputana Agency"), InlineData("Ajmer", 74.6, 26.5, 1766, "Rajput States"), InlineData("Ajmer", 74.6, 26.5, 1816, "Rajput States")]
    [InlineData("Ajmer", 74.6, 26.5, 1820, "British East India Company"), InlineData("Ajmer", 74.6, 26.5, 1857, "British East India Company"), InlineData("Ajmer", 74.6, 26.5, 1870, "British Raj"), InlineData("Ajmer", 74.6, 26.5, 1930, "British Raj")]
    [InlineData("Gwalior", 78.2, 26.2, 1766, "Maratha Empire"), InlineData("Gwalior", 78.2, 26.2, 1816, "Maratha Empire"), InlineData("Gwalior", 78.2, 26.2, 1820, "Gwalior State"), InlineData("Gwalior", 78.2, 26.2, 1870, "Gwalior State")]
    [InlineData("Gwalior", 78.2, 26.2, 1890, "Central India Agency"), InlineData("Gwalior", 78.2, 26.2, 1930, "Central India Agency"), InlineData("Indore", 75.9, 22.7, 1766, "Maratha Empire"), InlineData("Indore", 75.9, 22.7, 1816, "Maratha Empire")]
    [InlineData("Indore", 75.9, 22.7, 1820, "Indore State"), InlineData("Indore", 75.9, 22.7, 1870, "Indore State"), InlineData("Indore", 75.9, 22.7, 1890, "Central India Agency"), InlineData("Indore", 75.9, 22.7, 1930, "Central India Agency")]
    [InlineData("Bhopal", 77.4, 23.3, 1766, "Bhopal State"), InlineData("Bhopal", 77.4, 23.3, 1870, "Bhopal State"), InlineData("Bhopal", 77.4, 23.3, 1890, "Central India Agency"), InlineData("Bhopal", 77.4, 23.3, 1930, "Central India Agency")]
    [InlineData("Rewa", 81.3, 24.5, 1766, "Maratha Empire"), InlineData("Rewa", 81.3, 24.5, 1816, "Maratha Empire"), InlineData("Rewa", 81.3, 24.5, 1820, "Bundelkhand and Rewa"), InlineData("Rewa", 81.3, 24.5, 1870, "Bundelkhand and Rewa")]
    [InlineData("Rewa", 81.3, 24.5, 1890, "Central India Agency"), InlineData("Rewa", 81.3, 24.5, 1930, "Central India Agency"), InlineData("Jubbulpore", 79.9, 23.2, 1766, "Maratha Empire"), InlineData("Jubbulpore", 79.9, 23.2, 1816, "Maratha Empire")]
    [InlineData("Jubbulpore", 79.9, 23.2, 1820, "British East India Company"), InlineData("Jubbulpore", 79.9, 23.2, 1857, "British East India Company"), InlineData("Jubbulpore", 79.9, 23.2, 1870, "British Raj"), InlineData("Jubbulpore", 79.9, 23.2, 1930, "British Raj")]
    [InlineData("Nagpur", 79.1, 21.1, 1766, "Maratha Empire"), InlineData("Nagpur", 79.1, 21.1, 1816, "Maratha Empire"), InlineData("Nagpur", 79.1, 21.1, 1820, "Nagpur Kingdom"), InlineData("Nagpur", 79.1, 21.1, 1850, "Nagpur Kingdom")]
    [InlineData("Nagpur", 79.1, 21.1, 1857, "British East India Company"), InlineData("Nagpur", 79.1, 21.1, 1870, "British Raj"), InlineData("Nagpur", 79.1, 21.1, 1930, "British Raj"), InlineData("Raipur", 81.6, 21.25, 1766, "Maratha Empire")]
    [InlineData("Raipur", 81.6, 21.25, 1816, "Maratha Empire"), InlineData("Raipur", 81.6, 21.25, 1820, "Nagpur Kingdom"), InlineData("Raipur", 81.6, 21.25, 1850, "Nagpur Kingdom"), InlineData("Raipur", 81.6, 21.25, 1857, "British East India Company")]
    [InlineData("Raipur", 81.6, 21.25, 1870, "British Raj"), InlineData("Raipur", 81.6, 21.25, 1930, "British Raj"), InlineData("Jagdalpur", 82, 19.1, 1766, "Maratha Empire"), InlineData("Jagdalpur", 82, 19.1, 1816, "Maratha Empire")]
    [InlineData("Jagdalpur", 82, 19.1, 1820, "Nagpur Kingdom"), InlineData("Jagdalpur", 82, 19.1, 1850, "Nagpur Kingdom"), InlineData("Jagdalpur", 82, 19.1, 1857, "Eastern States"), InlineData("Jagdalpur", 82, 19.1, 1930, "Eastern States")]
    [InlineData("Cuttack", 85.9, 20.5, 1766, "Maratha Empire"), InlineData("Cuttack", 85.9, 20.5, 1802, "Maratha Empire"), InlineData("Cuttack", 85.9, 20.5, 1805, "British East India Company"), InlineData("Cuttack", 85.9, 20.5, 1857, "British East India Company")]
    [InlineData("Cuttack", 85.9, 20.5, 1870, "British Raj"), InlineData("Cuttack", 85.9, 20.5, 1930, "British Raj"), InlineData("Vizag", 83.2, 17.75, 1766, "British East India Company"), InlineData("Vizag", 83.2, 17.75, 1857, "British East India Company")]
    [InlineData("Vizag", 83.2, 17.75, 1870, "British Raj"), InlineData("Vizag", 83.2, 17.75, 1930, "British Raj"), InlineData("Hyderabad", 78.5, 17.4, 1766, "Hyderabad State"), InlineData("Hyderabad", 78.5, 17.4, 1930, "Hyderabad State")]
    [InlineData("Aurangabad", 75.3, 19.9, 1766, "Hyderabad State"), InlineData("Aurangabad", 75.3, 19.9, 1930, "Hyderabad State"), InlineData("Akola", 77, 20.7, 1766, "Maratha Empire"), InlineData("Akola", 77, 20.7, 1802, "Maratha Empire")]
    [InlineData("Akola", 77, 20.7, 1805, "Hyderabad State"), InlineData("Akola", 77, 20.7, 1870, "Hyderabad State"), InlineData("Akola", 77, 20.7, 1890, "British Raj"), InlineData("Akola", 77, 20.7, 1930, "British Raj")]
    [InlineData("Bombay", 72.95, 19.15, 1766, "Maratha Empire"), InlineData("Bombay", 72.95, 19.15, 1785, "British East India Company"), InlineData("Bombay", 72.95, 19.15, 1857, "British East India Company"), InlineData("Bombay", 72.95, 19.15, 1870, "British Raj")]
    [InlineData("Bombay", 72.95, 19.15, 1930, "British Raj"), InlineData("Poona", 73.9, 18.5, 1766, "Maratha Empire"), InlineData("Poona", 73.9, 18.5, 1816, "Maratha Empire"), InlineData("Poona", 73.9, 18.5, 1820, "British East India Company")]
    [InlineData("Poona", 73.9, 18.5, 1857, "British East India Company"), InlineData("Poona", 73.9, 18.5, 1870, "British Raj"), InlineData("Poona", 73.9, 18.5, 1930, "British Raj"), InlineData("Satara", 74, 17.7, 1766, "Maratha Empire")]
    [InlineData("Satara", 74, 17.7, 1816, "Maratha Empire"), InlineData("Satara", 74, 17.7, 1820, "Satara State"), InlineData("Satara", 74, 17.7, 1847, "Satara State"), InlineData("Satara", 74, 17.7, 1850, "British East India Company")]
    [InlineData("Satara", 74, 17.7, 1857, "British East India Company"), InlineData("Satara", 74, 17.7, 1870, "British Raj"), InlineData("Satara", 74, 17.7, 1930, "British Raj"), InlineData("Kolhapur", 74.2, 16.7, 1766, "Maratha Empire")]
    [InlineData("Kolhapur", 74.2, 16.7, 1816, "Maratha Empire"), InlineData("Kolhapur", 74.2, 16.7, 1820, "Satara State"), InlineData("Kolhapur", 74.2, 16.7, 1847, "Satara State"), InlineData("Kolhapur", 74.2, 16.7, 1850, "Deccan States")]
    [InlineData("Kolhapur", 74.2, 16.7, 1930, "Deccan States"), InlineData("Dharwar", 75, 15.5, 1766, "Maratha Empire"), InlineData("Dharwar", 75, 15.5, 1816, "Maratha Empire"), InlineData("Dharwar", 75, 15.5, 1820, "British East India Company")]
    [InlineData("Dharwar", 75, 15.5, 1857, "British East India Company"), InlineData("Dharwar", 75, 15.5, 1870, "British Raj"), InlineData("Dharwar", 75, 15.5, 1930, "British Raj"), InlineData("Bellary", 76.9, 15.1, 1766, "Kingdom of Mysore")]
    [InlineData("Bellary", 76.9, 15.1, 1785, "Kingdom of Mysore"), InlineData("Bellary", 76.9, 15.1, 1802, "British East India Company"), InlineData("Bellary", 76.9, 15.1, 1857, "British East India Company"), InlineData("Bellary", 76.9, 15.1, 1870, "British Raj")]
    [InlineData("Bellary", 76.9, 15.1, 1930, "British Raj"), InlineData("Mysore", 76.6, 12.3, 1766, "Kingdom of Mysore"), InlineData("Mysore", 76.6, 12.3, 1930, "Kingdom of Mysore"), InlineData("Bangalore", 77.6, 13, 1766, "Kingdom of Mysore")]
    [InlineData("Bangalore", 77.6, 13, 1930, "Kingdom of Mysore"), InlineData("Mangalore", 74.95, 12.9, 1766, "Kingdom of Mysore"), InlineData("Mangalore", 74.95, 12.9, 1785, "Kingdom of Mysore"), InlineData("Mangalore", 74.95, 12.9, 1802, "British East India Company")]
    [InlineData("Mangalore", 74.95, 12.9, 1857, "British East India Company"), InlineData("Mangalore", 74.95, 12.9, 1870, "British Raj"), InlineData("Mangalore", 74.95, 12.9, 1930, "British Raj"), InlineData("Calicut", 75.85, 11.25, 1785, "Kingdom of Mysore")]
    [InlineData("Calicut", 75.85, 11.25, 1802, "British East India Company"), InlineData("Calicut", 75.85, 11.25, 1857, "British East India Company"), InlineData("Calicut", 75.85, 11.25, 1870, "British Raj"), InlineData("Calicut", 75.85, 11.25, 1930, "British Raj")]
    [InlineData("Trichur", 76.2, 10.5, 1766, "Kingdom of Cochin"), InlineData("Trichur", 76.2, 10.5, 1930, "Kingdom of Cochin"), InlineData("Trivandrum", 76.95, 8.55, 1766, "Travancore"), InlineData("Trivandrum", 76.95, 8.55, 1930, "Travancore")]
    [InlineData("Madura", 78.1, 9.9, 1766, "Carnatic Sultanate"), InlineData("Madura", 78.1, 9.9, 1785, "Carnatic Sultanate"), InlineData("Madura", 78.1, 9.9, 1802, "British East India Company"), InlineData("Madura", 78.1, 9.9, 1857, "British East India Company")]
    [InlineData("Madura", 78.1, 9.9, 1870, "British Raj"), InlineData("Madura", 78.1, 9.9, 1930, "British Raj"), InlineData("Tanjore", 79.1, 10.8, 1766, "Thanjavur Maratha Kingdom"), InlineData("Tanjore", 79.1, 10.8, 1785, "Thanjavur Maratha Kingdom")]
    [InlineData("Tanjore", 79.1, 10.8, 1802, "British East India Company"), InlineData("Tanjore", 79.1, 10.8, 1857, "British East India Company"), InlineData("Tanjore", 79.1, 10.8, 1870, "British Raj"), InlineData("Tanjore", 79.1, 10.8, 1930, "British Raj")]
    [InlineData("Madras", 80.2, 13.1, 1766, "British East India Company"), InlineData("Madras", 80.2, 13.1, 1857, "British East India Company"), InlineData("Madras", 80.2, 13.1, 1870, "British Raj"), InlineData("Madras", 80.2, 13.1, 1930, "British Raj")]
    [InlineData("Arcot", 79.3, 12.9, 1766, "Carnatic Sultanate"), InlineData("Arcot", 79.3, 12.9, 1785, "Carnatic Sultanate"), InlineData("Arcot", 79.3, 12.9, 1802, "British East India Company"), InlineData("Arcot", 79.3, 12.9, 1857, "British East India Company")]
    [InlineData("Arcot", 79.3, 12.9, 1870, "British Raj"), InlineData("Arcot", 79.3, 12.9, 1930, "British Raj")]
    // The Confederation of the Rhine from 1808 to 1813, traced from the maps of 1808 and 1812
    [InlineData("Hannover", 9.73, 52.37, 1809, "Electorate of Hanover"), InlineData("Hannover", 9.73, 52.37, 1810, "Kingdom of Westphalia"), InlineData("Oldenburg", 8.21, 53.14, 1810, "Duchy of Oldenburg"), InlineData("Oldenburg", 8.21, 53.14, 1811, "First French Empire")]
    [InlineData("Münster", 7.63, 51.96, 1810, "Grand Duchy of Berg"), InlineData("Münster", 7.63, 51.96, 1811, "First French Empire"), InlineData("Meppen", 7.29, 52.69, 1808, "Duchy of Arenberg"), InlineData("Bocholt", 6.62, 51.84, 1809, "Principality of Salm")]
    [InlineData("Bayreuth", 11.58, 49.95, 1809, "Principality of Bayreuth"), InlineData("Bayreuth", 11.58, 49.95, 1810, "Kingdom of Bavaria"), InlineData("Fulda", 9.68, 50.55, 1809, "Principality of Fulda"), InlineData("Fulda", 9.68, 50.55, 1810, "Grand Duchy of Frankfurt")]
    [InlineData("Regensburg", 12.1, 49.02, 1809, "States of the Prince-Primate"), InlineData("Regensburg", 12.1, 49.02, 1810, "Kingdom of Bavaria"), InlineData("Ulm", 9.98, 48.41, 1809, "Kingdom of Bavaria"), InlineData("Ulm", 9.98, 48.41, 1810, "Kingdom of Württemberg")]
    [InlineData("Dessau", 12.24, 51.83, 1812, "Duchy of Anhalt-Dessau"), InlineData("Weimar", 11.33, 50.98, 1808, "Duchy of Saxe-Weimar-Eisenach"), InlineData("Coburg", 10.96, 50.26, 1813, "Duchy of Saxe-Coburg-Saalfeld"), InlineData("Greiz", 12.2, 50.66, 1812, "Principalities of Reuss")]
    [InlineData("Erfurt", 11.03, 50.98, 1812, "Principality of Erfurt"), InlineData("Schwerin", 11.41, 53.63, 1810, "Mecklenburg-Schwerin"), InlineData("Wismar", 11.46, 53.89, 1812, "Mecklenburg-Schwerin"), InlineData("Berlin", 13.4, 52.52, 1810, "Kingdom of Prussia")]
    [InlineData("Cologne", 6.9, 50.93, 1812, "First French Empire"), InlineData("Mainz", 8.26, 49.995, 1812, "First French Empire"), InlineData("Koblenz", 7.59, 50.36, 1809, "First French Empire"), InlineData("Wiesbaden", 8.24, 50.08, 1812, "Duchy of Nassau"), InlineData("Vaduz", 9.52, 47.14, 1812, "Principality of Liechtenstein")]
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

    /// <summary>A shape that was drawn by hand does not name an atlas as its source.</summary>
    [MapTheory]
    [InlineData("Banate of Bosnia", 1160, "hand"), InlineData("Roman Kingdom", -700, "hand"), InlineData("Latins", -700, "shepherd"), InlineData("Duchy of Milan", 1490, "shepherd")]
    public void AShapeNamesTheMapItWasDrawnAfter(string land, int year, string drawn)
    {
        using var index = JsonDocument.Parse(File.ReadAllBytes(Repository.File("src", "HistoryVisualized.Web", "wwwroot", "data", "borders", "index.json")));
        Assert.Equal([drawn], index.RootElement.GetProperty("borders").EnumerateArray().Where(b => b.GetProperty("name").GetString() == land && !b.GetProperty("umbrella").GetBoolean()
            && b.GetProperty("from").GetInt32() <= year && year <= b.GetProperty("to").GetInt32()).Select(b => b.GetProperty("drawn").GetString()!).Distinct());
    }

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
