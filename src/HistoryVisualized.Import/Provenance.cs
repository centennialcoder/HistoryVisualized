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
        "Rome and its neighbors before 338 BCE: drawn for this map after William R. Shepherd, Historical Atlas, New York 1911, p. 29, courtesy of the University of Texas Libraries, public domain");

    public static readonly DataSource HolyLand = new(
        "holy-land-atlas", "Atlas of the Historical Geography of the Holy Land", "1915 edition", "Public-Domain",
        "https://creativecommons.org/publicdomain/mark/1.0/",
        "https://archive.org/details/atlasofhistorica00smit",
        "Herod's kingdom and its successors, 36 BCE to 92 CE: drawn for this map after George Adam Smith and J. G. Bartholomew, Atlas of the Historical Geography of the Holy Land, London 1915, maps 41 to 44 and 46, public domain");

    public static bool IsOwnList(string id) => id == UsCensus.Id || id == CanadaCensus.Id || id == Yearbooks.Id || id == UnCities.Id || id == CitedCities.Id;

    public static readonly IReadOnlyList<DataSource> All = [Cliopatria, OpenHistoricalMap, Treaties, Watersheds, Etopo, Shepherd, HolyLand, Buringh, UsCensus, CanadaCensus, Yearbooks, UnCities, CitedCities, Wikidata, NaturalEarth];

    // Licenses that allow selling, donations and monetized video without relicensing this project.
    // Share-alike, GPL and noncommercial data must not get in by accident.
    private static readonly HashSet<string> Allowed =
        new(StringComparer.OrdinalIgnoreCase) { "CC0-1.0", "Public-Domain", "CC-BY-4.0", "CC-BY-3.0-IGO" };

    public static bool IsAllowed(string? license) => license is not null && Allowed.Contains(license.Trim());

    public static void Require(DataSource source)
    {
        if (!IsAllowed(source.License))
            throw new InvalidOperationException(
                $"Source '{source.Id}' has license '{source.License}', which is not on the allowed list.");
    }
}
