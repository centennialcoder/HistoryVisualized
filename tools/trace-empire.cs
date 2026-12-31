#:project ../src/HistoryVisualized.Import/HistoryVisualized.Import.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property PublishAot=false
// Traces the states on the maps of the Holy Roman Empire in 1789, in 1648 and around 1400, and of the Confederation of the Rhine in 1806, 1808 and 1812, by Ziegelbrenner (Wikimedia Commons, CC BY 2.5).
// Run in the repository folder: dotnet run tools/trace-empire.cs -- 1789 [folder for a check picture], or 1812, 1808, 1806, 1648 or 1400 in place of 1789
// data/empire/1789-places.csv has cities to place the map by, and data/empire/1789-states.csv a name for each area, by points inside it.
// data/empire/1789-river-borders.csv has borders that the map hides under a river. The other maps have the same three lists.
using System.Globalization;
using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Polygonize;
using NetTopologySuite.Simplify;
using SkiaSharp;

if (args.Length == 0 || args[0] is not ("1812" or "1808" or "1806" or "1789" or "1648" or "1400")) { Console.Error.WriteLine("Which map: 1812, 1808, 1806, 1789, 1648 or 1400?"); return 1; }
string year = args[0];
bool rhine = year is "1806" or "1808" or "1812"; // the Confederation of the Rhine. The three maps are drawn alike
// The older maps show more detail: a pixel is about 0.38 km wide, 0.58 km on the map of 1789, and 0.85 km on those of 1806, 1808 and 1812.
var map = year == "1789"
    ? (Reach: 12, DotLeast: 9, DotMost: 40, RingFrom: 2, RingTo: 5, Blues: Array.Empty<SKColor>(), Prussia: new SKColor(0x90, 0xa5, 0xda), Austria: new SKColor(0xd9, 0xb8, 0x29), AustriaName: "Habsburg Monarchy")
    : rhine
    ? (Reach: 8, DotLeast: 9, DotMost: 16, RingFrom: 2, RingTo: 5, Blues: year == "1806" ? [new(56, 101, 174), new(104, 146, 204), new(131, 164, 216)] : [new(56, 101, 174), new(104, 146, 204)], Prussia: SKColor.Empty, Austria: new SKColor(0xe0, 0xa3, 0x08), AustriaName: "Austrian Empire")
    : year == "1648"
    ? (Reach: 18, DotLeast: 50, DotMost: 125, RingFrom: 4, RingTo: 10, Blues: [new(122, 164, 214), new(82, 152, 174), new(119, 191, 211)], Prussia: SKColor.Empty, Austria: new SKColor(0xe7, 0xb1, 0x00), AustriaName: "Habsburg Monarchy")
    : (Reach: 18, DotLeast: 50, DotMost: 90, RingFrom: 4, RingTo: 10, Blues: [new(122, 164, 214), new(18, 156, 207), new(71, 123, 188)], Prussia: SKColor.Empty, Austria: new SKColor(0xe5, 0xa0, 0x02), AustriaName: "Austria");
const int Same = 9, LeastPixels = 60; // colors this close are one area; smaller specks are lettering
const string Foreign = "-";
const double Cut = 0.85; // two areas of one color are joined if a river or lettering covers this much of the line between them. Where a border meets a river, they touch at a corner only
string image = Path.Combine("data", "raw", "hre-maps", rhine ? $"Rheinbund_{year}.png" : $"HRR_{year}.png"), lists = Path.Combine("data", "empire");
if (!File.Exists(image)) { Console.Error.WriteLine("Run tools/fetch-data.ps1 first, and this in the repository folder."); return 1; }
var inv = CultureInfo.InvariantCulture;
using var bitmap = SKBitmap.Decode(image).Copy(SKColorType.Rgba8888);
if (rhine) // the white stripes are see-through there
{
    using var canvas = new SKCanvas(bitmap);
    canvas.DrawColor(SKColors.White, SKBlendMode.DstOver);
}
int W = bitmap.Width, H = bitmap.Height, N = W * H;
var pixels = bitmap.Pixels;

static int Apart(SKColor a, SKColor b) => Math.Max(Math.Abs(a.Red - b.Red), Math.Max(Math.Abs(a.Green - b.Green), Math.Abs(a.Blue - b.Blue)));
bool River(SKColor c) => c.Blue - c.Red > 85 && !((year == "1648" || rhine) && map.Blues.Any(b => Apart(c, b) <= Same));
// The sea of the older maps gets darker toward the coast.
bool Water(SKColor c) => year == "1789" ? c is { Red: > 205, Green: > 232, Blue: > 240 } && c.Blue - c.Red > 8
    : rhine ? c is { Red: > 160 and < 252, Blue: > 225 } && c.Green >= c.Red + 2 && c.Blue >= c.Green
    : c.Blue > 215 && c.Green > c.Red + 5 && c.Blue >= c.Green || c is { Red: > 246, Green: > 250, Blue: > 250 };
// The map of 1648 has a dashed red line around the Empire, in the red of the imperial cities, and outside it a band in the color of the neighbor.
SKColor red = new(0xde, 0x27, 0x25);
SKColor[] bands = [new(0xc9, 0x7c, 0xc3), new(0xfc, 0x79, 0x74), new(0x74, 0xbb, 0xac), new(0xea, 0xed, 0x72)]; // France, Switzerland, Venice, the Netherlands
static bool Dark(SKColor c) => Math.Max(c.Red, Math.Max(c.Green, c.Blue)) < 95;
bool Ink(SKColor c)
{
    if (map.Blues.Any(b => Apart(c, b) <= Same)) return false; // states in a blue like that of the rivers
    int max = Math.Max(c.Red, Math.Max(c.Green, c.Blue)), min = Math.Min(c.Red, Math.Min(c.Green, c.Blue));
    return max < 100 || max - min < 14 && max < 150 || c.Blue > c.Red + 70 && c.Red < 130 && c.Blue - c.Green > 45;
}

// Borders that run along a river, where the map shows only the river, or that are too thin to divide two areas of one color.
var walls = File.ReadLines(Path.Combine(lists, $"{year}-river-borders.csv")).Skip(1).Where(l => l != "")
    .Select(l => CityTables.SplitCsv(l)[1].Split(';').Select(p => p.Trim().Split(' ')).Select(p => new Coordinate(int.Parse(p[0], inv), int.Parse(p[1], inv))).ToArray())
    .SelectMany(points => points.Zip(points.Skip(1), (a, b) => GeometryFactory.Default.CreateLineString([a, b]))).ToList();
if (year == "1648")
    foreach (var wall in walls)
    {
        var box = wall.EnvelopeInternal;
        for (int y = (int)box.MinY - 1; y <= box.MaxY + 1; y++)
            for (int x = (int)box.MinX - 1; x <= box.MaxX + 1; x++) if (wall.Distance(new Point(x, y)) <= 1) pixels[y * W + x] = SKColors.Black;
    }

// 1. Areas of one flat color.
var queue = new int[N];
var label = new int[N];
Array.Fill(label, -1);
var areas = new List<(int Size, SKColor Color)>();
void Around(int p, Action<int> visit)
{
    int x = p % W;
    if (x > 0) visit(p - 1);
    if (x < W - 1) visit(p + 1);
    if (p >= W) visit(p - W);
    if (p < N - W) visit(p + W);
}
for (int start = 0; start < N; start++)
{
    if (label[start] >= 0) continue;
    int id = areas.Count, head = 0, tail = 0;
    var color = pixels[start];
    queue[tail++] = start;
    label[start] = id;
    while (head < tail) Around(queue[head++], r => { if (label[r] < 0 && Apart(pixels[r], color) <= Same) { label[r] = id; queue[tail++] = r; } });
    if (rhine && tail >= 12) color = queue.Take(tail).CountBy(p => pixels[p]).MaxBy(c => c.Value).Key; // the first pixel may be at a blurred edge
    areas.Add((tail, color));
}

// The map of 1808 has one color for each state, so small pieces are known by it. The states are those in the list.
// Land under French administration has white and purple stripes, and France itself is purple. A dashed line runs around the Confederation, on the neighbor's side of the border.
SKColor purple = new(0xbb, 0x63, 0xb6), dashed = new(0x95, 0x58, 0xac);
bool Stripe(SKColor c) => Apart(c, purple) <= 6 || Apart(c, SKColors.White) <= 6;
var palette = !rhine ? [] : File.ReadLines(Path.Combine(lists, $"{year}-states.csv")).Skip(1).Where(l => l != "").Select(l => CityTables.SplitCsv(l)).Where(c => c[0] != Foreign && c[1] != "")
    .SelectMany(c => c[1].Split(';').Select(p => p.Trim().Split(' ')).Select(p => (Name: c[0], Color: pixels[int.Parse(p[1], inv) * W + int.Parse(p[0], inv)]))).ToList();
bool Known(SKColor c) => Stripe(c) || palette.Any(p => Apart(c, p.Color) <= 5);

// 2. Lettering, rivers and border lines go to the nearest area. So do the dashes of the border around the Empire: red areas that are no city by the list.
var cities = new HashSet<int>();
if (year == "1648")
    foreach (string line in File.ReadLines(Path.Combine(lists, $"{year}-states.csv")).Skip(1).Where(l => l != ""))
        foreach (var point in CityTables.SplitCsv(line)[1].Split(';').Select(p => p.Trim().Split(' '))) cities.Add(label[int.Parse(point[1], inv) * W + int.Parse(point[0], inv)]);
bool CityDot((int Size, SKColor Color) area) => (year == "1648" || rhine) && area.Size <= map.DotMost && Apart(area.Color, SKColors.White) <= 4;
bool Dash(int area) => rhine ? Apart(areas[area].Color, dashed) <= 14 : year == "1648" && !cities.Contains(area) && Apart(areas[area].Color, red) <= 25;
var own = new int[N];
{
    int head = 0, tail = 0;
    for (int i = 0; i < N; i++)
        if ((areas[label[i]].Size >= LeastPixels || rhine && areas[label[i]].Size >= 12 && Known(areas[label[i]].Color)) && !Ink(areas[label[i]].Color) && !Dash(label[i]) && !CityDot(areas[label[i]])) { own[i] = label[i]; queue[tail++] = i; }
        else own[i] = -1;
    if (rhine) // first the dashes, which touch only the state they lie in
    {
        while (head < tail) { int p = queue[head++]; Around(p, r => { if (own[r] < 0 && Apart(pixels[r], dashed) <= 25) { own[r] = own[p]; queue[tail++] = r; } }); }
        head = 0;
    }
    while (head < tail) { int p = queue[head++]; Around(p, r => { if (own[r] < 0) { own[r] = own[p]; queue[tail++] = r; } }); }
}

// 3. Areas that only a river or lettering divides are one.
var parent = Enumerable.Range(0, areas.Count).ToArray();
int Root(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
var lines = new Dictionary<(int, int), (int All, int Cut)>();
for (int y = 3; y < H - 3; y++)
    for (int x = 3; x < W - 3; x++)
        foreach (int j in new[] { y * W + x + 1, y * W + x + W })
        {
            int i = y * W + x, a = Math.Min(own[i], own[j]), b = Math.Max(own[i], own[j]);
            if (a == b || Apart(areas[a].Color, areas[b].Color) > 16) continue;
            bool cut = false;
            for (int k = 0; k < 25 && !cut; k++) { var c = pixels[i + (k / 5 - 2) * W + k % 5 - 2]; cut = River(c) || Dark(c); }
            var (all, cuts) = lines.GetValueOrDefault((a, b));
            lines[(a, b)] = (all + 1, cuts + (cut ? 1 : 0));
        }
// Nothing may be joined across a wall.
foreach (var wall in walls)
{
    var box = wall.EnvelopeInternal;
    for (int y = (int)box.MinY - 8; y <= box.MaxY + 8; y++)
        for (int x = (int)box.MinX - 8; x <= box.MaxX + 8; x++)
            foreach (int j in new[] { y * W + x + 1, y * W + x + W })
                if (own[y * W + x] != own[j] && wall.Distance(new Point(x, y)) <= 8) lines.Remove((Math.Min(own[y * W + x], own[j]), Math.Max(own[y * W + x], own[j])));
}
foreach (var ((a, b), (all, cuts)) in lines) if (all >= 12 && cuts > all * Cut) parent[Root(a)] = Root(b);
for (int i = 0; i < N; i++) own[i] = Root(own[i]);

// On the map of 1808, all stripes inside an outline are one area.
var striped = new Dictionary<string, int>();
if (rhine)
    foreach (var cells in File.ReadLines(Path.Combine(lists, $"{year}-states.csv")).Skip(1).Where(l => l != "").Select(l => CityTables.SplitCsv(l)).Where(c => c[2] != ""))
    {
        var ring = cells[2].Split(';').Select(p => p.Trim().Split(' ')).Select(p => new Coordinate(int.Parse(p[0], inv), int.Parse(p[1], inv))).ToList();
        var around = GeometryFactory.Default.CreatePolygon([.. ring, ring[0].Copy()]);
        if (!striped.TryGetValue(cells[0], out int id)) { striped[cells[0]] = id = areas.Count; areas.Add((0, SKColors.White)); }
        var box = around.EnvelopeInternal;
        for (int y = (int)box.MinY; y <= box.MaxY; y++)
            for (int x = (int)box.MinX; x <= box.MaxX; x++)
                if (own[y * W + x] != id && Stripe(areas[own[y * W + x]].Color) && !striped.ContainsValue(own[y * W + x]) && around.Contains(new Point(x, y))) own[y * W + x] = id;
    }

// 4. Names.
var names = new List<string> { "" };
var nameOf = new Dictionary<int, int>();
var shared = new List<string>();
var sizes = new int[areas.Count];
foreach (int a in own) sizes[a]++;
foreach (string line in File.ReadLines(Path.Combine(lists, $"{year}-states.csv")).Skip(1).Where(l => l != ""))
{
    var cells = CityTables.SplitCsv(line);
    int n = names.IndexOf(cells[0]);
    if (n < 0) { n = names.Count; names.Add(cells[0]); }
    // Shared lands are striped. An outline around one gives it all stripes inside that have no name yet.
    if (striped.TryGetValue(cells[0], out int stripes)) nameOf[stripes] = n;
    else if (cells[2] != "")
    {
        var ring = cells[2].Split(';').Select(p => p.Trim().Split(' ')).Select(p => new Coordinate(int.Parse(p[0], inv), int.Parse(p[1], inv))).ToList();
        var around = GeometryFactory.Default.CreatePolygon([.. ring, ring[0].Copy()]);
        var box = around.EnvelopeInternal;
        var inside = new Dictionary<int, int>();
        for (int y = (int)box.MinY; y <= box.MaxY; y++)
            for (int x = (int)box.MinX; x <= box.MaxX; x++)
                if (around.Contains(new Point(x, y))) inside[own[y * W + x]] = inside.GetValueOrDefault(own[y * W + x]) + 1;
        foreach (var (area, count) in inside) if (!Water(areas[area].Color) && count > 0.8 * sizes[area]) nameOf.TryAdd(area, n);
    }
    foreach (var point in cells[1].Split(';').Where(p => p != "").Select(p => p.Trim().Split(' ')))
    {
        int area = own[int.Parse(point[1], inv) * W + int.Parse(point[0], inv)];
        if (nameOf.TryGetValue(area, out int other) && other != n) shared.Add($"{names[n]} and {names[other]} share the area at {point[0]} {point[1]}.");
        nameOf[area] = n;
    }
}
if (shared.Count > 0) throw new InvalidDataException(string.Join("\n", shared));
if (rhine) // the other pieces of a state have its color. The key to the map has all colors too
{
    var place = new Dictionary<int, int>();
    for (int i = 0; i < N; i++) place.TryAdd(own[i], i);
    foreach (var (area, i) in place)
    {
        if (nameOf.ContainsKey(area) || i % W >= (year == "1812" ? 938 : 903) && i / W >= (year == "1812" ? 862 : 727) || Stripe(areas[area].Color) || Water(areas[area].Color)) continue;
        var near = palette.MinBy(p => Apart(p.Color, areas[area].Color));
        if (Apart(near.Color, areas[area].Color) <= 5) nameOf[area] = names.IndexOf(near.Name);
    }
}
var state = own.Select(a => nameOf.GetValueOrDefault(a)).ToArray();
// The shapes on our map reach out to sea, so the states at the coast do too.
bool Sea(int p) => Water(pixels[p]);
const int Speck = 200; // on the map of 1808, bits of stripes and lettering up to this size go to the nearest state, like a lake
bool InLake(int p) => Sea(p) || rhine && River(pixels[p]); // the lakes there are small, and much of them is shore line
{
    var sea = new int[N]; // steps from the coast
    int head = 0, tail = 0;
    for (int i = 0; i < N; i++) if (!(Sea(i) || River(pixels[i])) || nameOf.ContainsKey(own[i])) queue[tail++] = i; else sea[i] = -1;
    while (head < tail) { int p = queue[head++]; if (sea[p] < map.Reach) Around(p, r => { if (sea[r] < 0) { sea[r] = sea[p] + 1; state[r] = state[p]; queue[tail++] = r; } }); }
}
// Small areas without a name, with named states all around, are the smallest members of the Empire, or parts of Prussia and Austria, by their color.
{
    const int LargestLeft = 9000, LargestLake = 40000;
    int foreign = names.Count, minor = names.IndexOf("Holy Roman Empire Minor States"), prussia = names.IndexOf("Kingdom of Prussia"), austria = names.IndexOf(map.AustriaName);
    names.Add(Foreign);
    int Owner(SKColor c) => prussia > 0 && Apart(c, map.Prussia) < 14 ? prussia : Austrian(c) && austria > 0 ? austria : minor > 0 ? minor : foreign;
    var seen = new bool[N];
    for (int start = 0; start < N; start++)
    {
        if (seen[start] || state[start] != 0) continue;
        int head = 0, tail = 0;
        queue[tail++] = start;
        seen[start] = true;
        while (head < tail) Around(queue[head++], r => { if (!seen[r] && state[r] == 0) { seen[r] = true; queue[tail++] = r; } });
        // Land of a neighbor inside the Empire is no state here, and nothing reaches into it.
        if (year == "1648" && tail < 60000 && queue.Take(tail).Any(p => areas[own[p]].Size >= 300 && bands.Any(b => Apart(areas[own[p]].Color, b) <= 6)) && !queue.Take(tail).Any(p => p % W == 0 || p % W == W - 1 || p < W || p >= N - W))
        {
            for (int k = 0; k < tail; k++) state[queue[k]] = foreign;
            continue;
        }
        if (year != "1789" && (queue.Take(tail).Count(InLake) > tail / 2 || rhine && tail < Speck) && tail < LargestLake) continue; // a lake, see below
        if (tail < LargestLeft && !queue.Take(tail).Any(p => p % W == 0 || p % W == W - 1 || p < W || p >= N - W)) for (int k = 0; k < tail; k++) state[queue[k]] = Owner(areas[own[queue[k]]].Color);
    }
}

// Lakes with named states all around go to the nearest of them.
if (year != "1789")
{
    var seen = new bool[N];
    for (int start = 0; start < N; start++)
    {
        if (seen[start] || state[start] != 0) continue;
        int head = 0, tail = 0;
        queue[tail++] = start;
        seen[start] = true;
        while (head < tail) Around(queue[head++], r => { if (!seen[r] && state[r] == 0) { seen[r] = true; queue[tail++] = r; } });
        if (tail >= 40000 || queue.Take(tail).Count(InLake) <= tail / 2 && !(rhine && tail < Speck) || queue.Take(tail).Any(p => p % W == 0 || p % W == W - 1 || p < W || p >= N - W)) continue;
        var lake = queue.Take(tail).ToHashSet();
        while (lake.Count > 0)
        {
            var next = new List<(int, int)>();
            foreach (int p in lake) { int near = 0; Around(p, r => { if (state[r] != 0) near = state[r]; }); if (near != 0) next.Add((p, near)); }
            if (next.Count == 0) break;
            foreach (var (p, s) in next) { state[p] = s; lake.Remove(p); }
        }
    }
}

// The outer border on our map comes from another source and is a few kilometers off. The states reach out a little, so that no strip is left between.
bool Austrian(SKColor c) => Apart(c, map.Austria) < 14;
{
    var steps = new int[N];
    int head = 0, tail = 0;
    var enclave = new bool[N]; // on the map of 1648, small land of the Empire inside a neighbor does not reach out
    if (year == "1648")
    {
        var seen = new bool[N];
        for (int start = 0; start < N; start++)
        {
            if (seen[start] || state[start] == 0) continue;
            (head, tail) = (0, 0);
            queue[tail++] = start;
            seen[start] = true;
            while (head < tail) Around(queue[head++], r => { if (!seen[r] && state[r] != 0) { seen[r] = true; queue[tail++] = r; } });
            if (tail < 5000) for (int k = 0; k < tail; k++) enclave[queue[k]] = true;
        }
        (head, tail) = (0, 0);
    }
    for (int i = 0; i < N; i++) if (state[i] != 0 && !enclave[i]) queue[tail++] = i;
    while (head < tail) { int p = queue[head++]; if (steps[p] < map.Reach) Around(p, r => { if (state[r] == 0 && !Austrian(areas[own[r]].Color)) { state[r] = state[p]; steps[r] = steps[p] + 1; queue[tail++] = r; } }); }
}

var bare = own.Where((a, i) => state[i] == 0 && !Sea(i)).CountBy(a => a).Where(a => a.Value >= 300).ToDictionary();
var named = nameOf.Keys.Select(a => areas[a].Color).Distinct().ToList();
foreach (var (area, size) in bare.Where(a => named.Any(c => Apart(c, areas[a.Key].Color) <= 6)).OrderByDescending(a => a.Value))
{
    var inside = Enumerable.Range(0, N).Where(i => own[i] == area).ToList();
    int middle = inside[inside.Count / 2];
    Console.WriteLine($"  no name: {size} pixels with {middle % W} {middle / W}, {areas[area].Color.ToString()[3..]}");
}

// 5. The place of the map: a conic projection and a slight bend, from the dots of known cities.
static (double X, double Y) Conic(double lon, double lat)
{
    static double T(double p) => Math.Tan(Math.PI / 4 + p / 2);
    double a = 46 * Math.PI / 180, b = 53 * Math.PI / 180;
    double n = Math.Log(Math.Cos(a) / Math.Cos(b)) / Math.Log(T(b) / T(a)), f = Math.Cos(a) * Math.Pow(T(a), n) / n;
    double r = 6371 * f / Math.Pow(T(lat * Math.PI / 180), n), t = n * (lon - 12) * Math.PI / 180;
    return (r * Math.Sin(t), -r * Math.Cos(t));
}
static (double Lon, double Lat) Back(double x, double y)
{
    static double T(double p) => Math.Tan(Math.PI / 4 + p / 2);
    double a = 46 * Math.PI / 180, b = 53 * Math.PI / 180;
    double n = Math.Log(Math.Cos(a) / Math.Cos(b)) / Math.Log(T(b) / T(a)), f = Math.Cos(a) * Math.Pow(T(a), n) / n;
    double r = Math.Sqrt(x * x + y * y);
    return (12 + Math.Atan2(x, -y) / n * 180 / Math.PI, (2 * Math.Atan(Math.Pow(6371 * f / r, 1 / n)) - Math.PI / 2) * 180 / Math.PI);
}
static double[] Terms(double x, double y) { x = x / 1000 - 1; y = y / 1000 - 1; return [1, x, y, x * x, x * y, y * y]; }
var places = File.ReadLines(Path.Combine(lists, $"{year}-places.csv")).Skip(1).Where(l => l != "").Select(l => l.Split(','))
    .Select(c => (Name: c[0], Dot: Dot(int.Parse(c[1], inv), int.Parse(c[2], inv)) ?? (rhine ? (double.Parse(c[1], inv), double.Parse(c[2], inv)) : null), // the map of 1808 also has places without a dot, such as the ends of lakes
         Km: Conic(double.Parse(c[3], inv), double.Parse(c[4], inv)))).ToList();
foreach (var p in places.Where(p => p.Dot is null)) Console.WriteLine($"  no dot found for {p.Name}");
places.RemoveAll(p => p.Dot is null);
double[][] Fit(IEnumerable<(string Name, (double X, double Y)? Dot, (double X, double Y) Km)> set)
{
    var m = new double[6, 8];
    foreach (var p in set)
    {
        var t = Terms(p.Dot!.Value.X, p.Dot.Value.Y);
        for (int i = 0; i < 6; i++) { for (int j = 0; j < 6; j++) m[i, j] += t[i] * t[j]; m[i, 6] += t[i] * p.Km.X; m[i, 7] += t[i] * p.Km.Y; }
    }
    for (int i = 0; i < 6; i++)
    {
        int best = Enumerable.Range(i, 6 - i).MaxBy(r => Math.Abs(m[r, i]));
        for (int j = 0; j < 8; j++) (m[i, j], m[best, j]) = (m[best, j], m[i, j]);
        for (int r = 0; r < 6; r++) if (r != i) { double f = m[r, i] / m[i, i]; for (int j = i; j < 8; j++) m[r, j] -= f * m[i, j]; }
    }
    return [.. new[] { 6, 7 }.Select(c => Enumerable.Range(0, 6).Select(i => m[i, c] / m[i, i]).ToArray())];
}
static (double X, double Y) Km(double[][] fit, double x, double y) { var t = Terms(x, y); return (t.Zip(fit[0], (a, b) => a * b).Sum(), t.Zip(fit[1], (a, b) => a * b).Sum()); }
double Off((string Name, (double X, double Y)? Dot, (double X, double Y) Km) p) { var others = places.Where(q => q.Name != p.Name).ToList(); var (x, y) = Placed(Fit(others), others, p.Dot!.Value.X, p.Dot.Value.Y); return Math.Sqrt(Math.Pow(x - p.Km.X, 2) + Math.Pow(y - p.Km.Y, 2)); }
var fit = Fit(places);
// The older maps bend more. There, each place also moves with the cities around it.
(double X, double Y) Placed(double[][] f, IEnumerable<(string Name, (double X, double Y)? Dot, (double X, double Y) Km)> by, double x, double y)
{
    var (kx, ky) = Km(f, x, y);
    if (year == "1789") return (kx, ky);
    double all = 0.3, dx = 0, dy = 0;
    foreach (var p in by)
    {
        double w = Math.Exp(-(Math.Pow(x - p.Dot!.Value.X, 2) + Math.Pow(y - p.Dot.Value.Y, 2)) / (2 * 200 * 200));
        var (px, py) = Km(f, p.Dot.Value.X, p.Dot.Value.Y);
        all += w; dx += w * (p.Km.X - px); dy += w * (p.Km.Y - py);
    }
    return (kx + dx / all, ky + dy / all);
}
var off = places.Select(p => (p.Name, Km: Off(p))).OrderByDescending(p => p.Km).ToList();
Console.WriteLine($"{places.Count} cities; each one, placed by the others, is off by {off[off.Count / 2].Km:0.0} km (half of them less), at most: {string.Join(", ", off.Take(6).Select(o => $"{o.Name} {o.Km:0.0}"))}");

(double X, double Y)? Dot(int x0, int y0)
{
    // A white disk inside a dark ring.
    (double X, double Y)? found = null;
    double nearest = 12;
    var seen = new HashSet<int>();
    for (int y = y0 - 12; y <= y0 + 12; y++)
        for (int x = x0 - 12; x <= x0 + 12; x++)
        {
            if (x < 1 || y < 1 || x >= W - 1 || y >= H - 1 || !White(y * W + x) || !seen.Add(y * W + x)) continue;
            var disk = new List<int> { y * W + x };
            for (int k = 0; k < disk.Count && disk.Count < 200; k++) Around(disk[k], r => { if (White(r) && seen.Add(r)) disk.Add(r); });
            double cx = disk.Average(p => p % W), cy = disk.Average(p => p / W), d = Math.Sqrt((cx - x0) * (cx - x0) + (cy - y0) * (cy - y0));
            int wide = disk.Max(p => p % W) - disk.Min(p => p % W) + 1, high = disk.Max(p => p / W) - disk.Min(p => p / W) + 1;
            if (disk.Count >= map.DotLeast && disk.Count <= map.DotMost && Math.Abs(wide - high) <= 2 && disk.Count > wide * high * 0.6 && Ringed(cx, cy) && d < nearest) (found, nearest) = ((cx, cy), d);
        }
    return found;
    bool Ringed(double cx, double cy) => Enumerable.Range(0, 16).Count(k => Enumerable.Range(map.RingFrom, map.RingTo - map.RingFrom + 1).Any(far =>
    {
        var c = pixels[(int)Math.Round(cy + far * Math.Sin(k * Math.PI / 8)) * W + (int)Math.Round(cx + far * Math.Cos(k * Math.PI / 8))];
        return Math.Max(c.Red, Math.Max(c.Green, c.Blue)) < 150;
    })) >= 15;
    bool White(int p) => pixels[p].Red > 235 && pixels[p].Green > 235 && pixels[p].Blue > 235;
}

// 6. Each line between two states once, so that neighbors fit together.
var factory = GeometryFactory.Default;
int At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? 0 : state[y * W + x];
var edges = new Dictionary<int, List<int>>(); // corners of pixels
void Edge(int a, int b) { foreach (var (p, q) in new[] { (a, b), (b, a) }) (edges.TryGetValue(p, out var l) ? l : edges[p] = []).Add(q); }
int C(int x, int y) => y * (W + 1) + x;
for (int y = 0; y <= H; y++)
    for (int x = 0; x <= W; x++)
    {
        if (y < H && At(x - 1, y) != At(x, y)) Edge(C(x, y), C(x, y + 1));
        if (x < W && At(x, y - 1) != At(x, y)) Edge(C(x, y), C(x + 1, y));
    }
var used = new HashSet<(int, int)>();
var arcs = new List<Geometry>();
void Walk(int from, int to)
{
    if (!used.Add((from, to))) return;
    used.Add((to, from));
    var path = new List<int> { from, to };
    while (edges[path[^1]].Count == 2 && path[^1] != from)
    {
        int next = edges[path[^1]].First(n => n != path[^2]);
        used.Add((path[^1], next));
        used.Add((next, path[^1]));
        path.Add(next);
    }
    var points = path.Select(p => new Coordinate(p % (W + 1), p / (W + 1))).ToArray();
    bool ring = path[0] == path[^1];
    int n = points.Length;
    var smooth = points.Select((p, i) =>
    {
        int reach = ring ? 3 : Math.Min(3, Math.Min(i, n - 1 - i));
        if (reach == 0) return p;
        var near = Enumerable.Range(i - reach, 2 * reach + 1).Select(k => points[ring ? ((k % (n - 1)) + n - 1) % (n - 1) : k]).ToList();
        return new Coordinate(near.Average(q => q.X), near.Average(q => q.Y));
    }).ToArray();
    if (ring) { smooth[^1] = smooth[0].Copy(); int half = n / 2; smooth = [.. DouglasPeuckerLineSimplifier.Simplify(smooth[..(half + 1)], 0.7), .. DouglasPeuckerLineSimplifier.Simplify(smooth[half..], 0.7).Skip(1)]; }
    else smooth = DouglasPeuckerLineSimplifier.Simplify(smooth, 0.7);
    if (smooth.Length > 2 || !ring) arcs.Add(factory.CreateLineString(smooth));
}
foreach (var (p, l) in edges.Where(e => e.Value.Count != 2)) foreach (int q in l) Walk(p, q);
foreach (var (p, l) in edges) Walk(p, l[0]);
var polygonizer = new Polygonizer();
polygonizer.Add(NetTopologySuite.Operation.Union.UnaryUnionOp.Union(arcs));
var shapes = new Dictionary<int, List<Geometry>>();
foreach (var polygon in polygonizer.GetPolygons())
{
    var inside = polygon.InteriorPoint;
    int px = (int)inside.X, py = (int)inside.Y, s = At(px, py);
    if (Enumerable.Range(0, 9).Any(k => At(px + k % 3 - 1, py + k / 3 - 1) != s)) // close to a border, which is smoother than the pixels: most of the shape decides
    {
        var box = polygon.EnvelopeInternal;
        var prepared = NetTopologySuite.Geometries.Prepared.PreparedGeometryFactory.Prepare(polygon);
        s = (from y in Enumerable.Range((int)box.MinY, (int)box.Height + 1)
             from x in Enumerable.Range((int)box.MinX, (int)box.Width + 1)
             where prepared.Contains(new Point(x + 0.5, y + 0.5))
             select At(x, y)).CountBy(state => state).DefaultIfEmpty(new(s, 1)).MaxBy(c => c.Value).Key;
    }
    if (s > 0 && names[s] != Foreign) (shapes.TryGetValue(s, out var l) ? l : shapes[s] = []).Add(polygon);
}
var made = shapes.OrderBy(s => names[s.Key], StringComparer.Ordinal).Select(s =>
{
    var g = NetTopologySuite.Operation.Union.UnaryUnionOp.Union(s.Value);
    g = g.Copy();
    g.Apply(new Place(c => { var (x, y) = Placed(fit, places, c.X, c.Y); (c.X, c.Y) = Back(x, y); c.X = Math.Round(c.X, 4); c.Y = Math.Round(c.Y, 4); }));
    g.GeometryChanged();
    return (Name: names[s.Key], Shape: (Geometry)Shapes.Clean(g));
}).ToList();
if (names.Skip(1).FirstOrDefault(n => n != Foreign && !made.Any(m => m.Name == n)) is { } lost) throw new InvalidDataException($"{lost} has no shape.");
double overlap = made.Sum(m => TreatyZones.Km2(m.Shape)) - TreatyZones.Km2(TreatyZones.Union(made.Select(m => m.Shape)));
Console.WriteLine($"{made.Count} states, overlap {overlap:0.0} km2, {made.Sum(m => m.Shape.NumPoints)} points");
foreach (var m in made) Console.WriteLine($"  {m.Name}: {TreatyZones.Km2(m.Shape):0} km2");
made.Add(("Holy Roman Empire", Shapes.Clean(TreatyZones.Union(made.Select(m => m.Shape))))); // all that was traced
string title = rhine ? $"Rheinbund {year}, political map" : $"HRR {year}", output = Path.Combine(lists, $"{year}.geojson");
using (var file = File.Create(output))
using (var w = new System.Text.Json.Utf8JsonWriter(file))
{
    w.WriteStartObject();
    w.WriteString("type", "FeatureCollection");
    w.WriteString("license", "CC BY 2.5, https://creativecommons.org/licenses/by/2.5/");
    w.WriteString("attribution", $"Ziegelbrenner, {title}, https://commons.wikimedia.org/wiki/File:{title.Replace(' ', '_')}.png, modified (outlines traced, placed on the globe and simplified)");
    w.WriteStartArray("features");
    foreach (var m in made)
    {
        w.WriteStartObject();
        w.WriteString("type", "Feature");
        w.WriteStartObject("properties");
        w.WriteString("name", m.Name);
        w.WriteNumber("year", int.Parse(year, inv));
        w.WriteEndObject();
        w.WritePropertyName("geometry");
        GeoJson.Write(w, m.Shape, 4);
        w.WriteEndObject();
    }
    w.WriteEndArray();
    w.WriteEndObject();
}
Console.WriteLine($"{output}: {new FileInfo(output).Length / 1024} kB");

if (args.Length > 1)
{
    using var check = new SKBitmap(W, H, SKColorType.Rgba8888, SKAlphaType.Opaque);
    check.Pixels = [.. Enumerable.Range(0, N).Select(i =>
    {
        bool edge = i % W < W - 1 && state[i] != state[i + 1] || i + W < N && state[i] != state[i + W];
        return edge ? new SKColor(200, 0, 0) : state[i] == 0 ? pixels[i] : new SKColor((byte)(pixels[i].Red / 2 + 40), (byte)(pixels[i].Green / 2 + 40), (byte)(pixels[i].Blue / 2 + 40));
    })];
    using var file = File.Create(Path.Combine(args[1], $"traced-{year}.png"));
    check.Encode(file, SKEncodedImageFormat.Png, 100);
}
return 0;

sealed class Place(Action<Coordinate> move) : ICoordinateFilter
{
    public void Filter(Coordinate c) => move(c);
}
