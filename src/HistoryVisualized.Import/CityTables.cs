using System.Globalization;
using System.Text;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

/// <summary>A dated city record from OpenHistoricalMap. One place can have several, such as Byzantium and Constantinople.</summary>
public sealed record City(
    string Name, string LocalName, int Rank, int From, int To, double Lon, double Lat, string Wikidata, HashSet<string> Names,
    string Upstream, string Credit, string Record, string SourceVersion, string License);

/// <summary>Population in one year. Estimated means that the source itself filled it in rather than citing a count.</summary>
public sealed record Figure(int Year, long People, bool Estimated, string Source, string Upstream);

/// <summary>A period in which a place was a capital. Tier 1 is a state above 300,000 km², tier 2 above 30,000 km².</summary>
public sealed record Capital(int From, int To, int Tier, string State, bool Dated, string Source, string Record);

/// <summary>One spot on the map that holds everything known about a city through time.</summary>
public sealed class Place(string name, double lon, double lat, string source, string record)
{
    public string Name { get; set; } = name;
    public double Lon => lon;
    public double Lat => lat;
    public string Source => source;
    public string Record => record;
    public List<City> Cities { get; } = [];
    public List<Figure> Figures { get; } = [];
    public List<Capital> Capitals { get; set; } = [];
    public HashSet<string> Names { get; } = [];
    public HashSet<string> WikidataIds { get; } = [];
}

/// <summary>Joins cities, populations and capitals from different sources into places.</summary>
public sealed class CityTables
{
    public sealed record EuropeanCity(string Name, HashSet<string> Names, double Lon, double Lat, List<Figure> Figures);

    /// <summary>A state on the map for a period, with its shape for checking where its capital can have been.</summary>
    public sealed record State(string Name, string Wikidata, int From, int To, double Area, Geometry Shape, string[] Centers, string Record);

    private const double CapitalDistance = 0.4; // degrees a capital may lie outside its state's (often rough) border

    private readonly List<City> cities;
    private readonly Dictionary<City, Place> placeOf = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Place> byWikidata = [];
    private readonly ILookup<(int, int), City> cityGrid;

    public List<Place> Places { get; } = [];
    public IEnumerable<City> Unplaced => cities.Where(c => !placeOf.ContainsKey(c));

    public CityTables(List<City> cities)
    {
        this.cities = cities;
        cityGrid = cities.ToLookup(c => Cell(c.Lon, c.Lat));
    }

    /// <summary>Lower case letters without accents, so "Zürich" matches "Zurich".</summary>
    public static string Fold(string name) => new(name.Normalize(NormalizationForm.FormD)
        .Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Reads Buringh's table. The corrections file repairs mistyped coordinates; a row without any leaves the city out.</summary>
    public static List<EuropeanCity> ReadEuropeanCities(IEnumerable<string> lines, IEnumerable<string> corrections)
    {
        var fixes = corrections.Skip(1).Select(l => l.Split(',')).ToDictionary(c => (Name: c[0], Country: c[1]));
        var used = new HashSet<(string Name, string Country)>();
        var result = lines.Skip(1).Select(l => l.Split('\t').Select(c => c.Trim('"').Trim()).ToArray()).Where(c => c.Length >= 12)
            .GroupBy(c => (Name: c[0], Country: c[3], Lat: c[5], Lon: c[6])).Select(g =>
            {
                string name = g.Key.Name.Split('(')[0].Trim();
                double lon = Number(g.Key.Lon), lat = Number(g.Key.Lat);
                if (fixes.TryGetValue((name, g.Key.Country), out var fix))
                {
                    used.Add((name, g.Key.Country));
                    if (fix[2] == "") return null;
                    (lon, lat) = (Number(fix[2]), Number(fix[3]));
                }
                if (Math.Abs(lon) > 180 || Math.Abs(lat) > 90) throw new InvalidDataException($"{name} needs a line in buringh-corrections.csv: {lat}, {lon}");
                return new EuropeanCity(name, g.First()[1].Split(',').Append(name).Select(Fold).Where(n => n.Length > 1).ToHashSet(), lon, lat,
                    g.Select(c => new Figure((int)Number(c[8]), (long)Math.Round(Number(c[9]) * 1000), c[11] != "", Sources.Buringh.Id, c[10].Trim(' ', '-')))
                        .Where(f => f.People > 0).OrderBy(f => f.Year).ToList());
            }).OfType<EuropeanCity>().ToList();
        if (fixes.Keys.Except(used).FirstOrDefault() is { Name: not null } unused)
            throw new InvalidDataException($"buringh-corrections.csv names {unused.Name} ({unused.Country}), which is not in the table.");
        return result;
    }

    /// <summary>True for names in scripts other than Latin.</summary>
    public static bool IsForeignScript(string name) => name.Any(c => char.IsLetter(c) && (c > '\u024F' && c is < '\u1E00' or > '\u1EFF'));

    private static double Number(string text) =>
        double.TryParse(text.Replace(',', '.'), CultureInfo.InvariantCulture, out double v) ? v : 0; // the file uses decimal commas

    public void AddEuropeanCities(IEnumerable<EuropeanCity> list)
    {
        var added = list.Where(e => e.Figures.Count > 0).Select(e =>
        {
            var place = new Place(e.Name, e.Lon, e.Lat, Sources.Buringh.Id, "");
            place.Figures.AddRange(e.Figures);
            place.Names.UnionWith(e.Names);
            Places.Add(place);
            return place;
        }).ToList();
        // Nearest pairs first, so a city record goes to the closest place that shares its name.
        foreach (var (place, city) in added.SelectMany(p => Near(p.Lon, p.Lat, 0.15).Where(c => c.Names.Overlaps(p.Names)).Select(c => (p, c)))
                     .OrderBy(x => Distance(x.p.Lon, x.p.Lat, x.c.Lon, x.c.Lat)))
            Link(place, city);
        foreach (var place in added.Where(p => p.Cities.Count == 0))
            if (Near(place.Lon, place.Lat, 0.03).Where(c => !placeOf.ContainsKey(c)).MinBy(c => Distance(place.Lon, place.Lat, c.Lon, c.Lat)) is { } city)
                Link(place, city);
        // Other records of the same city, usually under an older name.
        foreach (var city in cities.Where(c => c.Wikidata != ""))
            if (byWikidata.TryGetValue(city.Wikidata, out var place)) Link(place, city);
    }

    public void AddPopulations(IReadOnlyDictionary<string, SortedDictionary<int, long>> populations)
    {
        foreach (var city in cities.Where(c => populations.ContainsKey(c.Wikidata))) Link(byWikidata.GetValueOrDefault(city.Wikidata) ?? NewPlace(city), city);
        AddFigures(populations);
    }

    /// <summary>Buringh's series is consistent through time, so Wikidata only continues it after its last year.</summary>
    private void AddFigures(IReadOnlyDictionary<string, SortedDictionary<int, long>> populations)
    {
        foreach (var place in Places)
        {
            int last = place.Figures.Where(f => f.Source == Sources.Buringh.Id).Select(f => f.Year).DefaultIfEmpty(int.MinValue).Max();
            foreach (string id in place.WikidataIds.Order(StringComparer.Ordinal))
                if (populations.TryGetValue(id, out var figures))
                    foreach (var (year, people) in figures)
                        if (year > last && place.Figures.All(f => f.Year != year))
                            place.Figures.Add(new Figure(year, people, false, Sources.Wikidata.Id, id));
            place.Figures.Sort((a, b) => a.Year.CompareTo(b.Year));
        }
    }

    public void AddCapitals(IReadOnlyList<State> states, WikidataFacts facts)
    {
        var claims = facts.Capitals.ToLookup(c => c.State);
        var recordCity = cities.ToDictionary(c => c.Record);
        // Checking each capital against each border is slow, so it runs in parallel; places are then changed one at a time.
        var found = states.AsParallel().AsOrdered().SelectMany(s =>
        {
            int tier = s.Area >= 300_000 ? 1 : s.Area >= 30_000 ? 2 : 3;
            var centers = s.Centers.Where(recordCity.ContainsKey).Select(r => recordCity[r]).ToList();
            if (centers.Count > 0) // OpenHistoricalMap names the capital of this exact border
                return centers.Select(c => (City: (City?)c, Claim: (CapitalClaim?)null,
                    Capital: new Capital(s.From, s.To, tier, s.Name, true, Sources.OpenHistoricalMap.Id, s.Record)));
            // Split the years first: a dated capital outside the border must not bring back an undated one from another time.
            return Periods(claims[s.Wikidata].ToList(), s.From, s.To)
                .Where(p => s.Shape.IsWithinDistance(new Point(p.Claim.Lon, p.Claim.Lat), CapitalDistance)).Select(p => (City: (City?)null, Claim: (CapitalClaim?)p.Claim,
                Capital: new Capital(p.From, p.To, tier, s.Name, p.Dated, Sources.Wikidata.Id, s.Wikidata)));
        }).ToList();

        foreach (var (city, claim, capital) in found)
            (city is not null ? placeOf.GetValueOrDefault(city) ?? Link(NewPlace(city), city) : PlaceFor(claim!)).Capitals.Add(capital);
        AddFigures(facts.Populations); // capitals can have introduced new places
        foreach (var place in Places) place.Capitals = Merge(place.Capitals);
    }

    /// <summary>
    /// Splits a period between a state's capitals. A capital without dates fills only the years that no dated one covers.
    /// </summary>
    public static IEnumerable<(CapitalClaim Claim, int From, int To, bool Dated)> Periods(IReadOnlyList<CapitalClaim> claims, int from, int to)
    {
        var dated = claims.Where(c => c.From is not null || c.To is not null).Select(c =>
        {
            int start = Math.Max(from, c.From ?? from), end = Math.Min(to, c.To ?? to);
            // The new capital wins the year of a move.
            if (c.To is { } last && claims.Any(o => o.City != c.City && o.From == last) && c.From != last) end = Math.Min(end, Timeline.Previous(last));
            return (Claim: c, From: start, To: end, Dated: true);
        }).Where(p => p.From <= p.To).ToList();
        foreach (var p in dated) yield return p;

        var undated = claims.Where(c => c.From is null && c.To is null).ToList();
        if (undated.Count == 0) yield break;
        int next = from;
        foreach (var p in dated.OrderBy(p => p.From))
        {
            if (p.From > next)
                foreach (var c in undated) yield return (c, next, Timeline.Previous(p.From), false);
            if (p.To >= next) next = Timeline.Next(p.To);
        }
        if (next <= to)
            foreach (var c in undated) yield return (c, next, to, false);
    }

    /// <summary>Joins periods that follow each other, because a state has a new record for every border change.</summary>
    public static List<Capital> Merge(IEnumerable<Capital> capitals)
    {
        var result = new List<Capital>();
        foreach (var group in capitals.GroupBy(c => (c.State, c.Tier, c.Dated, c.Source)))
            foreach (var c in group.OrderBy(c => c.From))
                if (result.Count > 0 && result[^1] is var last && (last.State, last.Tier, last.Dated, last.Source) == group.Key && c.From <= Timeline.Next(last.To))
                    result[^1] = last with { To = Math.Max(last.To, c.To) };
                else result.Add(c);
        return result.OrderBy(c => c.From).ThenBy(c => c.Tier).ToList();
    }

    private Place PlaceFor(CapitalClaim claim)
    {
        string name = Fold(claim.Name);
        // The City of London and London are the same capital, so prefer a large European city at the same spot.
        var place = Places.Where(p => p.Source == Sources.Buringh.Id)
            .Select(p => (Place: p, Named: p.Names.Contains(name), Distance: Distance(p.Lon, p.Lat, claim.Lon, claim.Lat)))
            .Where(x => x.Distance < 0.06 || x.Named && x.Distance < 0.2)
            .OrderBy(x => x.Named ? 0 : 1).ThenBy(x => x.Distance).FirstOrDefault().Place;
        if (place is not null || byWikidata.TryGetValue(claim.City, out place)) return place;
        place = Places.Where(p => Math.Abs(p.Lat - claim.Lat) < 0.2)
            .Select(p => (Place: p, Distance: Distance(p.Lon, p.Lat, claim.Lon, claim.Lat)))
            .Where(x => x.Distance < 0.04 || x.Distance < 0.2 && x.Place.Names.Contains(name))
            .OrderBy(x => x.Place.Names.Contains(name) ? 0 : 1).ThenBy(x => x.Distance).FirstOrDefault().Place;
        if (place is null)
        {
            var city = Near(claim.Lon, claim.Lat, 0.2).Where(c => !placeOf.ContainsKey(c))
                .Select(c => (City: c, Named: c.Names.Contains(name), Distance: Distance(c.Lon, c.Lat, claim.Lon, claim.Lat)))
                .Where(x => x.Named || x.Distance < 0.04).OrderBy(x => x.Named ? 0 : 1).ThenBy(x => x.Distance).FirstOrDefault().City;
            if (city is not null) Link(place = NewPlace(city), city);
            else Places.Add(place = new Place(claim.Name, claim.Lon, claim.Lat, Sources.Wikidata.Id, claim.City));
        }
        place.Names.Add(name);
        place.WikidataIds.Add(claim.City);
        return byWikidata[claim.City] = place;
    }

    private Place NewPlace(City city)
    {
        var place = new Place(city.Name, city.Lon, city.Lat, Sources.OpenHistoricalMap.Id, city.Record);
        Places.Add(place);
        return place;
    }

    private Place Link(Place place, City city)
    {
        if (!placeOf.TryAdd(city, place)) return placeOf[city];
        place.Cities.Add(city);
        place.Names.UnionWith(city.Names);
        if (city.Wikidata != "" && byWikidata.TryAdd(city.Wikidata, place)) place.WikidataIds.Add(city.Wikidata);
        return place;
    }

    private static (int, int) Cell(double lon, double lat) => ((int)Math.Floor(lon), (int)Math.Floor(lat));

    private IEnumerable<City> Near(double lon, double lat, double distance)
    {
        var (x, y) = Cell(lon, lat);
        for (int i = x - 1; i <= x + 1; i++)
            for (int j = y - 1; j <= y + 1; j++)
                foreach (var c in cityGrid[(i, j)])
                    if (Distance(lon, lat, c.Lon, c.Lat) <= distance) yield return c;
    }

    /// <summary>Distance in degrees of latitude (about 111 km each).</summary>
    public static double Distance(double lonA, double latA, double lonB, double latB)
    {
        double x = (lonA - lonB) * Math.Cos((latA + latB) / 2 * Math.PI / 180), y = latA - latB;
        return Math.Sqrt(x * x + y * y);
    }
}
