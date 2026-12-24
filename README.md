# HistoryVisualized

An interactive globe showing the borders of the world in any year from 3400 BCE to 2024 CE.

## Run it

```powershell
./tools/fetch-data.ps1
dotnet run -c Release --project src/HistoryVisualized.Import
dotnet run --project src/HistoryVisualized.Web
```

Then open http://localhost:5163. The first two commands are needed only once, or after changing the importer.
The importer can rerun a single part: add `-- borders`, `-- cities`, `-- base` or `-- relief`.

After fetching a newer OpenHistoricalMap snapshot, run the importer with `-- commons` first. It looks up the license of
every Wikimedia map the snapshot cites. Maps that have not been looked up are refused.

## How it fits together

- `src/HistoryVisualized.Import` (C#) turns the downloaded data into small files under `wwwroot/data`.
- `src/HistoryVisualized.Web` (C#) serves `wwwroot`. Nothing runs on the server, so that folder can go on any static web host.
- `wwwroot/app.js` draws the globe with MapLibre GL JS (included, BSD-3-Clause).

## Data and licenses

The code is MIT licensed. The map data keeps its own license:

| Data | License | Use |
|---|---|---|
| [Cliopatria 0.2.2](https://github.com/Seshat-Global-History-Databank/cliopatria) | CC BY 4.0 (credit required) | Historical borders |
| [OpenHistoricalMap](https://www.openhistoricalmap.org/copyright) | CC0, some lines CC BY 4.0 | Finer borders in central Europe, historical cities worldwide |
| [Natural Earth 5.1.2](https://www.naturalearthdata.com/) | Public domain | Relief, coasts, rivers, modern borders and cities |

Every imported border and city records its source, version and license. The importer refuses sources whose
license is not on the allowed list in `Provenance.cs`, which keeps GPL, share-alike and noncommercial data out.
OpenHistoricalMap has no single license, so each border line and city is checked by its own tags. Data tagged
share-alike, or copied from OpenStreetMap without a license tag, is refused. So is anything traced from a
Wikimedia Commons map that is not public domain, CC0 or CC BY 4.0 (see `data/commons-licenses.json`). One bad line refuses the whole border, and
the Cliopatria border shows there instead. `data/ohm/refused.json` and `refused-cities.json` list what was refused and why.

Videos made with this map need the credits from the "Sources and licenses" window in their description.
