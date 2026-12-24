using BitMiracle.LibTiff.Classic;
using SkiaSharp;

namespace HistoryVisualized.Import;

/// <summary>Cuts the Natural Earth relief image (plain longitude/latitude grid) into the tile grid MapLibre loads.</summary>
public static class ReliefTiler
{
    private const int TileSize = 512, MaxZoom = 5;

    /// <summary>Latitude at a vertical position in the tile grid, 0 = top and 1 = bottom.</summary>
    public static double Latitude(double y) => Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y))) * 180 / Math.PI;

    public static void Run(string input, string output)
    {
        Sources.Require(Sources.NaturalEarth);
        var (pixels, width, height) = Read(input);
        // Leave some cores free so the PC stays usable.
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 3 / 4) };
        var tiles = from z in Enumerable.Range(0, MaxZoom + 1)
                    from x in Enumerable.Range(0, 1 << z)
                    from y in Enumerable.Range(0, 1 << z)
                    select (z, x, y);
        Parallel.ForEach(tiles.Reverse().ToArray(), options, t =>
        {
            string dir = Path.Combine(output, $"{t.z}", $"{t.x}");
            Directory.CreateDirectory(dir);
            using var bitmap = Render(pixels, width, height, t.z, t.x, t.y);
            using var data = bitmap.Encode(SKEncodedImageFormat.Webp, 82);
            using var file = File.Create(Path.Combine(dir, $"{t.y}.webp"));
            data.SaveTo(file);
        });
        Console.WriteLine($"relief: zoom 0-{MaxZoom} from {width}x{height}");
    }

    private static SKBitmap Render(byte[] src, int width, int height, int z, int tx, int ty)
    {
        double world = TileSize * (double)(1 << z);
        int n = (int)Math.Ceiling(width / world); // samples per axis, so low zooms average instead of skipping
        var colors = new SKColor[TileSize * TileSize];
        var rows = new int[n];
        for (int py = 0; py < TileSize; py++)
        {
            for (int s = 0; s < n; s++)
            {
                double lat = Latitude((ty * (double)TileSize + py + (s + 0.5) / n) / world);
                rows[s] = Math.Clamp((int)((90 - lat) / 180 * height), 0, height - 1);
            }
            for (int px = 0; px < TileSize; px++)
            {
                int r = 0, g = 0, b = 0;
                for (int s = 0; s < n; s++)
                {
                    int col = Math.Min(width - 1, (int)((tx * (double)TileSize + px + (s + 0.5) / n) / world * width));
                    foreach (int row in rows)
                    {
                        int i = (row * width + col) * 3;
                        r += src[i]; g += src[i + 1]; b += src[i + 2];
                    }
                }
                int count = n * n;
                colors[py * TileSize + px] = new SKColor((byte)(r / count), (byte)(g / count), (byte)(b / count));
            }
        }
        return new SKBitmap(TileSize, TileSize, SKColorType.Rgba8888, SKAlphaType.Opaque) { Pixels = colors };
    }

    private static (byte[] Pixels, int Width, int Height) Read(string path)
    {
        using var tiff = Tiff.Open(path, "r") ?? throw new InvalidDataException($"Cannot open {path}");
        int width = tiff.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
        int height = tiff.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        int stride = tiff.ScanlineSize();
        if (tiff.IsTiled() || stride != width * 3)
            throw new InvalidDataException("Expected an untiled 8-bit RGB image.");
        var pixels = new byte[(long)stride * height];
        var line = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            if (!tiff.ReadScanline(line, y)) throw new InvalidDataException($"Cannot read row {y}.");
            Buffer.BlockCopy(line, 0, pixels, y * stride, stride);
        }
        return (pixels, width, height);
    }
}
