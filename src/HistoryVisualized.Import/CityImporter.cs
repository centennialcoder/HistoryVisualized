using System.Text;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;

namespace HistoryVisualized.Import;

/// <summary>Writes the city files for the map, and the population and capital tables as spreadsheets (CSV).</summary>
public static class CityImporter
{
    private const int MinYearsBetweenFigures = 5; // for the map; the spreadsheet keeps every figure

    private const string UsBureau = "https://www.census.gov/";
    private const int SmallTown = 5000; // towns that never had this many people are left out, except capitals

    public static void Run(string ohmFolder, string cliopatria, string buringh, string corrections, string lists, string treatyCapitals, string wikidata, string countries, string romanNames, string nativeNames, CommonsLicenses commons,
        string output, string ohmOutput, int firstYear, int lastYear)
    {
        foreach (var source in new[] { Sources.OpenHistoricalMap, Sources.Buringh, Sources.UsCensus, Sources.CanadaCensus, Sources.Yearbooks, Sources.UnCities, Sources.CitedCities, Sources.Wikidata, Sources.Treaties }) Sources.Require(source);
        var facts = WikidataFacts.Load(wikidata);
        var cities = OhmImporter.ReadCities(Path.Combine(ohmFolder, "cities.json"), commons, facts.Labels, CityTables.ReadRomanNames(File.ReadLines(romanNames)), ohmOutput, firstYear, lastYear);
        var european = CityTables.ReadEuropeanCities(File.ReadLines(buringh), File.ReadLines(corrections));
        var tables = new CityTables(cities);
        IEnumerable<string> Lines(string file) => File.ReadLines(Path.Combine(lists, file));
        var census = CityTables.ReadTable(Lines("us-census.csv"), Sources.UsCensus.Id, y => y == 2024 ? ("US Census Bureau estimate for 2024", UsBureau, true) : ($"US census of {y}", UsBureau, false));
        var canada = CityTables.ReadTable(Lines("canada-census.csv"), Sources.CanadaCensus.Id, y => ($"Census of {y}, as printed in the census volumes and Canada Year Books", "", false));
        var wide = CityTables.ReadWikidataCities(Lines("wikidata-cities.csv"));
        tables.AddListedCities(european, Sources.Buringh.Id);
        tables.AddListedCities(census, Sources.UsCensus.Id);
        tables.AddListedCities(canada, Sources.CanadaCensus.Id);
        tables.AddListedCities(CityTables.ReadList(Lines("yearbooks.csv"), Sources.Yearbooks.Id), Sources.Yearbooks.Id);
        tables.AddListedCities(CityTables.ReadList(Lines("cited.csv"), Sources.CitedCities.Id), Sources.CitedCities.Id);
        tables.AddListedCities(CityTables.ReadTable(Lines("un-cities.csv"), Sources.UnCities.Id, _ => ("United Nations estimate for the whole urban area", "", true)), Sources.UnCities.Id);
        tables.AddListedCities(wide, Sources.Wikidata.Id);
        var populations = new Dictionary<string, SortedDictionary<int, long>>(facts.Populations);
        foreach (var e in wide) populations[e.Wikidata] = new(e.Figures.ToDictionary(f => f.Year, f => f.People));
        facts = facts with { Populations = populations };
        tables.AddPopulations(facts.Populations);
        tables.AddCapitals(States(cliopatria, Path.Combine(ohmFolder, "central-europe.json"), commons, facts, firstYear, lastYear), facts,
            CityTables.ReadCapitals(File.ReadLines(treatyCapitals)));
        tables.LinkSuccessors();

        // The English name, for years in which no dated city record gives the name of the time.
        foreach (var p in tables.Places)
        {
            if (Sources.IsOwnList(p.Source)) continue; // named by hand
            if (CityTables.IsForeignScript(p.Name))
                p.Name = p.WikidataIds.Select(id => facts.Labels.GetValueOrDefault(id)).FirstOrDefault(l => l is not null) ?? p.Name;
            var ids = p.Source == Sources.Wikidata.Id ? p.WikidataIds : p.Cities.Where(c => c.To == lastYear).OrderBy(c => c.Rank).Select(c => c.Wikidata);
            string? label = ids.Select(id => facts.Labels.GetValueOrDefault(id)).FirstOrDefault(l => l is not null);
            if (label is not null && !CityTables.Fold(label).Contains(CityTables.Fold(p.Name))) p.Name = label; // London, not City of London
        }

        var nativeName = CityTables.ReadNativeNames(File.ReadLines(nativeNames));
        var natives = new Dictionary<Place, string>();
        foreach (var p in tables.Places)
        {
            var (native, current) = nativeName(p);
            natives[p] = native;
            if (current != "") p.Name = current;
        }

        // Buringh and the US census cover every larger town in their area, so a town there that they leave out was small.
        bool IsNear(List<CityTables.ListedCity> list, double lon, double lat) => list.Count(e => Math.Abs(e.Lat - lat) < 1.8
            && CityTables.Distance(e.Lon, e.Lat, lon, lat) < 1.8) >= 3;
        int? CoveredFrom(double lon, double lat) => IsNear(european, lon, lat) ? 700 : IsNear(census, lon, lat) ? 1790 : IsNear(canada, lon, lat) ? 1871 : null;
        string Version(string source) => source == Sources.Wikidata.Id ? facts.Retrieved
            : source == Sources.OpenHistoricalMap.Id ? cities[0].SourceVersion : Sources.All.First(s => s.Id == source).Version;
        string License(string source) => Sources.All.First(s => s.Id == source).License;

        Directory.CreateDirectory(output);
        var places = tables.Places.Where(p => p.Figures.Count > 0 || p.Capitals.Count > 0).ToList();
        // The US and Canadian lists have every town that ever reached 5,000, so a town there without a figure never did.
        var censusLand = CountryShapes(countries, "USA", "CAN");
        var others = tables.Unplaced.Concat(tables.Places.Except(places).SelectMany(p => p.Cities)).AsParallel().AsOrdered()
            .Where(c => !censusLand.Any(g => g.Intersects(new Point(c.Lon, c.Lat)))).ToList();
        int tooSmall = places.RemoveAll(p => p.Capitals.Count == 0 && p.Figures.Max(f => f.People) < SmallTown);
        object Properties(City c, int? smallFrom = null, string native = "") => new
        {
            SmallFrom = smallFrom, Label = CityTables.LabelOf(c.Name, c.LocalName) ?? CityTables.LabelOf(c.Name, native),
            c.Name, LocalName = c.LocalName == c.Name ? null : c.LocalName, c.Rank, c.From, c.To, Upstream = c.Upstream == "" ? null : c.Upstream,
            Credit = c.Credit == "" ? null : c.Credit, c.Record, Source = Sources.OpenHistoricalMap.Id, c.SourceVersion, c.License,
        };
        var citations = places.SelectMany(p => p.Figures).Where(f => Sources.IsOwnList(f.Source)).Select(f => (f.Upstream, f.Url)).Distinct().ToList();
        var citationIndex = citations.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i);
        Save(Path.Combine(output, "places.json"), new { Versions = Sources.All.ToDictionary(s => s.Id, s => Version(s.Id)), Citations = citations.Select(c => new { Text = c.Item1, Url = c.Item2 }), Places = places.AsParallel().AsOrdered().Select((p, i) => PlaceOf(p, i, natives.GetValueOrDefault(p, ""))).ToList() });
        object PlaceOf(Place p, int i, string native) => new
        {
            Id = i, p.Name, Label = CityTables.LabelOf(p.Name, native), At = new[] { Math.Round(p.Lon, 3), Math.Round(p.Lat, 3) },
            Covered = CoveredFrom(p.Lon, p.Lat),
            Cities = p.Cities.OrderBy(c => c.From).Select(c => Properties(CityTables.IsForeignScript(c.Name) ? c with { Name = p.Name } : c, native: c.Name == p.Name ? native : "")),
            // [year, people, 1 if estimated by the source, source, citation]
            Figures = Thin(p.Figures).Select(f => new object[] { f.Year, f.People, f.Estimated ? 1 : 0, f.Source, citationIndex.GetValueOrDefault((f.Upstream, f.Url), -1) }),
            p.Capitals,
            p.Source, SourceVersion = p.Source == Sources.OpenHistoricalMap.Id ? p.Cities[0].SourceVersion : Version(p.Source),
            License = p.Source == Sources.OpenHistoricalMap.Id ? p.Cities[0].License : License(p.Source), p.Record,
        };
        Save(Path.Combine(output, "others.json"), new
        {
            Type = "FeatureCollection",
            Features = others.AsParallel().AsOrdered().Select(c => new
            {
                Type = "Feature",
                Properties = Properties(c, c.Rank > 1 ? firstYear : CoveredFrom(c.Lon, c.Lat) ?? lastYear + 1), // small, as far as is known, from this year
                Geometry = new { Type = "Point", Coordinates = new[] { Math.Round(c.Lon, 3), Math.Round(c.Lat, 3) } },
            }).ToList(),
        });

        SaveCsv(Path.Combine(output, "populations.csv"), "city,longitude,latitude,year,population,kind,source,source_version,license,based_on",
            places.SelectMany(p => p.Figures.Where(f => !f.IsEnd).Select(f => new object[] { p.Name, Math.Round(p.Lon, 3), Math.Round(p.Lat, 3), f.Year, f.People,
                f.Estimated ? "estimated" : "from source", f.Source, Version(f.Source), License(f.Source), $"{f.Upstream} {f.Url}".Trim() })));
        SaveCsv(Path.Combine(output, "capitals.csv"), "city,longitude,latitude,state,from,to,dates,source,source_version,license,record",
            places.SelectMany(p => p.Capitals.Select(c => new object[] { p.Name, Math.Round(p.Lon, 3), Math.Round(p.Lat, 3), c.State, c.From, c.To,
                c.Dated ? "from source" : "assumed: whole life of the state", c.Source,
                Version(c.Source), License(c.Source), c.Record })));

        Console.WriteLine($"cities: {places.Count} places with a population or capital role, {others.Count} other city records, {tooSmall} places that never reached {SmallTown} people left out; "
            + $"{places.Count(p => p.Figures.Count > 0)} places with {places.Sum(p => p.Figures.Count)} population figures; "
            + $"{places.Count(p => p.Capitals.Count > 0)} capitals of {places.SelectMany(p => p.Capitals).Select(c => c.State).Distinct().Count()} states");
    }

    private static List<IPreparedGeometry> CountryShapes(string path, params string[] codes)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var shapes = doc.RootElement.GetProperty("features").EnumerateArray()
            .Where(f => codes.Contains(f.GetProperty("properties").GetProperty("ADM0_A3").GetString()))
            .Select(f => PreparedGeometryFactory.Prepare(GeoJson.ToGeometry(f.GetProperty("geometry")))).ToList();
        return shapes.Count == codes.Length ? shapes : throw new InvalidDataException($"{path} lacks one of {string.Join(", ", codes)}.");
    }

    /// <summary>Drops figures that follow closely on another, keeping the first and last.</summary>
    public static List<Figure> Thin(List<Figure> figures)
    {
        var kept = new List<Figure>();
        foreach (var f in figures)
            if (kept.Count == 0 || f.IsEnd || f.Year - kept[^1].Year >= MinYearsBetweenFigures) kept.Add(f);
            else if (f == figures[^1])
                if (kept.Count == 1) kept.Add(f); else kept[^1] = f;
        return kept;
    }

    private static List<CityTables.State> States(
        string cliopatria, string ohm, CommonsLicenses commons, WikidataFacts facts, int firstYear, int lastYear)
    {
        var known = facts.Capitals.Select(c => c.State).ToHashSet();
        using var doc = JsonDocument.Parse(File.ReadAllBytes(cliopatria));
        int sourceLastYear = doc.RootElement.GetProperty("features").EnumerateArray().Max(f => f.GetProperty("properties").GetProperty("ToYear").GetInt32());
        // Umbrellas are left out: their members have capitals of their own.
        var features = doc.RootElement.GetProperty("features").EnumerateArray()
            .Where(f => known.Contains(f.GetProperty("properties").GetProperty("Wikidata").GetString() ?? "")
                && !f.GetProperty("properties").GetProperty("Name").GetString()!.StartsWith('(')).ToArray();
        var rough = features.AsParallel().AsOrdered().Select(f =>
        {
            var p = f.GetProperty("properties");
            string id = p.GetProperty("Wikidata").GetString()!;
            return new CityTables.State(p.GetProperty("Name").GetString()!, id, p.GetProperty("FromYear").GetInt32(), Timeline.Continue(p.GetProperty("ToYear").GetInt32(), sourceLastYear),
                p.GetProperty("Area").GetDouble(), GeoJson.ToGeometry(f.GetProperty("geometry")), [], id);
        });
        var detailed = OhmImporter.ReadBorders(ohm, commons, firstYear, lastYear).Shapes.Where(s => s.Kind != "umbrella")
            .Select(s => new CityTables.State(s.Name, s.Wikidata, s.From, s.To, Rings.SquareKilometers(s.Geometry), s.Geometry,
                s.Centers, $"relation/{s.Relation}"));
        return [.. rough, .. detailed];
    }

    private static readonly JsonSerializerOptions Json = new(BorderImporter.Json)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private static void Save<T>(string path, T value) => File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(value, Json));

    /// <summary>With a byte order mark, so Excel reads accented names correctly.</summary>
    private static void SaveCsv(string path, string header, IEnumerable<object[]> rows) =>
        File.WriteAllLines(path, rows.Select(r => string.Join(',', r.Select(v =>
        {
            string text = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)!.ReplaceLineEndings(" ");
            return text.AsSpan().ContainsAny(",\"") ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
        }))).Prepend(header), new UTF8Encoding(true));
}
