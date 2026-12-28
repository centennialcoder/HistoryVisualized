#:project ../src/HistoryVisualized.Import/HistoryVisualized.Import.csproj
// Writes the economic figures in data/economy from the downloaded sources. Run in the repository folder: dotnet run tools/import-economy.cs
using HistoryVisualized.Import;

string workbook = Path.Combine("data", "raw", "maddison", "mpd2023.xlsx");
if (!File.Exists(workbook))
{
    Console.Error.WriteLine($"{workbook} is missing. Run this in the repository folder, after tools/fetch-data.ps1.");
    return 1;
}
Maddison.Run(workbook, Path.Combine("data", "economy"));
return 0;
