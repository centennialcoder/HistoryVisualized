#:project ../src/HistoryVisualized.Import/HistoryVisualized.Import.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property PublishAot=false
// Traces the states on scanned pages of old atlases (public domain), which have paper grain, printed names over the land and shaded colors.
// tools/trace-empire.cs does the same for clean pictures with one flat color for each state.
// Run in the repository folder: dotnet run tools/trace-scan.cs -- 1803 [folder for a check picture]
// data/empire/1803-places.csv has cities to place the map by, and data/empire/1803-states.csv points inside each state. Land that is no state here has a name with "-" first, one for each color, and the sea is "~".
// Every state grows from its points. A step costs more where the color of another state fits the paper better, so states meet where the color changes.
// Lettering and rivers have no color of their own and are crossed at a small cost, which also makes two states of one color meet at a printed line.
using System.Globalization;
using HistoryVisualized.Import;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Polygonize;
using NetTopologySuite.Simplify;
using SkiaSharp;

var maps = new Dictionary<string, (string File, string Page, string Author, int Ring, double KmPerPixel, bool FineLines, int Shrink)>
{
    ["1803"] = ("Putzger_1803.jpg", "Putzger_-_Deutschland_und_Italien_1803.jpg", "F. W. Putzgers Historischer Schul-Atlas, Deutschland und Italien 1803", 5, 0.4, false, 1), // shaded with lines
    ["1000"] = ("Droysen_1886_year_1000.jpg", "Germany_in_the_year_1000_(Droysen).jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Deutschland um das Jahr 1000", 4, 0.288, true, 1),
    ["1375"] = ("Droysen_1886_14th_century.jpg", "Deutschland_im_XIV._Jahrhundert.jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Deutschland im XIV. Jahrhundert", 4, 0.284, true, 1),
    ["1475"] = ("Droysen_1886_15th_century.jpg", "Deutschland_im_XV._Jahrhundert.jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Deutschland im XV. Jahrhundert", 4, 0.284, true, 1),
    ["1547"] = ("Droysen_1886_16th_century.jpg", "Deutschland_im_XVI._Jahrhundert.jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Deutschland zur Zeit der Reformation", 4, 0.284, true, 1),
    ["1850"] = ("Meyer_1911_German_Confederation.jpg", "(Meyer)_Germany_and_German_Confederation,_1815-1866.jpg", "Meyers Historischer Handatlas (1911), Deutschland während des Deutschen Bundes 1815-1866", 4, 0.465, true, 1),
    ["1630"] = ("Droysen_1886_17th_century.jpg", "Deutschland_im_XVII._Jahrhundert.jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Deutschland zur Zeit des Dreissigjährigen Krieges", 4, 0.284, true, 1),
    ["1786"] = ("Droysen_1886_18th_century.jpg", "Deutschland_im_XVIII._Jahrhundert.jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Deutschland im XVIII. Jahrhundert", 4, 0.284, true, 1),
    ["1240"] = ("Droysen_1886_Hohenstaufen.jpg", "Professor_G._Droysens_Allgemeiner_historischer_Handatlas_1886_(134037781).jpg", "G. Droysen, Allgemeiner Historischer Handatlas (1886), Mitteleuropa zur Zeit der Staufer", 4, 0.375, true, 2), // a very large scan, traced at half its size
    ["1765"] = ("Imperial_Gazetteer_plate_28.jpg", "Political_maps_of_India_in_the_years_1765_and_1805,_published_in_the_'Imperial_Gazetteer_of_India'_(Vol._XXVI,_Atlas;_1931_revised_edition;_plate_no._28).jpg", "Imperial Gazetteer of India, vol. XXVI, Atlas (1931), plate 28", 5, 1.085, false, 1),
    ["1805"] = ("Imperial_Gazetteer_plate_28.jpg", "Political_maps_of_India_in_the_years_1765_and_1805,_published_in_the_'Imperial_Gazetteer_of_India'_(Vol._XXVI,_Atlas;_1931_revised_edition;_plate_no._28).jpg", "Imperial Gazetteer of India, vol. XXVI, Atlas (1931), plate 28", 5, 1.085, false, 1),
    ["1837"] = ("Imperial_Gazetteer_plate_29.jpg", "Political_maps_of_India_in_the_years_1837_and_1857,_published_in_the_'Imperial_Gazetteer_of_India'_(Vol._XXVI,_Atlas;_1931_revised_edition;_plate_no._29).jpg", "Imperial Gazetteer of India, vol. XXVI, Atlas (1931), plate 29", 5, 1.085, false, 1),
    ["1857"] = ("Imperial_Gazetteer_plate_29.jpg", "Political_maps_of_India_in_the_years_1837_and_1857,_published_in_the_'Imperial_Gazetteer_of_India'_(Vol._XXVI,_Atlas;_1931_revised_edition;_plate_no._29).jpg", "Imperial Gazetteer of India, vol. XXVI, Atlas (1931), plate 29", 5, 1.085, false, 1),
    ["1930"] = ("Imperial_Gazetteer_plate_21.jpg", "Map_of_the_political_divisions_of_British_India,_published_in_the_'Imperial_Gazetteer_of_India'_(Vol._XXVI,_Atlas;_1931_revised_edition;_plate_no._21).jpg", "Imperial Gazetteer of India, vol. XXVI, Atlas (1931), plate 21", 5, 0.91, false, 1),
};
// The maps of India have a band of strong color along each border, a grid of degrees to place them by, and two years side by side on one page.
var india = new Dictionary<string, (int From, int To)> { ["1765"] = (0, 2560), ["1805"] = (2560, 5142), ["1837"] = (0, 2560), ["1857"] = (2560, 5133), ["1930"] = (0, 4918) };
(string Color, bool Band, float R, float G, float B)[] inks =
[
    ("paper", false, 243, 232, 211), ("yellow", false, 238, 220, 160), ("yellow", true, 236, 208, 85), ("pink", false, 227, 188, 182), ("pink", true, 212, 130, 150),
    ("green", false, 210, 206, 155), ("green", true, 182, 180, 90), ("sea", false, 200, 212, 203), ("sea", false, 180, 200, 198),
];
if (args.Length == 0 || !maps.TryGetValue(args[0], out var map)) { Console.Error.WriteLine($"Which map: {string.Join(", ", maps.Keys)}?"); return 1; }
string year = args[0], lists = Path.Combine("data", "empire"), image = Path.Combine("data", "raw", "hre-maps", map.File);
if (!File.Exists(image)) { Console.Error.WriteLine("Run tools/fetch-data.ps1 first, and this in the repository folder."); return 1; }
const string Sea = "~";
static bool Foreign(string name) => name.StartsWith('-');
var inv = CultureInfo.InvariantCulture;
using var bitmap = Page();
int W = bitmap.Width, H = bitmap.Height, N = W * H;
var pixels = bitmap.Pixels;
SKBitmap Page()
{
    using var page = SKBitmap.Decode(image);
    if (india.TryGetValue(args[0], out var half))
    {
        var part = new SKBitmap(half.To - half.From, page.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(part);
        canvas.DrawBitmap(page, -half.From, 0);
        return part;
    }
    return map.Shrink == 1 ? page.Copy(SKColorType.Rgba8888) : page.Resize(new SKImageInfo(page.Width / map.Shrink, page.Height / map.Shrink, SKColorType.Rgba8888, SKAlphaType.Opaque), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
}
static List<(int X, int Y)> Points(string cell) => [.. cell.Split(';').Where(p => p.Trim() != "").Select(p => p.Trim().Split(' ')).Select(p => (int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture)))];

// 1. The color of the paper: the mean of what is not ink, in a small window.
const int Window = 5;
static int Light(SKColor c) => (c.Red * 3 + c.Green * 6 + c.Blue) / 10;
var ink = new bool[N];
for (int y = 0; y < H; y++)
    for (int x = 0; x < W; x++)
    {
        int i = y * W + x;
        ink[i] = Light(pixels[i]) < 100;
    }
// Fine dotted borders are only a little darker than the paper around them.
if (map.FineLines)
{
    const int Around = 6;
    var sum = new long[(W + 1) * (H + 1)];
    for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) sum[(y + 1) * (W + 1) + x + 1] = Light(pixels[y * W + x]) + sum[y * (W + 1) + x + 1] + sum[(y + 1) * (W + 1) + x] - sum[y * (W + 1) + x];
    Parallel.For(0, H, y =>
    {
        for (int x = 0; x < W; x++)
        {
            int l = Math.Max(0, x - Around), r = Math.Min(W, x + Around + 1), u = Math.Max(0, y - Around), d = Math.Min(H, y + Around + 1);
            long mean = (sum[d * (W + 1) + r] - sum[u * (W + 1) + r] - sum[d * (W + 1) + l] + sum[u * (W + 1) + l]) / ((r - l) * (d - u));
            if (Light(pixels[y * W + x]) < mean - 22) ink[y * W + x] = true;
        }
    });
}
// Next to ink the color is blurred.
var blurred = new bool[N];
for (int i = W + 1; i < N - W - 1; i++) blurred[i] = ink[i] || ink[i - 1] || ink[i + 1] || ink[i - W] || ink[i + W];
var paper = new (float R, float G, float B)[N];
var clear = new bool[N]; // enough paper around to know its color
Parallel.For(0, H, y =>
{
    for (int x = 0; x < W; x++)
    {
        float r = 0, g = 0, b = 0;
        int n = 0;
        for (int yy = Math.Max(0, y - Window); yy <= Math.Min(H - 1, y + Window); yy++)
            for (int xx = Math.Max(0, x - Window); xx <= Math.Min(W - 1, x + Window); xx++)
                if (!blurred[yy * W + xx]) { var c = pixels[yy * W + xx]; r += c.Red; g += c.Green; b += c.Blue; n++; }
        if (n >= 12) { paper[y * W + x] = (r / n, g / n, b / n); clear[y * W + x] = true; }
    }
});

// 2. Growing from the points.
var names = new List<string> { "" };
var wanted = new List<(int Row, int State, int X, int Y)>();
int row = 0; // a state with lands in two colors has two rows
foreach (var cells in File.ReadLines(Path.Combine(lists, $"{year}-states.csv")).Skip(1).Where(l => l != "").Select(l => CityTables.SplitCsv(l)))
{
    int s = names.IndexOf(cells[0]);
    if (s < 0) { s = names.Count; names.Add(cells[0]); }
    foreach (var (x, y) in Points(cells[1])) wanted.Add((row, s, x, y));
    row++;
}
// A point may lie on lettering. It moves to the nearest paper in the usual color of its state.
static float Apart((float R, float G, float B) a, (float R, float G, float B) b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
IEnumerable<int> Near(int x, int y, int far) => Enumerable.Range(-far, 2 * far + 1).SelectMany(dy => Enumerable.Range(-far, 2 * far + 1).Select(dx => (X: x + dx, Y: y + dy, Far: dx * dx + dy * dy)))
    .Where(p => p.X >= 0 && p.X < W && p.Y >= 0 && p.Y < H && clear[p.Y * W + p.X] && !blurred[p.Y * W + p.X]).OrderBy(p => p.Far).Select(p => p.Y * W + p.X);
static float Middle(IEnumerable<float> all) { var l = all.Order().ToList(); return l[l.Count / 2]; }
var seeds = new List<(int Row, int State, int Pixel, float R, float G, float B)>();
var palette = new Dictionary<int, (float R, float G, float B)>();
foreach (var points in wanted.GroupBy(w => w.Row))
{
    string name = names[points.First().State];
    bool mixed = name is Sea or "-"; // all kinds of colors
    var colors = points.Select(p => Near(p.X, p.Y, 6).Take(1).ToList()).Where(l => l.Count > 0).Select(l => paper[l[0]]).ToList();
    if (colors.Count == 0) { Console.WriteLine($"  {name}: no paper at {string.Join("; ", points.Select(p => $"{p.X} {p.Y}"))}"); continue; }
    var usual = (R: Middle(colors.Select(c => c.R)), G: Middle(colors.Select(c => c.G)), B: Middle(colors.Select(c => c.B)));
    if (!mixed) palette[points.Key] = usual;
    foreach (var (_, s, x, y) in points)
    {
        var at = Near(x, y, 14).Where(p => mixed || Apart(paper[p], usual) < 36).Take(1).ToList();
        if (at.Count == 0) { Console.WriteLine($"  {names[s]}: no such color at {x} {y}"); continue; }
        var c = paper[at[0]];
        if (!seeds.Any(q => q.Pixel == at[0])) seeds.Add((points.Key, s, at[0], c.R, c.G, c.B));
        else if (seeds.First(q => q.Pixel == at[0]).State != s) throw new InvalidDataException($"{names[s]} and {names[seeds.First(q => q.Pixel == at[0]).State]} have the same point near {x} {y}.");
    }
}
// How far each spot is from the color that fits it best. The shading of one color changes over the page, so only a worse fit than that counts.
var closest = new float[N];
var palettes = new List<(float R, float G, float B)>();
foreach (var c in palette.Values.Concat(seeds.Where(s => !palette.ContainsKey(s.Row) && names[s.State] != Sea).Select(s => (s.R, s.G, s.B)))) if (!palettes.Any(p => Apart(p, c) < 6)) palettes.Add(c);
Parallel.For(0, N, i => { if (clear[i]) closest[i] = palettes.Min(c => Apart(paper[i], c)); });
bool bands = india.ContainsKey(year);
// The hatching makes the colors darker in places, so the brightness counts little.
static float Hue((float R, float G, float B) a, (float R, float G, float B) b) => 2 * Math.Abs(a.R - a.G - b.R + b.G) + Math.Abs(a.G - a.B - b.G + b.B) + 0.2f * Math.Abs(a.R + a.G + a.B - b.R - b.G - b.B) / 3;
var kind = new int[N]; // for the maps with bands: which of the inks is nearest
if (bands) Parallel.For(0, N, i => { if (clear[i]) kind[i] = Enumerable.Range(0, inks.Length).MinBy(k => Hue(paper[i], (inks[k].R, inks[k].G, inks[k].B))); });
if (bands)
{
    // A point on the wrong color would let its state grow into the neighbor.
    var usual = seeds.GroupBy(s => s.State).ToDictionary(g => g.Key, g => names[g.Key] == "-" ? "paper" : g.GroupBy(s => inks[kind[s.Pixel]].Color).MaxBy(c => c.Count())!.Key);
    foreach (var s in seeds.Where(s => inks[kind[s.Pixel]].Color != usual[s.State]).ToList())
    {
        if (names[s.State] is not "-" and not Sea) Console.WriteLine($"  {names[s.State]}: left out {s.Pixel % W} {s.Pixel / W}, which is {inks[kind[s.Pixel]].Color}");
        seeds.Remove(s);
    }
}
var cost = new float[N];
var from = new int[N];
Array.Fill(cost, float.MaxValue);
var queue = new PriorityQueue<int, float>();
for (int k = 0; k < seeds.Count; k++)
{
    cost[seeds[k].Pixel] = 0;
    from[seeds[k].Pixel] = k;
    queue.Enqueue(seeds[k].Pixel, 0);
}
while (queue.TryDequeue(out int p, out float c))
{
    if (c > cost[p]) continue;
    var seed = seeds[from[p]];
    int x = p % W, y = p / W;
    for (int d = 0; d < 4; d++)
    {
        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        int q = ny * W + nx;
        float step = 1;
        if (bands)
        {
            // Two states of one color meet in the middle of their band, because both pay the same to go in.
            if (ink[q] || !clear[q]) step = 3;
            else if (inks[kind[q]].Color != inks[kind[seed.Pixel]].Color) step = 150;
            else if (inks[kind[q]].Band) step = 40;
        }
        else if (ink[q] || !clear[q] || map.FineLines && blurred[q]) step = map.FineLines ? 14 : 6;
        else
        {
            float apart = Apart(paper[q], (seed.R, seed.G, seed.B));
            if (palette.TryGetValue(seed.Row, out var usual)) apart = Math.Min(apart, Apart(paper[q], usual));
            float worse = apart - closest[q];
            if (worse > 4) step += (worse - 4) * 1.5f;
        }
        if (c + step >= cost[q]) continue;
        cost[q] = c + step;
        from[q] = from[p];
        queue.Enqueue(q, c + step);
    }
}
var state = from.Select(k => seeds[k].State).ToArray();
// Single pixels at the edges go with most of their neighbors.
for (int round = 0; round < 3; round++)
{
    var old = (int[])state.Clone();
    Parallel.For(2, H - 2, y =>
    {
        Span<int> seen = stackalloc int[25];
        for (int x = 2; x < W - 2; x++)
        {
            int i = y * W + x;
            if (old[i] == old[i + 1] && old[i] == old[i - 1] && old[i] == old[i + W] && old[i] == old[i - W]) continue;
            int k = 0;
            for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) seen[k++] = old[i + dy * W + dx];
            seen.Sort();
            int best = 0, run = 0, value = old[i];
            for (int j = 0; j < 25; j++) { run = j > 0 && seen[j] == seen[j - 1] ? run + 1 : 1; if (run > best) { best = run; value = seen[j]; } }
            state[i] = value;
        }
    });
}

// The shapes on our map reach out to sea, so the states at the coast do too.
if (names.IndexOf(Sea) is > 0 and int sea)
{
    int reach = (int)(8 / map.KmPerPixel);
    var steps = new int[N];
    var line = new Queue<int>(Enumerable.Range(0, N).Where(i => state[i] != sea && !Foreign(names[state[i]])));
    while (line.TryDequeue(out int p))
    {
        if (steps[p] == reach) continue;
        foreach (int q in new[] { p % W > 0 ? p - 1 : p, p % W < W - 1 ? p + 1 : p, p >= W ? p - W : p, p < N - W ? p + W : p })
            if (state[q] == sea) { state[q] = state[p]; steps[q] = steps[p] + 1; line.Enqueue(q); }
    }
    for (int i = 0; i < N; i++) if (state[i] == sea) state[i] = names.FindIndex(n => Foreign(n));
}

// 3. The place of the map: a conic projection and a slight bend, from the small circles of known cities. Each place also moves with the cities around it.
static double T(double p) => Math.Tan(Math.PI / 4 + p / 2);
double A = (india.ContainsKey(year) ? 12 : 46) * Math.PI / 180, B = (india.ContainsKey(year) ? 32 : 53) * Math.PI / 180, middle0 = india.ContainsKey(year) ? 80 : 12;
double cone = Math.Log(Math.Cos(A) / Math.Cos(B)) / Math.Log(T(B) / T(A)), scale = Math.Cos(A) * Math.Pow(T(A), cone) / cone;
(double X, double Y) Conic(double lon, double lat)
{
    double r = 6371 * scale / Math.Pow(T(lat * Math.PI / 180), cone), t = cone * (lon - middle0) * Math.PI / 180;
    return (r * Math.Sin(t), -r * Math.Cos(t));
}
(double Lon, double Lat) Back(double x, double y)
{
    double r = Math.Sqrt(x * x + y * y);
    return (middle0 + Math.Atan2(x, -y) / cone * 180 / Math.PI, (2 * Math.Atan(Math.Pow(6371 * scale / r, 1 / cone)) - Math.PI / 2) * 180 / Math.PI);
}
double[] Terms(double x, double y) { x = x / 1000 - W / 2000.0; y = y / 1000 - H / 2000.0; return [1, x, y, x * x, x * y, y * y]; }
var places = File.ReadLines(Path.Combine(lists, $"{year}-places.csv")).Skip(1).Where(l => l != "").Select(l => l.Split(','))
    .Select(c => (Name: c[0], Dot: india.ContainsKey(year) ? (X: int.Parse(c[1], inv) + 0.5, Y: int.Parse(c[2], inv) + 0.5) : Circle(int.Parse(c[1], inv), int.Parse(c[2], inv)), Km: Conic(double.Parse(c[3], inv), double.Parse(c[4], inv)))).ToList();
double[][] Fit(List<(string Name, (double X, double Y) Dot, (double X, double Y) Km)> set)
{
    var m = new double[6, 8];
    foreach (var p in set)
    {
        var t = Terms(p.Dot.X, p.Dot.Y);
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
(double X, double Y) Placed(double[][] f, List<(string Name, (double X, double Y) Dot, (double X, double Y) Km)> by, double x, double y)
{
    (double X, double Y) Km(double x, double y) { var t = Terms(x, y); return (t.Zip(f[0], (a, b) => a * b).Sum(), t.Zip(f[1], (a, b) => a * b).Sum()); }
    var (kx, ky) = Km(x, y);
    double all = 0.5, dx = 0, dy = 0, reach = (india.ContainsKey(year) ? 250 : 80) / map.KmPerPixel;
    foreach (var p in by)
    {
        double w = Math.Exp(-(Math.Pow(x - p.Dot.X, 2) + Math.Pow(y - p.Dot.Y, 2)) / (2 * reach * reach));
        if (w < 1e-4) continue;
        var (px, py) = Km(p.Dot.X, p.Dot.Y);
        all += w; dx += w * (p.Km.X - px); dy += w * (p.Km.Y - py);
    }
    return (kx + dx / all, ky + dy / all);
}
var fit = Fit(places);
var off = places.Select(p =>
{
    var others = places.Where(q => q.Name != p.Name).ToList();
    var (x, y) = Placed(Fit(others), others, p.Dot.X, p.Dot.Y);
    return (p.Name, Km: Math.Sqrt(Math.Pow(x - p.Km.X, 2) + Math.Pow(y - p.Km.Y, 2)));
}).OrderByDescending(p => p.Km).ToList();
Console.WriteLine($"{places.Count} cities; each one, placed by the others, is off by {off[off.Count / 2].Km:0.0} km (half of them less), at most: {string.Join(", ", off.Take(8).Select(o => $"{o.Name} {o.Km:0.0}"))}");

// The small circle nearest to a point: a dark ring with paper inside.
(double X, double Y) Circle(int x0, int y0)
{
    double best = double.MinValue;
    (double, double) found = (x0, y0);
    for (int y = y0 - 9; y <= y0 + 9; y++)
        for (int x = x0 - 9; x <= x0 + 9; x++)
            for (int r = map.Ring - 1; r <= map.Ring + 1; r++)
            {
                if (x < r || y < r || x >= W - r || y >= H - r) continue;
                double ring = Enumerable.Range(0, 16).Average(k => (double)Light(pixels[(int)Math.Round(y + r * Math.Sin(k * Math.PI / 8)) * W + (int)Math.Round(x + r * Math.Cos(k * Math.PI / 8))]));
                double middle = (Light(pixels[y * W + x]) * 2 + Light(pixels[y * W + x + 1]) + Light(pixels[y * W + x - 1]) + Light(pixels[(y + 1) * W + x]) + Light(pixels[(y - 1) * W + x])) / 6.0;
                double score = middle - ring - Math.Sqrt((x - x0) * (x - x0) + (y - y0) * (y - y0)) * 2;
                if (score > best) (best, found) = (score, (x + 0.5, y + 0.5));
            }
    return found;
}

// 4. Each line between two states once, so that neighbors fit together.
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
void Walk(int start, int to)
{
    if (!used.Add((start, to))) return;
    used.Add((to, start));
    var path = new List<int> { start, to };
    while (edges[path[^1]].Count == 2 && path[^1] != start)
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
        int reach = ring ? 4 : Math.Min(4, Math.Min(i, n - 1 - i));
        if (reach == 0) return p;
        var near = Enumerable.Range(i - reach, 2 * reach + 1).Select(k => points[ring ? ((k % (n - 1)) + n - 1) % (n - 1) : k]).ToList();
        return new Coordinate(near.Average(q => q.X), near.Average(q => q.Y));
    }).ToArray();
    if (ring) { smooth[^1] = smooth[0].Copy(); int half = n / 2; smooth = [.. DouglasPeuckerLineSimplifier.Simplify(smooth[..(half + 1)], 1), .. DouglasPeuckerLineSimplifier.Simplify(smooth[half..], 1).Skip(1)]; }
    else smooth = DouglasPeuckerLineSimplifier.Simplify(smooth, 1);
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
    int s = At((int)inside.X, (int)inside.Y);
    if (s > 0 && !Foreign(names[s]) && names[s] != Sea) (shapes.TryGetValue(s, out var l) ? l : shapes[s] = []).Add(polygon);
}
var made = shapes.OrderBy(s => names[s.Key], StringComparer.Ordinal).Select(s =>
{
    var g = NetTopologySuite.Operation.Union.UnaryUnionOp.Union(s.Value).Copy();
    g.Apply(new Place(c => { var (x, y) = Placed(fit, places, c.X, c.Y); (c.X, c.Y) = Back(x, y); c.X = Math.Round(c.X, 4); c.Y = Math.Round(c.Y, 4); }));
    g.GeometryChanged();
    return (Name: names[s.Key], Shape: (Geometry)Shapes.Clean(g));
}).ToList();
var lost = names.Skip(1).Where(n => n != Sea && !Foreign(n) && !made.Any(m => m.Name == n)).ToList();
if (lost.Count > 0) throw new InvalidDataException($"No shape for {string.Join(", ", lost)}.");
double overlap = made.Sum(m => TreatyZones.Km2(m.Shape)) - TreatyZones.Km2(TreatyZones.Union(made.Select(m => m.Shape)));
Console.WriteLine($"{made.Count} states, overlap {overlap:0.0} km2, {made.Sum(m => m.Shape.NumPoints)} points");
foreach (var m in made) Console.WriteLine($"  {m.Name}: {TreatyZones.Km2(m.Shape):0} km2, {TreatyZones.Parts(m.Shape).Count()} parts");
made.Add((bands ? "India" : "Holy Roman Empire", Shapes.Clean(TreatyZones.Union(made.Select(m => m.Shape))))); // all that was traced
string output = Path.Combine(lists, $"{year}.geojson");
using (var file = File.Create(output))
using (var w = new System.Text.Json.Utf8JsonWriter(file))
{
    w.WriteStartObject();
    w.WriteString("type", "FeatureCollection");
    w.WriteString("license", "Public domain");
    w.WriteString("attribution", $"{map.Author}, https://commons.wikimedia.org/wiki/File:{map.Page}, modified (outlines traced, placed on the globe and simplified)");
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
        return edge ? new SKColor(220, 0, 200) : Foreign(names[state[i]]) ? new SKColor((byte)(pixels[i].Red / 2), (byte)(pixels[i].Green / 2), (byte)(pixels[i].Blue / 2)) : pixels[i];
    })];
    using (var canvas = new SKCanvas(check))
    using (var paint = new SKPaint { Color = SKColors.Blue, Style = SKPaintStyle.Stroke, StrokeWidth = 2 })
        foreach (var p in places) canvas.DrawCircle((float)p.Dot.X, (float)p.Dot.Y, map.Ring + 4, paint);
    using var file = File.Create(Path.Combine(args[1], $"traced-{year}.png"));
    check.Encode(file, SKEncodedImageFormat.Png, 100);
}
return 0;

sealed class Place(Action<Coordinate> move) : ICoordinateFilter
{
    public void Filter(Coordinate c) => move(c);
}
