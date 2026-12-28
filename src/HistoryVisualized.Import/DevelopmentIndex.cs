using System.Globalization;

namespace HistoryVisualized.Import;

/// <summary>
/// A development index of states after Ian Morris: energy, organization, war-making and information, up to 250 points each.
/// The rules and their reasons are in economic-layers-plan.md. A trait without figures stays a gap.
/// </summary>
public static class DevelopmentIndex
{
    /// <summary>A value with the lowest and the highest that it could reasonably be.</summary>
    public readonly record struct Band(double Value, double Low, double High)
    {
        public Band(double exact) : this(exact, exact, exact) { }
        public Band Times(Band b) => new(Value * b.Value, Low * b.Low, High * b.High);
        public Band Times(double b) => new(Value * b, Low * b, High * b);
        public Band Plus(Band b) => new(Value + b.Value, Low + b.Low, High + b.High);
        public Band Over(Band b) => new(Value / b.Value, Low / b.High, High / b.Low);
        public Band Power(double p) => new(Math.Pow(Value, p), Math.Pow(Low, p), Math.Pow(High, p));
        public Band AtMost(double top) => new(Math.Min(Value, top), Math.Min(Low, top), Math.Min(High, top));
    }

    /// <summary>What is known of a state in one year. Null means that no figure was found.</summary>
    public sealed record State(string Name, int Year, Band People, Band? Coal, Band? BigCityPercent, Band? LiteracyPercent, Band? Telegrams, Band? Telephones, Band? Army, Band? RevenuePounds, Band Era);

    public sealed record Score(string State, int Year, Band Energy, Band? Organization, Band? War, Band? Information, bool CoalKnown, bool TelegramsKnown)
    {
        public Band?[] Traits => [Energy, Organization, War, Information];
        public bool Complete => Traits.All(t => t is not null);
    }

    public const double Best = 250, KilocaloriesForBest = 230_000;
    public const int EraFactor = 2;
    // Food, fodder, wood, wind and water of a country without coal: about what Morris gives for the West in 1700 (32,000) and both cores in 1800 (36,000 and 38,000).
    public static readonly Band WithoutCoal = new(34_000, 25_000, 38_000);
    // Hard coal holds about 7,000 kilocalories a kilogram, poor coal less.
    public static readonly Band KilocaloriesPerTonne = new(7e6, 5.5e6, 7.5e6);
    // What a literate person counts for. Morris gives 1 for full skills and 0.5 for middling ones.
    public static readonly Band Skill = new(0.75, 0.5, 1);
    public const double WordOfMouth = 0.01, Telegraph = 0.05; // Morris's multipliers of 1800 and 1900
    public const double TelegramsPerPersonAtFullUse = 1.2, TelephonesPerPersonAtFullUse = 0.1; // provisional
    public const double WarPointsOfCore1900 = 5; // Morris's score of the West in 1900
    public static readonly string[] Core = ["Britain", "France", "Germany", "United States"];
    // The logarithmic score is 0 at these points: 4,000 kilocalories a day, and a hundredth of a point for the others.
    public static readonly double[] Floors = [4_000 / KilocaloriesForBest * Best, 0.01, 0.01, 0.01];

    /// <summary>The figure of a year; else at even growth between the figures around it; else the nearest one at most 15 years away.</summary>
    public static Band? At(IReadOnlyDictionary<int, Economy.Measurement>? figures, int year)
    {
        if (figures is null || figures.Count == 0) return null;
        Band Of(int y) => new(figures[y].Value, figures[y].Low ?? figures[y].Value, figures[y].High ?? figures[y].Value);
        if (figures.ContainsKey(year)) return Of(year);
        int[] before = [.. figures.Keys.Where(y => y < year)], after = [.. figures.Keys.Where(y => y > year)];
        if (before.Length > 0 && after.Length > 0)
        {
            int a = before.Max(), b = after.Min();
            double part = (year - a) / (double)(b - a);
            Band p = Of(a), q = Of(b);
            double Between(double x, double y) => x > 0 && y > 0 ? x * Math.Pow(y / x, part) : x + (y - x) * part;
            return new(Between(p.Value, q.Value), Between(p.Low, q.Low), Between(p.High, q.High));
        }
        int near = figures.Keys.MinBy(y => Math.Abs(y - year));
        return Math.Abs(near - year) <= 15 ? Of(near) : null;
    }

    public static Band KilocaloriesPerDay(State s) =>
        s.Coal is { } coal ? WithoutCoal.Plus(coal.Times(KilocaloriesPerTonne).Over(s.People).Times(1 / 365.25)) : WithoutCoal;

    /// <summary>How far telegraph and telephone had replaced word of mouth, as Morris's multiplier. It can pass that of 1900 where telephones are common.</summary>
    public static Band Reach(State s)
    {
        Band use = new(0);
        // Unknown telegrams count as none, but the high end allows for full use.
        if (s.Telegrams is not { } telegrams) use = use.Plus(new Band(0, 0, 1));
        else use = use.Plus(telegrams.Over(s.People).Times(1 / TelegramsPerPersonAtFullUse).AtMost(1));
        if (s.Telephones is { } telephones) use = use.Plus(telephones.Over(s.People).Times(1 / TelephonesPerPersonAtFullUse));
        return new Band(WordOfMouth).Plus(use.Times(Telegraph - WordOfMouth));
    }

    /// <summary>
    /// War-making before it is scaled: technology times the geometric mean of the army and of what keeps it going (energy and revenue).
    /// The mean makes a state of twice the size twice as strong, not four times.
    /// </summary>
    public static Band? WarRaw(State s, double eraFactor)
    {
        if (s.Army is not { } army || s.RevenuePounds is not { } revenue) return null;
        Band technology = new(Math.Pow(eraFactor, s.Era.Value), Math.Pow(eraFactor, s.Era.Low), Math.Pow(eraFactor, s.Era.High));
        Band staying = KilocaloriesPerDay(s).Times(s.People).Times(revenue).Power(0.5);
        return technology.Times(army.Times(staying).Power(0.5));
    }

    public static double Between(double from, double to, double part) => from * Math.Pow(to / from, part);
    private const double PartOf1900 = 10 / 23.0; // 1900 between 1890 and 1913

    /// <summary>The mean of the four core states in 1900, between 1890 and 1913.</summary>
    public static double CoreIn1900(Func<string, int, double> value) => Core.Average(c => Between(value(c, 1890), value(c, 1913), PartOf1900));

    public static List<Score> Compute(IReadOnlyList<State> states, double eraFactor = EraFactor)
    {
        State Find(string name, int year) => states.Single(s => s.Name == name && s.Year == year);
        double scale = WarPointsOfCore1900 / CoreIn1900((name, year) => WarRaw(Find(name, year), eraFactor)!.Value.Value);
        return [.. states.Select(s => new Score(s.Name, s.Year,
            KilocaloriesPerDay(s).Times(Best / KilocaloriesForBest),
            s.BigCityPercent?.Times(Best / 100),
            // The formula itself is a judgment, hence the extra factor of 1.5 either way.
            WarRaw(s, eraFactor)?.Times(new Band(1, 1 / 1.5, 1.5)).Times(scale),
            s.LiteracyPercent?.AtMost(100).Times(Skill).Times(Reach(s)),
            s.Coal is not null, s.Telegrams is not null))];
    }

    /// <summary>The same points on a scale on which each tenfold rise counts the same.</summary>
    public static Band Logarithmic(Band points, int trait)
    {
        double On(double x) => x <= Floors[trait] ? 0 : Best * Math.Log(x / Floors[trait]) / Math.Log(Best / Floors[trait]);
        return new(On(points.Value), On(points.Low), On(points.High));
    }

    /// <summary>
    /// The sum of the traits. Errors are taken as independent. With a trait missing there is no logarithmic total; the linear one is the sum of
    /// the others, and its high end allows for the best score that any state had for that trait in that year.
    /// </summary>
    public static Band? Total(Score score, IReadOnlyList<Score> all, bool logarithmic)
    {
        if (logarithmic && !score.Complete) return null;
        double value = 0, below = 0, above = 0, missing = 0;
        for (int i = 0; i < 4; i++)
        {
            if (score.Traits[i] is not { } trait) { missing += all.Where(o => o.Year == score.Year).Max(o => o.Traits[i]?.Value ?? 0); continue; }
            Band points = logarithmic ? Logarithmic(trait, i) : trait;
            value += points.Value;
            below += Math.Pow(points.Value - points.Low, 2);
            above += Math.Pow(points.High - points.Value, 2);
        }
        return new(value, value - Math.Sqrt(below), value + Math.Sqrt(above) + missing);
    }

    public const string StateHeader = "state,year,territories,before,border,border year,cities left out,cities low,cities high,era,era low,era high,note";
    private sealed record Row(string State, int Year, string[] Territories, string Before, string Border, int BorderYear, string[] LeftOut, double CitiesLow, double CitiesHigh, Band Era);

    private static void Save(string file, IEnumerable<string> lines) => File.WriteAllText(file, string.Join('\n', lines) + "\n", new System.Text.UTF8Encoding(false));
    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    private static string Text(double? value, string format = "0.###") => value?.ToString(format, CultureInfo.InvariantCulture) ?? "";

    private static List<Row> ReadRows(string folder)
    {
        string[] lines = File.ReadAllLines(Path.Combine(folder, "index-states.csv"));
        if (lines[0] != StateHeader) throw new InvalidDataException($"The first line must be: {StateHeader}");
        return [.. lines.Skip(1).Select(l => (string[])[.. CityTables.SplitCsv(l)]).Select(f => new Row(f[0], int.Parse(f[1], CultureInfo.InvariantCulture), f[2].Split(';'), f[3], f[4],
            int.Parse(f[5], CultureInfo.InvariantCulture), f[6].Split(';', StringSplitOptions.RemoveEmptyEntries), Number(f[7]), Number(f[8]), new(Number(f[9]), Number(f[10]), Number(f[11]))))];
    }

    /// <summary>Works out the shares in big cities from the map's own cities and borders, and writes them to figures/city-share.csv.</summary>
    public static void WriteCityShares(string folder, string webData)
    {
        var rows = ReadRows(folder);
        var figures = ReadFigures(folder);
        var cities = CityShares.ReadCities(Path.Combine(webData, "cities", "populations.csv"));
        var outlines = rows.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(r => CityShares.Outlines(Path.Combine(webData, "borders"), r.Border, r.BorderYear)).ToList();
        var shares = rows.Select((r, i) =>
        {
            var neighbors = outlines.Where((_, j) => j != i && rows[j].Year == r.Year).ToList();
            var big = CityShares.BigCities(cities, r.Year, outlines[i], neighbors).Where(c => !r.LeftOut.Contains(c.City.Name)).ToList();
            double share = 100 * big.Sum(c => c.People) / Sum(figures, "state-population", r.Territories, r.Year)!.Value.Value;
            return new Economy.Measurement(r.Territories[0], r.Year, Math.Round(share, 2), Math.Round(share * r.CitiesLow, 2), Math.Round(share * r.CitiesHigh, 2), "estimate", ["city-table"],
                Note: $"{big.Count} cities; the largest: {string.Join(", ", big.Take(3).Select(c => c.City.Name.Split(',')[0]))}");
        });
        Save(Path.Combine(folder, "figures", "city-share.csv"), Economy.Write(shares));
    }

    private static Dictionary<(string Measure, string Territory), Dictionary<int, Economy.Measurement>> ReadFigures(string folder)
    {
        var citations = Economy.ReadAllCitations(folder);
        var territories = File.ReadLines(Path.Combine(folder, "territories.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)[0]).ToHashSet();
        var found = new Dictionary<(string, string), Dictionary<int, Economy.Measurement>>();
        foreach (string measure in new[] { "state-population", "population", "coal-use", "telegrams", "telephones", "literacy", "armed-forces", "state-revenue", "city-share" })
        {
            string file = Path.Combine(folder, "figures", measure + ".csv");
            if (!File.Exists(file)) continue;
            // The states of the index that have no census use the figure of the country of today.
            foreach (var group in Economy.ReadFigures(File.ReadLines(file), citations, territories).GroupBy(f => f.Territory))
                found.Add((measure == "population" ? "state-population" : measure, group.Key), group.ToDictionary(f => f.Year));
        }
        return found;
    }

    /// <summary>The first territory stands for the whole state, any others are its parts and are added up where the whole has no figure.</summary>
    private static Band? Sum(Dictionary<(string, string), Dictionary<int, Economy.Measurement>> figures, string measure, string[] territories, int year)
    {
        if (At(figures.GetValueOrDefault((measure, territories[0])), year) is { } whole) return whole;
        Band[] parts = [.. territories.Skip(1).Select(t => At(figures.GetValueOrDefault((measure, t)), year)).OfType<Band>()];
        return parts.Length == 0 ? null : parts.Aggregate((a, b) => a.Plus(b));
    }

    public static List<State> ReadStates(string folder)
    {
        var figures = ReadFigures(folder);
        var rates = File.ReadLines(Path.Combine(folder, "exchange-rates.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)).ToDictionary(f => (f[0], int.Parse(f[1], CultureInfo.InvariantCulture)), f => Number(f[2]));
        // Budgets are turned into pounds one by one, because a currency can change between two years.
        foreach (var key in figures.Keys.Where(k => k.Measure == "state-revenue").ToList())
            figures[key] = figures[key].ToDictionary(p => p.Key, p =>
            {
                double rate = p.Value.Unit == "pounds sterling" ? 1 : rates.TryGetValue((p.Value.Unit, p.Key), out double r) ? r : 0;
                return p.Value with { Value = rate == 0 ? 0 : p.Value.Value / rate, Low = rate == 0 ? 0 : p.Value.Low / rate, High = rate == 0 ? 0 : p.Value.High / rate };
            }).Where(p => p.Value.Value > 0).ToDictionary();

        Band? Literacy(Row r)
        {
            string[] parts = figures.ContainsKey(("literacy", r.Territories[0])) ? r.Territories[..1] : r.Territories[1..];
            var known = parts.Select(t => (People: At(figures.GetValueOrDefault(("state-population", t)), r.Year), Literacy: At(figures.GetValueOrDefault(("literacy", t)), r.Year))).Where(p => p.People is not null && p.Literacy is not null).ToList();
            if (known.Count == 0 && parts.Length == 1 && At(figures.GetValueOrDefault(("literacy", parts[0])), r.Year) is { } alone) return alone;
            if (known.Count > 0) return known.Select(p => p.Literacy!.Value.Times(p.People!.Value.Value)).Aggregate((a, b) => a.Plus(b)).Times(1 / known.Sum(p => p.People!.Value.Value));
            // Where everyone could read already, nobody went on counting.
            return figures.GetValueOrDefault(("literacy", r.Before))?.MaxBy(p => p.Key).Value is { Value: >= 98 } last ? new(last.Value) : null;
        }

        // A state that had reached full use of the telegraph is taken to have kept it, where later counts were not found.
        Band? Telegrams(Row r, Band people) => Sum(figures, "telegrams", r.Territories, r.Year) is { } found ? found :
            figures.GetValueOrDefault(("telegrams", r.Territories[0]))?.Where(p => p.Key < r.Year).Select(p => p.Value).MaxBy(f => f.Year) is { } last
            && At(figures.GetValueOrDefault(("state-population", r.Territories[0])), last.Year) is { } then && last.Value / then.Value >= TelegramsPerPersonAtFullUse ? people.Times(TelegramsPerPersonAtFullUse) : null;

        return [.. ReadRows(folder).Select(r => (r, People: Sum(figures, "state-population", r.Territories, r.Year)!.Value)).Select(x => new State(x.r.State, x.r.Year, x.People, Sum(figures, "coal-use", x.r.Territories, x.r.Year),
            At(figures.GetValueOrDefault(("city-share", x.r.Territories[0])), x.r.Year), Literacy(x.r), Telegrams(x.r, x.People), Sum(figures, "telephones", x.r.Territories, x.r.Year),
            Sum(figures, "armed-forces", x.r.Territories, x.r.Year), Sum(figures, "state-revenue", x.r.Territories, x.r.Year), x.r.Era))];
    }

    public const string Header = "state,year,trait,points,low,high,log points,log low,log high,note";

    /// <summary>Writes index.csv (scores), index-war.csv (the parts of war-making) index-check.csv (against Morris in 1900), and the figures of index-chart.html.</summary>
    public static void Run(string folder, string webData)
    {
        WriteCityShares(folder, webData);
        var states = ReadStates(folder);
        var scores = Compute(states);
        string[] names = ["energy", "organization", "war-making", "information"];
        var lines = new List<string> { Header };
        foreach (var s in scores)
        {
            string Line(string trait, Band? p, Band? l, string note) => $"{s.State},{s.Year},{trait},{Text(p?.Value)},{Text(p?.Low)},{Text(p?.High)},{Text(l?.Value, "0.#")},{Text(l?.Low, "0.#")},{Text(l?.High, "0.#")},{note}";
            for (int i = 0; i < 4; i++) lines.Add(Line(names[i], s.Traits[i], s.Traits[i] is { } t ? Logarithmic(t, i) : null, s.Traits[i] is null ? "no figures" : i == 0 && !s.CoalKnown ? "coal unknown and left out" : i == 3 && !s.TelegramsKnown ? "telegrams unknown and counted as none" : ""));
            lines.Add(Line("total", Total(s, scores, false), Total(s, scores, true), s.Complete ? "" : "a trait is missing"));
        }
        Save(Path.Combine(folder, "index.csv"), lines);

        var other = new[] { 1.5, 2, 3 }.Select(f => Compute(states, f)).ToList();
        Save(Path.Combine(folder, "index-war.csv"), states.Select((s, i) => string.Join(',', s.Name, s.Year, Text(s.Era.Value), Text(s.Army?.Value, "0"), Text(KilocaloriesPerDay(s).Value * s.People.Value / 1e9, "0"), Text(s.RevenuePounds?.Value / 1e6, "0.#"),
            Text(other[0][i].War?.Value), Text(other[1][i].War?.Value), Text(other[2][i].War?.Value))).Prepend("state,year,era,army,energy (billion kilocalories a day),revenue (million gold pounds),points at factor 1.5,points at factor 2,points at factor 3"));

        double Points(string name, int year, int trait) => scores.Single(s => s.State == name && s.Year == year).Traits[trait]!.Value.Value;
        double[] core = [.. Enumerable.Range(0, 4).Select(i => CoreIn1900((n, y) => Points(n, y, i)))], japan = [.. Enumerable.Range(0, 4).Select(i => Between(Points("Japan", 1890, i), Points("Japan", 1913, i), PartOf1900))];
        var morris = File.ReadLines(Path.Combine(folder, "morris-scores.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)).ToDictionary(f => (f[0], f[1], f[2]), f => f[3]);
        Save(Path.Combine(folder, "index-check.csv"), new[] { ("West", "mean of Britain; France; Germany; United States", core), ("East", "Japan", japan) }.SelectMany(p =>
            names.Append("total").Select((n, i) => $"{p.Item1},{p.Item2},{n},{Text(i < 4 ? p.Item3[i] : p.Item3.Sum(), "0.##")},{morris[(p.Item1, "1900", n)]}")).Prepend("region,our states,trait,ours in 1900,Morris in 1900"));

        static double[]? Points3(Band? b) => b is { } x ? [.. new[] { x.Value, x.Low, x.High }.Select(v => Math.Round(v, 3))] : null;
        string json = System.Text.Json.JsonSerializer.Serialize(new
        {
            scores = scores.Select(s => new
            {
                state = s.State, year = s.Year, complete = s.Complete,
                traits = s.Traits.Select((t, i) => new { points = Points3(t), log = Points3(t is { } b ? Logarithmic(b, i) : null) }),
                total = new { points = Points3(Total(s, scores, false)), log = Points3(Total(s, scores, true)) },
            }),
            check = new[] { ("West", core), ("East", japan) }.SelectMany(p => names.Append("total").Select((n, i) =>
                new { region = p.Item1, trait = n, ours = Math.Round(i < 4 ? p.Item2[i] : p.Item2.Sum(), 2), morris = Number(morris[(p.Item1, "1900", n)]) })),
        });
        WriteChartData(Path.Combine(folder, "index-chart.html"), json);
    }

    /// <summary>Puts the figures into the page, so that it can be opened without a server.</summary>
    public static void WriteChartData(string page, string json)
    {
        const string start = "<script id=\"data\" type=\"application/json\">", end = "</script>";
        string text = File.ReadAllText(page);
        int from = text.IndexOf(start, StringComparison.Ordinal) + start.Length, to = text.IndexOf(end, from, StringComparison.Ordinal);
        if (from < start.Length || to < 0) throw new InvalidDataException($"{page} has no place for the figures.");
        File.WriteAllText(page, text[..from] + json + text[to..], new System.Text.UTF8Encoding(false));
    }
}
