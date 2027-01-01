using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace HistoryVisualized.Import;

public sealed record Border(
    int Id, string Name, int From, int To, bool Umbrella, string Color, double[] Label, double Area,
    string Wikipedia, string Wikidata, int Chunk, string Source, string SourceVersion, string License, int[]? Rivers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Treaties = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Dependency = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Detailed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Drawn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Provinces = false);

/// <summary>Turns the Cliopatria file into an index of records plus geometry chunks ordered by start year.</summary>
public static class BorderImporter
{
    private const int ChunkSize = 120;

    /// <summary>The same in the index and in every chunk, so that the page notices when an import replaced the files after it loaded the index.</summary>
    public static readonly string Stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public sealed record Raw(string Name, int From, int To, string[] Components, string[] MemberOf);

    /// <summary>
    /// An umbrella such as "(Holy Roman Empire)" covers members that are drawn separately.
    /// A parenthesized record with no members on the map at the time is drawn as an ordinary polity.
    /// </summary>
    public static bool[] FindUmbrellas(IReadOnlyList<Raw> records)
    {
        var byName = records.ToLookup(r => r.Name);
        var byGroup = records.SelectMany(r => r.MemberOf.Select(g => (Group: g, Record: r)))
            .ToLookup(x => x.Group, x => x.Record);
        return records.Select(r => r.Name.StartsWith('(')
            && r.Components.SelectMany(c => byName[c]).Concat(byGroup[r.Name])
                .Any(m => m.Name != r.Name && Timeline.Overlaps(r.From, r.To, m.From, m.To))).ToArray();
    }

    public static string DisplayName(string name) =>
        name.StartsWith('(') && name.EndsWith(')') ? name[1..^1] : name;

    public static void Run(string input, string ohmInput, string countryList, string dependencyList, string addedShapes, string drawnShapes, IReadOnlyList<string> tracedShapes, CommonsLicenses commons, string ocean, string lakes, string oldLakes, string modernBorders, string riverList, string riverLines,
        TreatyZones.Files treatyFiles, string treatyList, string treatyOwners, string treatyStates, string output)
    {
        var source = Sources.Cliopatria;
        Sources.Require(source);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(input));
        var features = doc.RootElement.GetProperty("features").EnumerateArray()
            .OrderBy(f => f.GetProperty("properties").GetProperty("FromYear").GetInt32()).ToArray();
        var props = features.Select(f => f.GetProperty("properties")).ToArray();
        int sourceLastYear = props.Max(p => p.GetProperty("ToYear").GetInt32());
        var raw = props.Select(p => new Raw(Text(p, "Name"), p.GetProperty("FromYear").GetInt32(),
            Timeline.Continue(p.GetProperty("ToYear").GetInt32(), sourceLastYear), Split(p, "Components"), Split(p, "MemberOf"))).ToArray();
        var umbrella = FindUmbrellas(raw);

        var shapes = new (Envelope Box, Coordinate Label)[features.Length];
        var geometries = new Geometry[features.Length];
        Parallel.For(0, features.Length, i =>
        {
            var g = geometries[i] = GeoJson.ToGeometry(features[i].GetProperty("geometry"));
            shapes[i] = (g.EnvelopeInternal, GeoJson.LabelPoint(g));
        });
        var modernLines = BorderSnapper.ReadLines(modernBorders);
        var rivers = RiverBorders.ReadList(File.ReadLines(riverList));
        var (onRivers, riverPoints, riversOf) = RiverBorders.Fit(geometries, raw.Select(r => (r.From, r.To)).ToList(), rivers, RiverBorders.Trace(rivers, BorderSnapper.ReadLines(riverLines)));
        var snapped = new BorderSnapper(modernLines).Snap(onRivers, riverPoints);
        var land = raw.Select((r, i) => new CoastFitter.Shape(snapped[i], r.From, r.To, shapes[i].Label)).ToArray();
        var fitted = CoastFitter.Extend(land, [.. ReadOcean(ocean), .. ReadLakes(lakes)]);
        var dated = DatedLake.Read(oldLakes);
        fitted = DatedLake.ExtendToOldShores(land.Select((s, i) => s with { Geometry = fitted[i] }).ToArray(), dated);
        fitted = DatedLake.FillDriedBeds(land.Select((s, i) => s with { Geometry = fitted[i] }).ToArray(), dated, modernLines);

        int firstYear = raw.Min(r => r.From), lastYear = raw.Max(r => r.To);
        var ohm = OhmImporter.ReadBorders(ohmInput, commons, firstYear, lastYear);

        // A country keeps its color when its government or name changes.
        var countries = Countries.Read(File.ReadLines(countryList));
        var dependencies = Dependencies.Read(File.ReadLines(dependencyList));
        var known = raw.Select(r => DisplayName(r.Name)).Concat(ohm.Shapes.Select(s => s.Name)).ToHashSet();
        var listedShapes = AddedShapes.Read(File.ReadLines(addedShapes)).ToLookup(Outlines.IsOutline);
        var filled = listedShapes[false].ToList();
        using var provinces = JsonDocument.Parse(File.ReadAllBytes(treatyFiles.States));
        var ohmProvinces = AddedShapes.MissingFrom(ohm.Shapes, filled) is { Count: > 0 } missing
            ? OhmImporter.ReadBorders(ohmInput, commons, firstYear, lastYear, provinces: true).Shapes.Where(s => missing.Any(m => m.Name == s.Name && s.From <= m.Year && m.Year <= s.To)).ToList() : [];
        var extraShapes = ohm.Shapes.Concat(ohmProvinces).Select(s => new AddedShapes.Detailed(s.Name, s.From, s.To, s.Geometry, s.Relation))
            .Concat(AddedShapes.ReadDrawn(File.ReadLines(drawnShapes))).Concat(tracedShapes.SelectMany(file =>
            {
                using var traced = JsonDocument.Parse(File.ReadAllBytes(file));
                return AddedShapes.ReadTraced(traced, Sources.TracedFrom(Path.GetFileNameWithoutExtension(file)).Url);
            })).Concat(AddedShapes.ReadProvinces(provinces, filled)).ToList();
        var added = TreatyBorders.ReadStates(File.ReadLines(treatyStates));
        var inSource = raw.Select(r => DisplayName(r.Name)).Concat(added.Select(a => a.Name)).ToHashSet();
        var newLands = filled.Where(f => f.Land != AddedShapes.Nobody && !inSource.Contains(f.Land)).DistinctBy(f => f.Land).ToList(); // neither in Cliopatria in any year nor in the treaty list
        known.UnionWith(newLands.Select(f => f.Land));
        if (countries.States.Concat(dependencies.Select(d => d.Overlord)).FirstOrDefault(s => !known.Contains(s)) is { } nobody)
            throw new InvalidDataException($"countries.csv or dependencies.csv: there is no state named {nobody}.");
        string Country(string name) => countries.Of(DisplayName(name));
        // The states of OpenHistoricalMap are not drawn as such, but they still count as neighbors when the colors are chosen. Without them, the colors of the whole map would change.
        // A state is the same in both sources by the list, then by Wikidata id and then by name.
        var listed = countries.States.Except(countries.OnlyRecolored).ToHashSet();
        var keys = raw.Select(r => Country(r.Name)).Distinct().Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        // Several records can have the same id, such as a state before and after it became independent.
        var byWikidata = raw.Select((r, i) => (Record: r, Id: Text(props[i], "Wikidata"))).Where(x => x.Id != "").ToLookup(x => x.Id, x => x.Record);
        var ohmKeys = ohm.Shapes.Select(s =>
        {
            var same = listed.Contains(s.Name) ? null : byWikidata[s.Wikidata].OrderByDescending(r => DisplayName(r.Name) == s.Name)
                .ThenByDescending(r => Math.Min(r.To, s.To) - Math.Max(r.From, s.From)).FirstOrDefault();
            if (same is not null) return keys[Country(same.Name)];
            string country = countries.Of(s.Name);
            if (!keys.TryGetValue(country, out int key)) keys[country] = key = keys.Count;
            return key;
        }).ToArray();
        foreach (var f in newLands) keys.TryAdd(countries.Of(f.Land), keys.Count);
        var areas = raw.Select((r, i) => new Palette.Area(keys[Country(r.Name)], r.From, r.To,
                shapes[i].Box.MinX, shapes[i].Box.MinY, shapes[i].Box.MaxX, shapes[i].Box.MaxY))
            .Concat(ohm.Shapes.Select((s, i) => (Box: s.Geometry.EnvelopeInternal, Shape: s, Key: ohmKeys[i]))
                .Select(x => new Palette.Area(x.Key, x.Shape.From, x.Shape.To, x.Box.MinX, x.Box.MinY, x.Box.MaxX, x.Box.MaxY)))
            .Concat(from f in newLands
                    where !countries.Aside.Contains(countries.Of(f.Land))
                    let term = f.Shape[0]
                    let box = term.Box ?? extraShapes.Find(s => (term.State == s.Name || term.State == $"ohm:{s.Name}") && s.From <= term.Year && term.Year <= s.To)?.Geometry.EnvelopeInternal ?? shapes[Array.FindIndex(raw, r => DisplayName(r.Name) == term.State && r.From <= term.Year && term.Year <= r.To)].Box
                    select new Palette.Area(keys[countries.Of(f.Land)], f.From, f.To, box.MinX, box.MinY, box.MaxX, box.MaxY));
        var colors = Palette.Assign(keys.Count, areas.ToArray(), countries.Colors.ToDictionary(c => keys[c.Key], c => c.Value),
            dependencies.Where(d => keys.ContainsKey(countries.Of(d.Land))).Select(d => (keys[countries.Of(d.Land)], keys[countries.Of(d.Overlord)])).Distinct().ToArray(),
            late: countries.LateColors.ToDictionary(c => keys[c.Key], c => c.Value));
        // North America since 1783 follows the treaties instead of settlement and forts.
        Sources.Require(Sources.Treaties);
        Sources.Require(Sources.Watersheds);
        Sources.Require(Sources.Etopo);
        Sources.Require(Sources.Shepherd);
        Sources.Require(Sources.HolyLand);
        Sources.Require(Sources.EmpireMaps);
        var treaties = TreatyBorders.ReadTreaties(File.ReadLines(treatyList));
        var holdings = TreatyBorders.ReadOwners(File.ReadLines(treatyOwners), treaties, added);
        var members = TreatyBorders.Members(raw);
        var landArea = new LandArea([.. ReadOcean(ocean), .. ReadLakes(lakes)]);
        var byTreaty = TreatyBorders.Apply(raw.Select((r, i) => new TreatyBorders.State(r.Name, r.From, r.To, fitted[i], umbrella[i] ? members[i] : null)).ToList(),
                TreatyZones.Build(treatyFiles), holdings, landArea.Km2, added);
        added.AddRange(newLands.Select(f => new TreatyBorders.Added(f.Land, colors[keys[countries.Of(f.Land)]], f.Wikipedia, f.Wikidata, Timeline.LastShown)));
        bool IsUmbrella(TreatyBorders.Piece p) => p.Index >= 0 && umbrella[p.Index];
        var states = byTreaty.Where(p => !IsUmbrella(p)).ToList();
        var landsNow = AddedShapes.Apply(states, filled, landArea.Km2, i => props[i].GetProperty("Area").GetDouble(),
                extraShapes);
        // The outlines of empires and leagues have to follow, or their dashed line runs through the land of a neighbor.
        bool? InUmbrella(TreatyBorders.Piece u, string land, int year)
        {
            var inside = members[u.Index];
            if (land == u.Name || inside.Contains(land)) return true;
            return dependencies.Any(d => d.Land == land && d.From <= year && year <= d.To && (d.Overlord == u.Name || inside.Contains(d.Overlord))) ? null : false;
        }
        var whole = landsNow
            .Concat(AddedShapes.FitUmbrellas(byTreaty.Where(IsUmbrella).ToList(), states, landsNow, InUmbrella, landArea.Km2,
                (land, year) => dependencies.Any(d => d.Land == land && d.Class == "vassal" && d.From <= year && year <= d.To)))
            .OrderBy(p => p.From).ThenBy(p => p.Index < 0 ? int.MaxValue : p.Index);
        var split = Dependencies.Split(whole, dependencies, p => !IsUmbrella(p));
        // From 1260 on the source has the members of the Holy Roman Empire, and its outline is made from them.
        const string Empire = "Holy Roman Empire";
        const int FirstMembers = 1260, LastMembers = 1806;
        bool IsEmpire(TreatyBorders.Piece p) => IsUmbrella(p) && DisplayName(p.Name) == Empire && p.From >= FirstMembers && p.To <= LastMembers;
        var old = split.Where(p => IsEmpire(p.Piece)).Select(p => p.Piece).ToList();
        var outlines = Outlines.Build(Empire, FirstMembers, LastMembers, split.Where(p => !IsUmbrella(p.Piece)).ToList(), dependencies, listedShapes[true].ToList(), l => AddedShapes.Build(l, states, extraShapes).Shape)
            .Select(o => old.MinBy(p => Math.Abs(p.From - o.From))! with { From = o.From, To = o.To, Geometry = o.Geometry, Treaties = [] })
            .Select(p => p with { AddedKm2 = landArea.Km2(p.Geometry) - props[p.Index].GetProperty("Area").GetDouble() });
        var parts = split.Where(p => !IsEmpire(p.Piece)).Concat(outlines.Select(p => new Dependencies.Part(p, -1)))
            .OrderBy(p => p.Piece.From).ToArray(); // keeps the order of pieces with the same first year
        var pieces = parts.Select(p => p.Piece).ToArray();
        foreach (var (line, i) in dependencies.Select((l, i) => (l, i)))
            if (Dependencies.Missing(line, parts.Where(p => p.Line == i).Select(p => (p.Piece.From, p.Piece.To))) is { Count: > 0 } gaps)
                Console.WriteLine($"  {line.Land} has no shape in {string.Join(", ", gaps)}");

        var borrowed = ohm.Shapes.Concat(ohmProvinces).DistinctBy(s => s.Relation).Where(s => pieces.Any(p => p.Detailed.Contains(s.Relation))).ToList();
        var borders = pieces.Select((p, id) =>
        {
            // A state that the source does not have in these years is described by its own record of other years, if there is one.
            int i = p.Index >= 0 ? p.Index : Array.FindIndex(raw, r => r.Name == p.Name);
            // The Commonwealth is a league of independent states. The source uses its name from 2000 on for the United Kingdom and its overseas territories.
            string name = DisplayName(p.Name);
            if (name == "Commonwealth of Nations") (name, i) = ("United Kingdom", Array.FindIndex(raw, r => r.Name == "United Kingdom" && r.To >= p.To));
            // The Empire began when Otto was crowned in 962. The source gives its name to the outline of the kingdom since 922.
            if (IsUmbrella(p) && name == Empire && p.From is >= 911 and < 962) (name, i) = ("Kingdom of Germany", Array.FindIndex(raw, r => r.Name == "Kingdom of Germany" && r.To >= p.To));
            var own = i < 0 ? added.FirstOrDefault(a => a.Name == p.Name) : null;
            bool made = p.Index < 0, changed = p.Treaties is not null;
            var label = changed ? GeoJson.LabelPoint(p.Geometry) : shapes[i].Label;
            double km2 = (made ? 0 : props[p.Index].GetProperty("Area").GetDouble()) + p.AddedKm2;
            if (km2 <= 0) km2 = landArea.Km2(p.Geometry); // the little that is left when most of a land became states of their own
            var by = made && p.Treaties is { Length: > 0 } ? Sources.Treaties : source;
            return new Border(id, countries.Shown(name), p.From, p.To, IsUmbrella(p),
            own is not null ? own.Color : i < 0 ? TreatyBorders.OpenColor : colors[keys[countries.Of(name)]],
            [Math.Round(label.X, 3), Math.Round(label.Y, 3)],
            Math.Round(km2),
            own?.Wikipedia ?? (i < 0 ? "" : Text(props[i], "Wikipedia")), own?.Wikidata ?? (i < 0 ? "" : Text(props[i], "Wikidata")), id / ChunkSize,
            by.Id, by.Version, by.License,
            made ? null : riversOf[i].Where(n => rivers[n].From <= p.To && rivers[n].To >= p.From).ToArray() is { Length: > 0 } list ? list : null,
            p.Treaties?.Where(t => treaties[t].Url != "").ToArray() is { Length: > 0 } some ? some : null,
            parts[id].Line is >= 0 and var line ? line : null,
            p.Detailed.Length > 0 ? p.Detailed.Select(r => borrowed.FindIndex(s => s.Relation == r)).ToArray() : null, p.Drawn is null ? null : Sources.DrawnFrom(p.Drawn)?.Id ?? Sources.ByHand, p.Provinces);
        }).ToArray();

        // Listed lands also get a shape that ends at the shore, for the band, and the borders they share with their overlord or its other lands.
        var seaTree = new STRtree<Polygon>();
        foreach (var piece in ReadOcean(ocean).Concat(ReadLakes(lakes))) seaTree.Insert(piece.EnvelopeInternal, piece);
        seaTree.Build();
        bool Merges(int id) => parts[id].Line >= 0 && !Dependencies.KeepsColor(dependencies[parts[id].Line].Class);
        string Owner(int id) => countries.Of(Merges(id) ? dependencies[parts[id].Line].Overlord : DisplayName(pieces[id].Name));
        // The same two shapes are neighbors in many records, so each shape is cleaned once and each pair is compared once.
        var numbers = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var number = pieces.Select(p => numbers.TryAdd(p.Geometry, numbers.Count) ? numbers.Count - 1 : numbers[p.Geometry]).ToArray();
        var clean = new ConcurrentDictionary<int, Lazy<Geometry>>();
        Geometry Clean(int id) => clean.GetOrAdd(number[id], _ => new(() => Shapes.Clean(pieces[id].Geometry))).Value;
        var shared = new ConcurrentDictionary<(int, int), Lazy<Geometry>>();
        var shores = new ConcurrentDictionary<int, Lazy<Geometry>>();
        var under = Enumerable.Range(0, pieces.Length).Where(id => parts[id].Line >= 0).ToList();
        var extra = Partitioner.Create(under, EnumerablePartitionerOptions.NoBuffering).AsParallel().SelectMany(id =>
        {
            var shapes = new List<(int Id, string Name, Geometry Geometry)>();
            if (Dependencies.HasBand(dependencies[parts[id].Line].Class)) shapes.Add((id, $"{id}-shore", shores.GetOrAdd(number[id], _ => new(() => Dependencies.ToShore(pieces[id].Geometry, seaTree))).Value));
            if (Merges(id))
                for (int other = 0; other < pieces.Length; other++)
                    if (other != id && !borders[other].Umbrella && Timeline.Overlaps(pieces[id].From, pieces[id].To, pieces[other].From, pieces[other].To)
                        && !(Merges(other) && other < id) && Owner(id) == Owner(other) && pieces[id].Geometry.EnvelopeInternal.Intersects(pieces[other].Geometry.EnvelopeInternal)
                        && shared.GetOrAdd((number[id], number[other]), _ => new(() => Dependencies.Shared(Clean(id), Clean(other)))).Value is { IsEmpty: false } line)
                        shapes.Add((id, $"{id}-{other}", line));
            return shapes;
        }).OrderBy(s => s.Id).ToLookup(s => s.Id / ChunkSize);

        Directory.CreateDirectory(output);
        int chunks = (pieces.Length + ChunkSize - 1) / ChunkSize;
        Parallel.For(0, chunks, c =>
        {
            using var file = File.Create(Path.Combine(output, $"{c}.json"));
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            w.WriteString("import", Stamp);
            for (int i = c * ChunkSize; i < Math.Min(pieces.Length, (c + 1) * ChunkSize); i++)
            {
                w.WritePropertyName(i.ToString());
                var geometry = pieces[i].Geometry;
                int index = pieces[i].Index;
                if (index >= 0 && geometry == geometries[index]) GeoJson.WriteRounded(w, features[index].GetProperty("geometry"));
                else GeoJson.Write(w, Shapes.Areas(geometry), GeoJson.Decimals);
            }
            foreach (var (_, name, geometry) in extra[c])
            {
                w.WritePropertyName(name);
                GeoJson.Write(w, geometry, GeoJson.Decimals);
            }
            w.WriteEndObject();
        });
        RemoveOldChunks(output, chunks);
        File.WriteAllBytes(Path.Combine(output, "index.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            Import = Stamp,
            FirstYear = firstYear,
            LastYear = lastYear,
            SourceLastYear = sourceLastYear,
            ChangeYears = Timeline.ChangeYears(pieces.Select(p => (p.From, p.To))),
            Rivers = rivers.Select(r => new { r.Name, r.From, r.To, r.Citation, r.Url }),
            Treaties = treaties.Select(t => new { t.Name, t.Note, t.Url }),
            Dependencies = dependencies.Select(d => new { Overlord = countries.Shown(d.Overlord), Color = colors[keys[countries.Of(d.Overlord)]], d.Class, d.From, d.To, d.Note, d.Citation, d.Url }),
            Detailed = borrowed.Select(s => new { s.Name, Record = $"relation/{s.Relation}", s.License, s.Upstream }),
            DetailedCredits = borrowed.SelectMany(s => s.Credits).Distinct().Order(),
            Borders = borders,
        }, Json));
        File.WriteAllBytes(Path.Combine(output, "refused.json"), JsonSerializer.SerializeToUtf8Bytes(ohm.Refused, Json));
        Console.WriteLine($"openhistoricalmap borders: {ohm.Shapes.Count} usable, {borrowed.Count} used for shapes, {ohm.Refused.Count} refused");
        foreach (var g in ohm.Refused.GroupBy(r => r.Reason).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Count()} refused: {g.Key}");
        Console.WriteLine($"borders: {borders.Length} records, {umbrella.Count(u => u)} umbrellas, {chunks} chunks, {onRivers.Where((g, i) => g != geometries[i]).Count()} moved onto listed rivers, {snapped.Where((g, i) => g != onRivers[i]).Count()} aligned with modern borders, {fitted.Where((g, i) => g != snapped[i]).Count()} extended to the coast, {pieces.Count(p => p.Treaties is not null)} with borders by treaty, {parts.Count(p => p.Line >= 0)} under an overlord");
    }

    /// <summary>Removes the numbered files that an earlier import with more records left behind.</summary>
    public static void RemoveOldChunks(string folder, int chunks)
    {
        foreach (string file in Directory.GetFiles(folder, "*.json"))
            if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int number) && number >= chunks) File.Delete(file);
    }

    public static List<Polygon> ReadOcean(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.GetProperty("features").EnumerateArray().SelectMany(f => OceanCutter.Cut(GeoJson.ToGeometry(f.GetProperty("geometry")))).ToList();
    }

    /// <summary>Lakes the size of Lake St. Clair and larger. Reservoirs are left out, because most of history never had them.</summary>
    public static List<Polygon> ReadLakes(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.GetProperty("features").EnumerateArray()
            .Where(f => !GeoJson.IsEmpty(f.GetProperty("geometry")) && Text(f.GetProperty("properties"), "featurecla") != "Reservoir")
            .Select(f => NetTopologySuite.Geometries.Utilities.GeometryFixer.Fix(GeoJson.ToGeometry(f.GetProperty("geometry"))))
            .Where(g => g.Area * Math.Cos(g.Centroid.Y * Math.PI / 180) * 111.2 * 111.2 > 1000)
            .SelectMany(OceanCutter.Cut).ToList();
    }

    private static string Text(JsonElement p, string name) =>
        p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static string[] Split(JsonElement p, string name) =>
        Text(p, name).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
