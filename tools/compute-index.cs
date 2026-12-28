#:project ../src/HistoryVisualized.Import/HistoryVisualized.Import.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// Works out the development index in data/economy from the figures there. Run in the repository folder: dotnet run tools/compute-index.cs
using HistoryVisualized.Import;

string folder = Path.Combine("data", "economy"), web = Path.Combine("src", "HistoryVisualized.Web", "wwwroot", "data");
if (!File.Exists(Path.Combine(folder, "index-states.csv")))
{
    Console.Error.WriteLine("Run this in the repository folder.");
    return 1;
}
DevelopmentIndex.Run(folder, web);
return 0;
