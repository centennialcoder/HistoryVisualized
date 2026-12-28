using HistoryVisualized.Import;
using static HistoryVisualized.Import.DevelopmentIndex;

namespace HistoryVisualized.Tests;

public class DevelopmentIndexTests
{
    private static readonly string Folder = Path.Combine(Root(), "data", "economy");
    private static string Root()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "HistoryVisualized.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    private static Dictionary<int, Economy.Measurement> Figures(params (int Year, double Value)[] figures) =>
        figures.ToDictionary(f => f.Year, f => new Economy.Measurement("A", f.Year, f.Value, null, null, "count", ["book"]));

    private static State Make(string name = "A", int year = 1900, double people = 1e6, double? coal = null, double? army = 1e4, double? telegrams = null, double? telephones = null, double era = 6) =>
        new(name, year, new(people), coal is { } c ? new Band(c) : null, new Band(20), new Band(80), telegrams is { } t ? new Band(t) : null, telephones is { } p ? new Band(p) : null, army is { } a ? new Band(a) : null, new Band(1e6), new(era));

    private static List<State> WithCore(params State[] others) => [.. Core.SelectMany(c => new[] { Make(c, 1890), Make(c, 1913) }), .. others];

    [Fact]
    public void AMissingYearLiesBetweenItsNeighbors()
    {
        var figures = Figures((1880, 100), (1900, 400));
        Assert.Equal(200, At(figures, 1890)!.Value.Value, 6);
        Assert.Equal(400, At(figures, 1915)!.Value.Value);
        Assert.Null(At(figures, 1916));
        Assert.Null(At(Figures(), 1890));
    }

    [Fact]
    public void CoalIsAddedToTheEnergyOfAFarmingLand()
    {
        Assert.Equal(WithoutCoal, KilocaloriesPerDay(Make()));
        // One tonne a year for each person is 7 million kilocalories, or 19,165 a day.
        Assert.Equal(34_000 + 7e6 / 365.25, KilocaloriesPerDay(Make(coal: 1e6)).Value, 3);
    }

    [Fact]
    public void ReachRunsFromMorrissValueOf1800ToThatOf1900()
    {
        Assert.Equal(0.01, Reach(Make(telegrams: 0)).Value, 9);
        Assert.Equal(0.05, Reach(Make(telegrams: 1.2e6)).Value, 9);
        Assert.Equal(0.05, Reach(Make(telegrams: 9e6)).Value, 9);
        Assert.Equal(0.09, Reach(Make(telegrams: 1.2e6, telephones: 1e5)).Value, 9);
        Assert.Equal((0.01, 0.05), (Reach(Make()).Value, Math.Round(Reach(Make()).High, 9)));
    }

    [Fact]
    public void AnEraMultipliesWarMakingAndSizeCountsOnce()
    {
        double one = WarRaw(Make(), 2)!.Value.Value;
        Assert.Equal(2 * one, WarRaw(Make(era: 7), 2)!.Value.Value, 3);
        var twice = Make(people: 2e6, army: 2e4) with { RevenuePounds = new Band(2e6) };
        Assert.Equal(2 * one, WarRaw(twice, 2)!.Value.Value, 3);
        Assert.Null(WarRaw(Make(army: null), 2));
    }

    [Fact]
    public void TheCoreOf1900HasMorrissWarScore()
    {
        foreach (double factor in new[] { 1.5, 2, 3 })
        {
            var scores = Compute(WithCore(), factor);
            Assert.Equal(5, CoreIn1900((n, y) => scores.Single(s => s.State == n && s.Year == y).War!.Value.Value), 6);
        }
    }

    [Fact]
    public void AMissingTraitLeavesAGapAndNoLogarithmicTotal()
    {
        var scores = Compute(WithCore(Make(year: 1913, army: null)));
        var gap = scores[^1];
        Assert.False(gap.Complete);
        Assert.Null(Total(gap, scores, true));
        var total = Total(gap, scores, false)!.Value;
        Assert.Equal(gap.Energy.Value + gap.Organization!.Value.Value + gap.Information!.Value.Value, total.Value, 6);
        Assert.True(total.High - total.Value >= scores[1].War!.Value.Value);
    }

    [Fact]
    public void OnTheLogarithmicScaleEachTenfoldRiseIsTheSame()
    {
        double At(double points) => Logarithmic(new(points), 2).Value;
        Assert.Equal(0, At(0.001));
        Assert.Equal(250, At(250), 6);
        Assert.Equal(At(1) - At(0.1), At(100) - At(10), 6);
    }

    [Fact]
    public void ACityIsCountedOnlyInsideItsKnownYearsAndBorders()
    {
        Assert.Equal(200_000, CityShares.PeopleIn(new Dictionary<int, double> { [1850] = 100_000, [1890] = 400_000 }, 1870)!.Value, 3);
        Assert.Null(CityShares.PeopleIn(new Dictionary<int, double> { [1850] = 100_000 }, 1870));
        List<double[][]> square = [[[0, 0], [10, 0], [10, 10], [0, 10], [0, 0]], [[4, 4], [6, 4], [6, 6], [4, 6], [4, 4]]], next = [[[10, 0], [20, 0], [20, 10], [10, 10], [10, 0]]];
        CityShares.City City(string name, double x, double y) => new(name, x, y, new() { [1900] = 150_000 });
        CityShares.City[] cities = [City("inside", 2, 2), City("in the hole", 5, 5), City("harbor", -0.1, 5), City("over the border", 10.1, 5), City("far", 30, 5)];
        Assert.Equal(["inside", "harbor"], CityShares.BigCities(cities, 1900, square, [next]).Select(c => c.City.Name));
    }

    [Fact]
    public void TheSavedScoresFollowFromTheSavedFigures()
    {
        var states = ReadStates(Folder);
        var scores = Compute(states);
        Assert.Equal(39, states.Count); // ten states in four years; Austria-Hungary was gone by 1928
        var saved = File.ReadLines(Path.Combine(Folder, "index.csv")).Skip(1).Select(l => l.Split(',')).Where(f => f[2] == "total").ToDictionary(f => (f[0], int.Parse(f[1])), f => f[3]);
        Assert.All(scores, s => Assert.Equal(Total(s, scores, false)!.Value.Value, double.Parse(saved[(s.State, s.Year)], System.Globalization.CultureInfo.InvariantCulture), 0.001));
        Assert.All(scores.SelectMany(s => s.Traits).OfType<Band>(), b => Assert.True(b.Low <= b.Value && b.Value <= b.High && b.High <= 250));
    }

    [Fact]
    public void EveryBudgetUsedHasAnExchangeRate()
    {
        var rates = File.ReadLines(Path.Combine(Folder, "exchange-rates.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)).Select(f => (f[0], f[1])).ToHashSet();
        var states = File.ReadLines(Path.Combine(Folder, "index-states.csv")).Skip(1).SelectMany(l => CityTables.SplitCsv(l)[2].Split(';')).ToHashSet();
        var budgets = File.ReadLines(Path.Combine(Folder, "figures", "state-revenue.csv")).Skip(1).Select(l => CityTables.SplitCsv(l)).Where(f => states.Contains(f[0]) && f[7] != "pounds sterling");
        Assert.Empty(budgets.Where(f => !rates.Contains((f[7], f[1]))).Select(f => $"{f[0]} {f[1]} {f[7]}"));
    }
}
