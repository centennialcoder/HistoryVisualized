namespace HistoryVisualized.Import;

/// <summary>Where a piece of map data came from and what its license requires.</summary>
public sealed record DataSource(
    string Id, string Title, string Version, string License, string LicenseUrl, string Url, string Attribution);

public static class Sources
{
    public static readonly DataSource Cliopatria = new(
        "cliopatria", "Cliopatria", "0.2.2", "CC-BY-4.0",
        "https://creativecommons.org/licenses/by/4.0/",
        "https://github.com/Seshat-Global-History-Databank/cliopatria",
        "Historical borders: Cliopatria, Seshat Global History Databank, CC BY 4.0, modified (coordinates rounded, colors and label points added, borders aligned with Natural Earth's modern borders, coastline and rivers, and with OpenHistoricalMap; in North America since 1783, settled areas and forts replaced by the borders that treaties set; states of 2024, its last year, are assumed to continue unchanged)");

    public static readonly DataSource NaturalEarth = new(
        "natural-earth", "Natural Earth", "5.1.2", "Public-Domain",
        "https://www.naturalearthdata.com/about/terms-of-use/",
        "https://www.naturalearthdata.com/",
        "Coastlines, rivers, relief, modern borders, provinces and states of today, and cities: Natural Earth, public domain");

    public static readonly DataSource OpenHistoricalMap = new(
        "openhistoricalmap", "OpenHistoricalMap", "daily snapshot", "CC0-1.0",
        "https://www.openhistoricalmap.org/copyright",
        "https://www.openhistoricalmap.org/",
        "Some of the borders, and historical cities: OpenHistoricalMap contributors, CC0 except where credited");

    public static readonly DataSource Buringh = new(
        "buringh", "European urban population, 700 - 2000", "1.1", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "https://doi.org/10.17026/DANS-XZY-U62Q",
        "City populations in Europe, 700 to 2000: Eltjo Buringh, European urban population, DANS, CC0");

    public static readonly DataSource Wikidata = new(
        "wikidata", "Wikidata", "retrieval date", "CC0-1.0",
        "https://www.wikidata.org/wiki/Wikidata:Licensing",
        "https://www.wikidata.org/",
        "Capitals and other city populations: Wikidata, CC0");

    public static readonly DataSource UsCensus = new(
        "us-census", "US census city populations, 1790 to 2024", "2026-12-25", "Public-Domain",
        "https://github.com/cestastanford/historical-us-city-populations/blob/master/LICENSE",
        "https://github.com/cestastanford/historical-us-city-populations",
        "US city populations: US Census Bureau (Working Paper 27, 2020 census, 2024 estimates), and its censuses since 1790 as compiled by U.S. Census Bureau and Erik Steiner, Spatial History Project, Center for Spatial and Textual Analysis, Stanford University; public domain");

    public static readonly DataSource CanadaCensus = new(
        "canada-census", "Canadian census city populations, 1834 to 2006", "2026-12-25", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "https://github.com/centennialcoder/HistoryVisualized/tree/master/data/populations",
        "Canadian city populations: list made for this map, CC0, from the printed censuses and Canada Year Books. Source: Statistics Canada (1981 to 2006 volumes) and the Dominion Bureau of Statistics; Statistics Canada does not endorse this map");

    public static readonly DataSource Yearbooks = new(
        "yearbooks", "City sizes from old year-books", "2026-12-25", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "https://github.com/centennialcoder/HistoryVisualized/blob/master/data/populations/yearbooks.csv",
        "City sizes around 1900 and 1925 outside Europe, and in the American colonies: list made for this map, CC0, from the Statesman's Year-Book, the World Almanac, the Imperial Gazetteer of India and the US Census Bureau, all out of copyright");

    public static readonly DataSource UnCities = new(
        "un-cities", "World Urbanization Prospects 2018", "2018 revision", "CC-BY-3.0-IGO",
        "https://creativecommons.org/licenses/by/3.0/igo/",
        "https://population.un.org/wup/",
        "Urban areas outside Europe, the USA and Canada since 1950: United Nations, Department of Economic and Social Affairs, Population Division (2018), World Urbanization Prospects: The 2018 Revision, CC BY 3.0 IGO, modified (every fifth year, names in English)");

    // Single published figures, looked up by hand. Each one names the work it comes from.
    public static readonly DataSource CitedCities = new(
        "cited", "Cited city sizes", "2026-12-24", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "data/cities/populations.csv",
        "Sizes of major cities outside Europe: list made for this map, CC0; each figure names the published work it comes from");

    // Who held what, and which line each treaty named. The course of the lines comes from the two public domain sources named here.
    public static readonly DataSource Treaties = new(
        "treaties", "Treaty borders of North America", "2026-12-25", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "https://github.com/centennialcoder/HistoryVisualized/tree/master/data/treaties",
        "Borders of the United States, Canada and their neighbors since 1783: list made for this map from the text of the treaties and laws, with the capitals of the Canadian colonies, CC0; lines drawn from Natural Earth, US Geological Survey and NOAA data");

    public static readonly DataSource Watersheds = new(
        "usgs", "USGS Watershed Boundary Dataset", "retrieved 2026-12-25", "Public-Domain",
        "https://www.usgs.gov/information-policies-and-instructions/copyrights-and-credits",
        "https://www.usgs.gov/national-hydrography/watershed-boundary-dataset",
        "Continental Divide, the edge of the Hudson Bay watershed in the United States and the highlands of Maine: US Geological Survey, Watershed Boundary Dataset, public domain");

    public static readonly DataSource Etopo = new(
        "etopo", "ETOPO 2022", "2022", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "https://doi.org/10.25921/fd45-gt74",
        "Edge of the Hudson Bay watershed in Canada, the limit of Rupert's Land: worked out from ETOPO 2022, NOAA National Centers for Environmental Information, CC0");

    public static readonly DataSource Shepherd = new(
        "shepherd", "Historical Atlas by William R. Shepherd", "1911 edition", "Public-Domain",
        "https://commons.wikimedia.org/wiki/Category:Historical_Atlas_by_William_R._Shepherd",
        "https://maps.lib.utexas.edu/maps/historical/history_shepherd_1911.html",
        "Rome before 338 BCE, the peoples of central and southern Italy until 264 BCE, and states of Italy from 1160 to 1798: drawn for this map after William R. Shepherd, Historical Atlas, New York 1911, courtesy of the University of Texas Libraries, public domain");

    public static readonly DataSource HolyLand = new(
        "holy-land-atlas", "Atlas of the Historical Geography of the Holy Land", "1915 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://archive.org/details/atlasofhistorica00smit",
        "Herod's kingdom and its successors, 36 BCE to 92 CE: drawn for this map after George Adam Smith and J. G. Bartholomew, Atlas of the Historical Geography of the Holy Land, London 1915, maps 41 to 44 and 46, public domain");

    // The author offers these maps under several licenses. This project uses them under CC BY 2.5, not under a share-alike one.
    public static readonly DataSource EmpireMaps = new(
        "ziegelbrenner", "Maps of the Holy Roman Empire around 1400, in 1648 and in 1789, and of the Confederation of the Rhine in 1806, 1808 and 1812", "retrieved 2026-12-28 to 2026-12-30", "CC-BY-2.5",
        "https://creativecommons.org/licenses/by/2.5/",
        "https://commons.wikimedia.org/wiki/File:HRR_1789.png",
        "States of the Holy Roman Empire: traced from the maps HRR 1400, HRR 1648, HRR 1789, Rheinbund 1806, Rheinbund 1808 and Rheinbund 1812 by Ziegelbrenner, Wikimedia Commons, CC BY 2.5, modified (outlines traced, placed on the globe and simplified)");

    public static readonly DataSource Droysen = new(
        "droysen", "Allgemeiner historischer Handatlas by Gustav Droysen", "1886 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://commons.wikimedia.org/wiki/File:Deutschland_im_XVII._Jahrhundert.jpg",
        "States of the Holy Roman Empire from 965 to 1389 and from 1460 to 1648, and small ones from 1763 to 1802: traced from Gustav Droysen, Allgemeiner historischer Handatlas, Bielefeld and Leipzig 1886, maps of Germany in the year 1000, in the Hohenstaufen age and in the 14th, 15th, 16th, 17th and 18th century, public domain");

    public static readonly DataSource Putzger = new(
        "putzger", "Historischer Schul-Atlas by F. W. Putzger, Germany and Italy in 1803", "1895 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://commons.wikimedia.org/wiki/File:Putzger_-_Deutschland_und_Italien_1803.jpg",
        "States of the Holy Roman Empire from 1803 to 1805: traced from the map of Germany and Italy in 1803 in F. W. Putzger's historical school atlas, Bielefeld and Leipzig 1895, public domain");

    public static readonly DataSource Meyer = new(
        "meyer", "Meyers Historischer Handatlas, Germany and the German Confederation from 1815 to 1866", "1911 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://commons.wikimedia.org/wiki/File:(Meyer)_Germany_and_German_Confederation,_1815-1866.jpg",
        "German states from 1814 to 1870: traced from the map of the German Confederation in Meyers Historischer Handatlas, Bibliographisches Institut, Leipzig 1911, public domain");

    public static readonly DataSource IndiaMaps = new(
        "imperial-gazetteer", "Imperial Gazetteer of India, vol. XXVI, Atlas: India in 1765, 1805, 1837, 1857 and about 1930", "1931 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://commons.wikimedia.org/wiki/File:Political_maps_of_India_in_the_years_1765_and_1805%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._28%29.jpg",
        "States of India from 1765 to 1946: traced from maps in the atlas of the Imperial Gazetteer of India, Oxford 1931, public domain");

    public static readonly DataSource PrussiaMap = new(
        "droysen-prussia", "G. Droysen, Allgemeiner Historischer Handatlas, growth of Brandenburg-Prussia", "1886 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://commons.wikimedia.org/wiki/File:Growth_of_Brandenburg-Prussia.png",
        "Prussia and Warmia from 1467 to 1771: drawn for this map after a map of Brandenburg in G. Droysen, Allgemeiner Historischer Handatlas, Leipzig 1886, public domain");

    public static readonly DataSource WarsawMap = new(
        "warsaw-1809", "Herzogtum Warschau 1809, by Ziegelbrenner", "Wikimedia Commons", "CC-BY-2.5",
        "https://creativecommons.org/licenses/by/2.5/",
        "https://commons.wikimedia.org/wiki/File:Herzogtum-Warschau.png",
        "Duchy of Warsaw, and the south and east of Congress Poland until 1914: traced and simplified from the map Herzogtum Warschau 1809 by Ziegelbrenner, Wikimedia Commons, CC BY 2.5");

    public static readonly DataSource GazaMap = new(
        "gaza-2026", "Hamas territorial control in Gaza, January 2026, by Evaporation123", "Wikimedia Commons", "CC0-1.0",
        "https://creativecommons.org/publicdomain/zero/1.0/",
        "https://commons.wikimedia.org/wiki/File:Hamas_territorial_control_in_Gaza%2C_January_2026.jpg",
        "The line in Gaza in 2026: traced from a map by Evaporation123, Wikimedia Commons, CC0, and moved to the size of June 2026");

    public static readonly DataSource UnDistricts = new(
        "un-districts", "Administrative boundaries of Syria, Iraq, Yemen, Sudan, Somalia, Ethiopia and the State of Palestine (COD-AB), United Nations OCHA", "2026-12-31", "CC-BY-3.0-IGO",
        "https://creativecommons.org/licenses/by/3.0/igo/",
        "https://data.humdata.org/dataset/cod-ab-syr",
        "Front lines in Syria, Iraq, Yemen, Sudan, Somalia and Ethiopia since 1991, and the Palestinian governorates: made for this map from district borders by United Nations OCHA, the United Nations Cartographic Section, the Iraq Central Statistics Office, the Central Statistical Organization of Yemen, the Information Management Working Group in Sudan, OCHA Somalia, the Central Statistics Agency of Ethiopia with the regional Bureaus of Finance and Economic Development, and the Palestinian Ministry of Planning, CC BY 3.0 IGO, modified (simplified, joined by who held them)");

    /// <summary>The maps in data/empire that are on the map.</summary>
    public static readonly IReadOnlyList<string> TracedYears = ["1000", "1240", "1375", "1400", "1475", "1547", "1630", "1648", "1786", "1789", "1803", "1806", "1808", "1812", "1850", "1765", "1805", "1837", "1857", "1930", "districts"];

    public static DataSource TracedFrom(string year) => year switch { "1000" or "1240" or "1375" or "1475" or "1547" or "1630" or "1786" => Droysen, "1803" => Putzger, "1850" => Meyer, "1765" or "1805" or "1837" or "1857" or "1930" => IndiaMaps, "districts" => UnDistricts, _ => EmpireMaps };

    /// <summary>Marks a shape that was drawn by hand, and not after a map.</summary>
    public const string ByHand = "hand";

    /// <summary>The atlases and maps from which shapes were drawn, by address. Null if the address is an article and not a map.</summary>
    public static DataSource? DrawnFrom(string url) => url.Contains("wikipedia.org/") ? null : new[] { HolyLand, EmpireMaps, Droysen, Putzger, Meyer, IndiaMaps, PrussiaMap, WarsawMap, GazaMap, UnDistricts }.FirstOrDefault(s => s.Url == url) ?? Shepherd;

    public static bool IsOwnList(string id) => id == UsCensus.Id || id == CanadaCensus.Id || id == Yearbooks.Id || id == UnCities.Id || id == CitedCities.Id;

    public static readonly IReadOnlyList<DataSource> All = [Cliopatria, OpenHistoricalMap, Treaties, Watersheds, Etopo, Shepherd, HolyLand, EmpireMaps, Droysen, Putzger, Meyer, IndiaMaps, PrussiaMap, WarsawMap, GazaMap, UnDistricts, Buringh, UsCensus, CanadaCensus, Yearbooks, UnCities, CitedCities, Wikidata, NaturalEarth];

    // Licenses that allow selling, donations and monetized video without relicensing this project.
    // Share-alike, GPL and noncommercial data must not get in by accident. MIT asks that its copyright notice and license text go along with the data.
    private static readonly HashSet<string> Allowed =
        new(StringComparer.OrdinalIgnoreCase) { "CC0-1.0", "Public-Domain", "CC-BY-4.0", "CC-BY-3.0-IGO", "CC-BY-2.5", "MIT" };

    public static bool IsAllowed(string? license) => license is not null && Allowed.Contains(license.Trim());

    public static void Require(DataSource source)
    {
        if (!IsAllowed(source.License))
            throw new InvalidOperationException(
                $"Source '{source.Id}' has license '{source.License}', which is not on the allowed list.");
    }
}
