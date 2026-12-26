using System.Text.RegularExpressions;

namespace HistoryVisualized.Import;

/// <summary>Picks the English name to write along a river.</summary>
public static partial class RiverNames
{
    // Natural Earth's English names that are damaged, still in a local language, or unclear without the word "River".
    private static readonly Dictionary<string, string> Better = new()
    {
        ["Abay"] = "Blue Nile", ["Al Furat"] = "Euphrates", ["Amazonas"] = "Amazon", ["Bénoué"] = "Benue", ["Black"] = "Black River",
        ["Courantyne"] = "Corantijn", ["Damqogkanbab"] = "Brahmaputra", ["Dicle"] = "Tigris", ["Dnepre"] = "Dnieper", ["Drau"] = "Drava",
        ["Ergun"] = "Argun", ["Ertis"] = "Irtysh", ["Esil"] = "Ishim", ["Firat"] = "Euphrates", ["Ghäghara"] = "Ghaghara", ["Glma"] = "Glomma",
        ["Glåma"] = "Glomma", ["Godävari"] = "Godavari", ["Green"] = "Green River", ["Huang"] = "Yellow River", ["Kiz?lirmak"] = "Kızılırmak",
        ["Maas"] = "Meuse", ["Mahäna Nadï"] = "Mahanadi", ["Mosel"] = "Moselle", ["Nemunas"] = "Neman",
        ["Nizhnyaya Tunguska"] = "Lower Tunguska", ["Nu"] = "Salween", ["Podkamennaya Tunguska"] = "Stony Tunguska",
        ["R. des Outaouais"] = "Ottawa", ["Red"] = "Red River", ["Rhein"] = "Rhine", ["Severnaya Dvina"] = "Northern Dvina",
        ["Tajo"] = "Tagus", ["Tisa"] = "Tisza", ["Truma"] = "Struma", ["Vilija"] = "Neris", ["White"] = "White River", ["Wusuli"] = "Ussuri",
        ["Verkhniy Yenisey"] = "Upper Yenisei", ["Yenisey"] = "Yenisei",
        ["Yellow"] = "Yellow River", ["Zapadnaya Dvina"] = "Daugava",
        // Names that lost their accented letters in both languages.
        ["Byk Menderes"] = "Büyük Menderes", ["Chirrip del Atlntico"] = "Chirripó del Atlántico", ["Grande Rivire de la Baleine"] = "Great Whale",
        ["Gta lv"] = "Göta älv", ["Klarlven"] = "Klarälven", ["Lule lv"] = "Lule älv", ["Mlzes"] = "Mélèzes", ["Motala strm"] = "Motala ström",
        ["ngermanlven"] = "Ångermanälven", ["Pend Orielle"] = "Pend Oreille", ["Pnuco"] = "Pánuco", ["Purificacin"] = "Purificación",
        ["Rhne"] = "Rhône", ["Ro Grande de Matagalpa"] = "Río Grande de Matagalpa", ["Ro Grande de Santiago"] = "Río Grande de Santiago",
        ["Santa Mara"] = "Santa María", ["Schelde"] = "Scheldt", ["Skelleftelven"] = "Skellefteälven", ["Stora Lule lv"] = "Stora Lule älv",
        ["Tornelven"] = "Torneälven", ["Zncara"] = "Záncara",
    };

    /// <summary>The name to show, or null for none. Canals get none, because nearly all are far younger than most years on the map.</summary>
    public static string? Label(string? name, string? english)
    {
        name = Tidy(name);
        english = Tidy(english);
        // Some English names lost their accented letters, as in "Rhne". The local name still has them.
        string label = english == "" || english == NotAscii().Replace(name, "") ? name : english;
        if (label == "" || Canal().IsMatch(label)) return null;
        return Better.GetValueOrDefault(label, label);
    }

    private static string Tidy(string? text) => Spaces().Replace(text ?? "", " ").Trim();

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[^\x00-\x7F]")] private static partial Regex NotAscii();
    [GeneratedRegex(@"\b(Canal|Channel|Csatorna)\b", RegexOptions.IgnoreCase)] private static partial Regex Canal();
}
