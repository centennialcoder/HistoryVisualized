using System.Collections.Concurrent;
using NetTopologySuite.Geometries;

namespace HistoryVisualized.Import;

/// <summary>
/// Gives each zone of <see cref="TreatyZones"/> to the state that held it by treaty. Cliopatria draws North America as each power settled or
/// controlled it, with forts as small lozenges. Inside the zones, that is replaced; everything outside them stays as it is.
/// The lists are in data/treaties. A treaty counts from the first year in which it was in force on 1 July, like the borders of OpenHistoricalMap.
/// </summary>
public static class TreatyBorders
{
    public const int FirstYear = 1783;
    /// <summary>Areas that two states claimed or shared, and that no treaty had settled, are shown by themselves in this grey.</summary>
    public const string OpenColor = "#aaa79f";

    // The names of each state in Cliopatria. The first one that is on the map in a year gets the land.
    private static readonly Dictionary<string, string[]> Powers = new()
    {
        ["United States"] = ["United States of America"],
        ["Britain"] = ["British Colonial Empire"],
        ["Canada"] = ["Canada"],
        ["Spain"] = ["Spanish Empire", "First Spanish Republic", "Kingdom of Spain"],
        ["France"] = ["French Louisiana"],
        ["Mexico"] = ["First Mexican Empire", "Federated Republic of Mexico", "Centralist Republic of Mexico", "Second Federal Republic of Mexico", "Second Mexican Empire", "Mexico"],
        ["Russia"] = ["Russian Empire"],
        ["Texas"] = ["Republic of Texas"],
        ["Vermont"] = ["Vermont Republic"],
        ["Confederacy"] = ["Confederate States of America"],
        ["Cuba"] = ["Republic of Cuba"],
        ["Hawaii"] = ["Republic of Hawai'i"],
    };
    private const string Empire = "British Colonial Empire";
    private const string Nobody = "nobody", AsSource = "source";

    /// <summary>States without a treaty that did govern land here keep it as Cliopatria draws it, without its forts.</summary>
    private static readonly (string Name, int From, int To, double SmallestKm2)[] Unrecognized =
        [("Confederate States of America", 1861, 1865, 3000), ("California Republic", 1846, 1846, 0)]; // the Bear Flag revolt lasted from 14 June to 9 July 1846

    /// <summary>These zones only fill what the source leaves empty, so that states such as the Republic of the Rio Grande stay.</summary>
    private static readonly HashSet<string> OnlyGaps = ["mexico-north"];

    /// <summary>A state that the source does not have, or not in all its years, from data/treaties/states.csv.</summary>
    /// <param name="LastInEmpire">Until this year it is part of the British Empire.</param>
    public sealed record Added(string Name, string Color, string Wikipedia, string Wikidata, int LastInEmpire);
    public sealed record Treaty(string Id, string Name, string InForce, int FirstYear, string Note, string Url);
    public sealed record Holding(string Zone, int From, int To, string Owner, int Treaty);
    /// <param name="Members">For an umbrella such as "(British Empire)": the names of all states in it.</param>
    public sealed record State(string Name, int From, int To, Geometry Geometry, IReadOnlySet<string>? Members = null);
    /// <param name="Index">The state it comes from, or -1 for one that is not in the source at this time.</param>
    /// <param name="Treaties">Null where nothing changed.</param>
    public sealed record Piece(int Index, string Name, int From, int To, Geometry Geometry, int[]? Treaties, double AddedKm2)
    {
        /// <summary>The OpenHistoricalMap relations that its shape was made from, if any.</summary>
        public long[] Detailed { get; init; } = [];
        /// <summary>The address of the old atlas from which a part of its shape was drawn by hand, if any.</summary>
        public string? Drawn { get; init; }
        /// <summary>Whether a part of its shape is a province of today.</summary>
        public bool Provinces { get; init; }
    }

    private sealed record Area(string Key, Geometry Geometry, Lazy<double> LandKm2);

    public static List<Treaty> ReadTreaties(IEnumerable<string> lines) => lines.Skip(1).Where(l => l != "").Select(l =>
        CityTables.SplitCsv(l) is [var id, var name, var date, var note, var url] && OhmDate.IsValid(date) && (url == "" || url.StartsWith("https://"))
            ? new Treaty(id, name, date, OhmDate.FirstYear(date), note, url) : throw new InvalidDataException($"Bad line in treaties/treaties.csv: {l}")).ToList();

    public static List<Added> ReadStates(IEnumerable<string> lines) => lines.Skip(1).Where(l => l != "").Select(l =>
        CityTables.SplitCsv(l) is [var name, var color, var wikipedia, var wikidata, var last] && (color == "" || Palette.Colors.Contains(color))
            ? new Added(name, color, wikipedia, wikidata, last == "" ? Timeline.LastShown : int.Parse(last)) : throw new InvalidDataException($"Bad line in treaties/states.csv: {l}")).ToList();

    /// <summary>Who held each zone, from its first line until the next one, and the last one until today.</summary>
    public static List<Holding> ReadOwners(IEnumerable<string> lines, IReadOnlyList<Treaty> treaties, IReadOnlyList<Added> added)
    {
        var rows = lines.Skip(1).Where(l => l != "").Select(l =>
        {
            var c = CityTables.SplitCsv(l);
            int treaty = c.Length == 3 ? treaties.ToList().FindIndex(t => t.Id == c[1]) : -1;
            if (treaty < 0 || !(Powers.ContainsKey(c[2]) || c[2] is Nobody or AsSource || IsOpen(c[2]) || added.Any(a => a.Name == c[2]))) throw new InvalidDataException($"Bad line in treaties/owners.csv: {l}");
            return (Zone: c[0], Treaty: treaty, Owner: c[2], From: Math.Max(FirstYear, treaties[treaty].FirstYear));
        }).ToList();
        return rows.GroupBy(r => r.Zone).SelectMany(zone => zone.Select((r, i) =>
        {
            int to = zone.ElementAtOrDefault(i + 1) is { Zone: not null } next ? next.From - 1 : Timeline.LastShown;
            return to >= r.From ? new Holding(r.Zone, r.From, to, r.Owner, r.Treaty)
                : throw new InvalidDataException($"The lines of {r.Zone} in treaties/owners.csv are not in the order of their years.");
        })).ToList();
    }

    public static bool IsOpen(string owner) => owner.StartsWith("Disputed: ") || owner.StartsWith("Oregon Country") || owner.StartsWith("Cuba (");

    /// <summary>The states of the source and who is in them, also through a smaller umbrella.</summary>
    public static IReadOnlySet<string>[] Members(IReadOnlyList<BorderImporter.Raw> records)
    {
        var byName = records.Select((r, i) => (r, i)).ToLookup(x => x.r.Name, x => x.i);
        var byGroup = records.SelectMany((r, i) => r.MemberOf.Select(g => (Group: g, Index: i))).ToLookup(x => x.Group, x => x.Index);
        IReadOnlySet<string> Of(int umbrella)
        {
            var found = new HashSet<string>();
            var open = new Stack<int>([umbrella]);
            var seen = new HashSet<int> { umbrella };
            while (open.TryPop(out int i))
                foreach (int m in records[i].Components.SelectMany(c => byName[c]).Concat(byGroup[records[i].Name]))
                    if (Timeline.Overlaps(records[m].From, records[m].To, records[umbrella].From, records[umbrella].To) && seen.Add(m)) { found.Add(records[m].Name); open.Push(m); }
            return found;
        }
        return Enumerable.Range(0, records.Count).AsParallel().AsOrdered().Select(Of).ToArray();
    }

    /// <summary>Which state of the source holds a zone in a year.</summary>
    private static string NameOf(string owner, int year, IReadOnlyList<State> states)
    {
        if (!Powers.TryGetValue(owner, out var names)) return owner;
        return names.FirstOrDefault(n => states.Any(s => s.Members is null && s.Name == n && s.From <= year && year <= s.To)) ?? names[^1];
    }

    public static List<Piece> Apply(IReadOnlyList<State> states, IReadOnlyDictionary<string, Geometry> zones, IReadOnlyList<Holding> holdings, Func<Geometry, double> landKm2, IReadOnlyList<Added>? added = null)
    {
        if (holdings.FirstOrDefault(h => !zones.ContainsKey(h.Zone)) is { } lost) throw new InvalidDataException($"No zone named {lost.Zone} in treaties/zones.csv.");
        var active = holdings.Where(h => h.Owner != AsSource).ToList();
        var powers = Powers.Values.SelectMany(n => n).ToHashSet();
        var boxes = zones.Values.SelectMany(TreatyZones.Parts).Select(p => p.EnvelopeInternal).ToList();
        var early = Enumerable.Range(0, states.Count).Where(i => states[i].To < FirstYear || !Touches(i)).ToHashSet();
        bool Touches(int i) => TreatyZones.Parts(states[i].Geometry).Any(p => boxes.Any(p.EnvelopeInternal.Intersects)) || powers.Contains(states[i].Name) || states[i].Members?.Overlaps(powers) == true;

        // Within one stretch of years nothing changes: neither who holds what, nor which states are on the map.
        var near = Enumerable.Range(0, states.Count).Where(i => !early.Contains(i)).ToList();
        var starts = holdings.SelectMany(h => new[] { h.From, h.To + 1 }).Concat(near.SelectMany(i => new[] { states[i].From, states[i].To + 1 }))
            .Concat((added ?? []).Select(a => a.LastInEmpire + 1)).Where(y => y <= Timeline.LastShown)
            .Concat(Unrecognized.SelectMany(u => new[] { u.From, u.To + 1 })).Append(FirstYear).Where(y => y >= FirstYear).Distinct().Order().ToList();
        // The same outlines return in many stretches, so each area is worked out once. Its name says what it is made of.
        var areas = new ConcurrentDictionary<string, Lazy<Area>>();
        Area Get(string key, Func<Geometry> make) => areas.GetOrAdd(key, _ => new Lazy<Area>(() => { var g = make(); return new Area(key, g, new Lazy<double>(() => landKm2(g))); })).Value;
        Area Zones(IEnumerable<Holding> list) { var names = list.Select(h => h.Zone).Order().ToList(); return Get("zones " + string.Join(' ', names), () => TreatyZones.Union(names.Select(n => zones[n]))); }
        Area Without(Area a, Area b) => b.Geometry.IsEmpty || !a.Geometry.EnvelopeInternal.Intersects(b.Geometry.EnvelopeInternal) ? a : Get($"({a.Key} - {b.Key})", () => TreatyZones.Minus(a.Geometry, b.Geometry));

        var perYears = new ConcurrentBag<(Piece Piece, string Key)>();
        Parallel.For(0, starts.Count, k =>
        {
            int from = starts[k], to = k + 1 < starts.Count ? starts[k + 1] - 1 : Timeline.LastShown;
            var now = active.Where(h => h.From <= from && h.To >= to).ToList();
            var here = near.Where(i => states[i].From <= from && states[i].To >= to).ToList();
            if (now.Count == 0 || here.Count == 0) return;
            var full = now.Where(h => !OnlyGaps.Contains(h.Zone)).ToList();
            var gaps = now.Except(full).ToList();
            var cleared = Zones(full);

            var gained = new Dictionary<string, (List<Area> Areas, HashSet<int> Treaties)>();
            (List<Area> Areas, HashSet<int> Treaties) Of(string name) => gained.TryGetValue(name, out var g) ? g : gained[name] = ([], []);
            // What states without a treaty hold comes first.
            var kept = new Dictionary<string, Area>();
            foreach (var u in Unrecognized.Where(u => u.From <= from && to <= u.To))
                foreach (int i in here.Where(i => states[i].Name == u.Name && states[i].Members is null))
                    kept[u.Name] = Get($"{i} in {cleared.Key}", () => Shapes.Areas(GeometryFactory.Default.CreateMultiPolygon(
                        TreatyZones.Parts(TreatyZones.And(states[i].Geometry, cleared.Geometry)).Where(p => TreatyZones.Km2(p) >= u.SmallestKm2).ToArray())));
            foreach (var h in full.Where(h => h.Owner != Nobody))
            {
                string name = NameOf(h.Owner, from, states);
                Of(name).Areas.Add(kept.Where(o => o.Key != name).Aggregate(Zones([h]), (area, o) => Without(area, o.Value)));
                Of(name).Treaties.Add(h.Treaty);
            }
            foreach (var (name, area) in kept)
                Of(name).Areas.Add(Without(area, Zones(full.Where(h => NameOf(h.Owner, from, states) == name))));
            foreach (var h in gaps)
            {
                var others = here.Where(i => states[i].Members is null && !powers.Contains(states[i].Name) && states[i].Geometry.EnvelopeInternal.Intersects(zones[h.Zone].EnvelopeInternal)).ToList();
                var taken = Get("states " + string.Join(' ', others), () => TreatyZones.Union(others.Select(i => TreatyZones.And(states[i].Geometry, zones[h.Zone]))));
                Of(NameOf(h.Owner, from, states)).Areas.Add(Without(Zones([h]), taken));
                Of(NameOf(h.Owner, from, states)).Treaties.Add(h.Treaty);
            }

            foreach (int i in here)
            {
                var s = states[i];
                var names = s.Members ?? new HashSet<string> { s.Name };
                if (s.Members?.Contains(Empire) == true) names = names.Concat((added ?? []).Where(a => from <= a.LastInEmpire).Select(a => a.Name)).ToHashSet();
                var mine = gained.Where(g => names.Contains(g.Key)).Select(g => g.Value).ToList();
                var clear = powers.Overlaps(names) ? Zones(now) : cleared; // a power has no other land in the zones where only gaps are filled
                var taken = !TreatyZones.Parts(s.Geometry).Any(p => boxes.Any(p.EnvelopeInternal.Intersects)) ? null : Get($"{i} and {clear.Key}", () => TreatyZones.And(s.Geometry, clear.Geometry));
                if (taken is { Geometry.IsEmpty: true }) taken = null;
                if (mine.Count == 0 && taken is null) continue;
                var parts = mine.SelectMany(m => m.Areas).OrderBy(a => a.Key).ToList();
                var result = Get($"{i} without {(taken is null ? "" : clear.Key)} with {string.Join(" + ", parts.Select(p => p.Key))}", () =>
                    TreatyZones.Union(parts.Select(p => p.Geometry).Append(taken is null ? Shapes.Clean(s.Geometry) : TreatyZones.Minus(s.Geometry, clear.Geometry))));
                perYears.Add((new Piece(i, s.Name, from, to, result.Geometry, mine.SelectMany(m => m.Treaties).Distinct().Order().ToArray(), parts.Sum(p => p.LandKm2.Value) - (taken?.LandKm2.Value ?? 0)), result.Key));
            }
            var present = here.Where(i => states[i].Members is null).Select(i => states[i].Name).ToHashSet();
            foreach (var (name, (own, treaties)) in gained.Where(g => !present.Contains(g.Key)))
            {
                var parts = own.OrderBy(a => a.Key).ToList();
                var result = Get("only " + string.Join(" + ", parts.Select(p => p.Key)), () => TreatyZones.Union(parts.Select(p => p.Geometry)));
                perYears.Add((new Piece(-1, name, from, to, result.Geometry, treaties.Order().ToArray(), parts.Sum(p => p.LandKm2.Value)), result.Key));
            }
        });

        // Join the stretches again where a state did not change.
        var pieces = new List<Piece>();
        var changed = perYears.OrderBy(p => p.Piece.From).ToLookup(p => (p.Piece.Index, p.Piece.Index < 0 ? p.Piece.Name : ""));
        foreach (var group in changed)
        {
            string? key = null;
            foreach (var p in group)
            {
                if (key == p.Key && pieces[^1].To + 1 == p.Piece.From && pieces[^1].Treaties!.SequenceEqual(p.Piece.Treaties!)) pieces[^1] = pieces[^1] with { To = p.Piece.To };
                else pieces.Add(p.Piece);
                key = p.Key;
            }
        }
        for (int i = 0; i < states.Count; i++)
        {
            var s = states[i];
            int from = s.From;
            foreach (var (p, _) in changed[(i, "")]) // the years in which nothing here applies
            {
                if (p.From > from) pieces.Add(new Piece(i, s.Name, from, Timeline.Previous(p.From), s.Geometry, null, 0));
                from = p.To + 1;
            }
            if (from <= s.To) pieces.Add(new Piece(i, s.Name, from, s.To, s.Geometry, null, 0));
        }
        return pieces.Where(p => !p.Geometry.IsEmpty).ToList();
    }
}
