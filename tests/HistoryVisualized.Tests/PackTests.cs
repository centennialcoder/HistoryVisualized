using System.IO.Compression;
using System.Text.Json;
using HistoryVisualized.Import;
using Xunit;

namespace HistoryVisualized.Tests;

public sealed class PackTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hv-pack").FullName;
    private string Data => Path.Combine(dir, "data");
    private string Zip => Path.Combine(dir, "dist", "map-data.zip");
    public void Dispose() => Directory.Delete(dir, recursive: true);

    private void Put(string name, string text)
    {
        string path = Path.Combine(Data, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private void PutAll()
    {
        foreach (string name in new[] { "borders/index.json", "cities/places.json", "cities/others.json", "base/ocean-10m.json", "base/lake-years.json", "base/river-names.json", "relief/0/0/0.webp" })
            Put(name, "{}");
        Put("sources.json", JsonSerializer.Serialize(Sources.All, BorderImporter.Json));
        Put("ohm/index.json", """{"credits":["Mapper A"]}""");
        Put("ohm/city-credits.json", """["Mapper A","Mapper B"]""");
    }

    [Fact]
    public void ZipHoldsTheDataAndEveryCredit()
    {
        PutAll();
        DataPacker.Run(Data, Zip);
        using var zip = ZipFile.OpenRead(Zip);
        Assert.NotNull(zip.GetEntry("data/relief/0/0/0.webp"));
        using var reader = new StreamReader(zip.GetEntry("data/CREDITS.txt")!.Open());
        string credits = reader.ReadToEnd();
        Assert.All(Sources.All, s => { Assert.Contains(s.Attribution, credits); Assert.Contains(s.LicenseUrl, credits); });
        Assert.Contains("- Mapper B", credits);
        Assert.Equal(2, credits.Split("- Mapper A").Length);
    }

    [Fact]
    public void RefusesHalfFinishedData()
    {
        PutAll();
        File.Delete(Path.Combine(Data, "ohm", "index.json"));
        var e = Assert.Throws<InvalidOperationException>(() => DataPacker.Run(Data, Zip));
        Assert.Contains("ohm/index.json", e.Message);
        Assert.False(File.Exists(Zip));
    }
}
