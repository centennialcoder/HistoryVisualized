# HistoryVisualized

An interactive globe showing the borders of the world in any year from 3400 BCE to 2026 CE.
Cliopatria, the main source of borders, ends in 2024. States of that year are assumed to continue unchanged (`Timeline.LastShown`).

## Run it

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download). The map data is not in the repository, so get it in one of two ways.
Run the commands in the repository folder.

### With the ready-made data

Download `map-data.zip` (about 170 MB) from this repository's Releases page into the repository folder. Then:

```powershell
Expand-Archive map-data.zip src/HistoryVisualized.Web/wwwroot
dotnet run --project src/HistoryVisualized.Web
```

Open http://localhost:5163.

### Building the data yourself

This downloads about 680 MB from the original sources and needs PowerShell and about 2 GB of disk space. It takes a few minutes on a fast connection.

```powershell
./tools/fetch-data.ps1
dotnet run -c Release --project src/HistoryVisualized.Import -- commons
dotnet run -c Release --project src/HistoryVisualized.Import -- wikidata
dotnet run -c Release --project src/HistoryVisualized.Import -- wikipedia
dotnet run -c Release --project src/HistoryVisualized.Import
dotnet run --project src/HistoryVisualized.Web
```

- If Windows blocks the script, run `powershell -ExecutionPolicy Bypass -File tools/fetch-data.ps1` instead.
- .NET 11.0.0 itself sometimes stops the import with `Internal CLR error (0x80131506)`. The old map files are then still in place. Run the command again.
- `commons` looks up the license of every Wikimedia map that OpenHistoricalMap cites. Maps that have not been looked up are refused.
- `wikidata` looks up capitals and city populations.
- `wikipedia` looks up the Wikipedia page of each state in OpenHistoricalMap. The popups of the provinces link to them.
- After changing the importer, only the fifth command is needed. It can rerun a single part: add `-- borders`, `-- cities`, `-- base`, `-- relief` or `-- provinces`. The provinces take 2 minutes and use the finished borders, so they are also made after every import of the borders.
- OpenHistoricalMap and Wikidata change daily, so the result differs a little from the ready-made data. For a newer snapshot,
  delete `data/raw/openhistoricalmap` and run all the commands again.

### Publishing the ready-made data

`dotnet run -c Release --project src/HistoryVisualized.Import -- pack` writes `dist/map-data.zip`, with the credits in `data/CREDITS.txt`.
Attach that file to a GitHub release. Run it again after every import that should be published.

### Putting it on the web

`tools/deploy.ps1` publishes `wwwroot`, with the map data, to [Cloudflare Pages](https://pages.cloudflare.com/). It needs [Node.js](https://nodejs.org) (LTS)
and a free Cloudflare account. Once only:

```powershell
npx.cmd wrangler@4 login
npx.cmd wrangler@4 pages project create historyvisualized --production-branch main --force
```

Then, after every change or import that should go online:

```powershell
./tools/deploy.ps1
```

The script also updates the file versions (`?v=`) in `index.html`, so that browsers do not keep using an old script. Commit that change too.

`./tools/deploy.ps1 -Local` serves the site at http://localhost:8788 the way Cloudflare does, without publishing.
To use your own domain, add it in the Cloudflare dashboard under the project's Custom domains.

## How it fits together

- `src/HistoryVisualized.Import` (C#) turns the downloaded data into small files under `wwwroot/data`.
- `src/HistoryVisualized.Web` (C#) serves `wwwroot`. Nothing runs on the server, so that folder can go on any static web host.
- `wwwroot/app.js` draws the globe with MapLibre GL JS (included, BSD-3-Clause).

[code-explained.md](code-explained.md) explains the code in more detail.

## Borders at the coast

Cliopatria's borders were traced from coarse images, so many stop a few kilometers inland. The importer extends them to
Natural Earth's shoreline, including natural lakes over 1,000 km² (`CoastFitter.cs`). The downloaded file is not changed.

- Only gaps up to 25 km wide between a border and the water are filled. Wider ones may be real.
- Nothing crosses water to land that the state does not hold, except to islets under 100 km² within 10 km of its shore.
- Neighbors keep their own land.
- The areas shown in km² are still Cliopatria's.

## Lakes that changed

Some lakes appear only in the years they existed (`DatedLakes.cs`, which also names the sources of the years):

| Lake | Full size shown | After that |
|---|---|---|
| Aral Sea | until 1986 | what is left of it today |
| Lake Chad | until 1973 | what is left of it today |
| Lop Nur | until 470, and from 1921 to 1963 | dry |
| Lake Texcoco, with the lakes joined to it | until 1899 | drained |

All outlines come from Natural Earth. The real lakes shrank step by step, but there are no free outlines for the years between.
Borders before 1987 reach the old shore of the Aral Sea. After that, its dried bed is divided along the exact modern border.

## Reservoirs

Man-made lakes, such as Lake Nasser, appear in the year they were filled or their dam opened. Most years come from Natural Earth.
`data/reservoirs.csv` adds missing years and corrects wrong ones, with a source on each line. It also lists natural lakes that Natural Earth
calls reservoirs because a dam raised them. Those lines have no year, and the lakes show in every year at today's size.
The import stops if a reservoir has no year and no line. Small man-made lakes that Natural Earth marks as plain lakes may still show too early.

## Borders that still exist today

Many old borders ran where a border runs today, often along a river. Where one of Cliopatria's borders stays within 12 km of
Natural Earth's exact modern border for at least 20 km, the importer moves it onto that line (`BorderSnapper.cs`).
Both neighbors move together. A river that is no longer a border, such as the Po, is handled by the list below.

## Rivers that used to be borders

`data/river-borders.csv` lists rivers that were borders in the past but are not today, such as the Po from 1815 to 1859. Each line gives
the years, a few points along the river, and the treaty or article that names it. In those years, rough borders within 25 km of the river
are moved onto its exact course from Natural Earth. The popup of a moved border names the source.

To add a river, add a line and run the `borders` step. The import stops if a line has no source, or if its points are not on one connected river.
Only add rivers where Cliopatria's border really is close by. Borders in North America since 1783 have their own lists, described next.

## Countries and their vassals

- `data/countries.csv` lists the states that are one country under several governments, so they share a color. `shown as` replaces a name on the map, and `color` sets a color by hand. With a plus in front, the colors of other countries stay as they are. Use two pluses for a land that is only in `added-shapes.csv`: then it does not count as a neighbor either. An equals sign before the pluses only recolors a state and changes nothing in how the two sources are matched, as for the pink church lands of the Empire.
- `data/dependencies.csv` lists the lands under an overlord: `vassal`, `tributary`, `fief`, `mandate`, `protectorate`, `colony`, `dominion`, `occupied`, `member` (of the Holy Roman Empire until 1648) or `imperial state` (after it), with years and a source. The import stops if a line has
  no source or fits no land on the map, and prints the years in which the land has no shape.
- `data/added-shapes.csv` gives a land a shape in years when Cliopatria has none, and takes it from the states in `taken from`. A shape is a state in a year (`Principality of Wallachia 1771`),
  a box of west, south, east and north (`in 20 0 38.9 22`), or a state inside a box. Parts are joined by ` + ` and ` - `. The import stops if the land already has a shape then, or if those states do not hold it.
  With an empty `taken from`, the land gets only the part of the shape that no other land holds.
  A `+` in front of the land adds the shape to what the land already has. `ohm:Kingdom of Hungary 1700` borrows a shape from OpenHistoricalMap, which is finer than Cliopatria. That is the only way its borders get onto the map. Its credits go along by themselves.
  A name that is not a state there in that year is looked up among its provinces, such as `ohm:Province of Upper Silesia 1930`.
  `drawn:Rome -500` takes a shape from `data/drawn-shapes.csv`. `ne:US-VA` is a state or province of today from Natural Earth, by its ISO 3166-2 code. The land `nobody` only takes land away. `outline:Holy Roman Empire` gives the part of a state inside the outline of the Empire. Lines are applied from top to bottom.
- `data/empire` holds the states of the Holy Roman Empire in 1789, in 1648 and around 1400. `dotnet run tools/trace-empire.cs -- 1789` traces them from a map picture into `1789.geojson`, by the names in `1789-states.csv` and the cities in `1789-places.csv`. A line uses them as `drawn:Electorate of Trier 1789`. The same works with 1648 and 1400, and with 1806, 1808 and 1812 for the Confederation of the Rhine. `dotnet run tools/trace-scan.cs -- 1803 FOLDER` does the same for scanned atlas pages: 1475, 1630, 1786 and 1803. It puts a check picture in the folder.
- `data/empire/district-holders.csv` says who held each district of Syria from 2013, Iraq from 1992, Yemen from 2011, Sudan from 2012, Somalia from 1991 and Tigray from 2021, one letter for each year up to 2026. `dotnet run tools/draw-districts.cs` draws the front lines and the Palestinian governorates from it into `districts.geojson`. It needs the district borders of the United Nations (CC BY 3.0 IGO) from data.humdata.org in `data/raw/un-districts`. `dotnet run tools/simplify-districts.cs -- IN OUT` first shrinks such a file to what the map can show at its largest zoom.
- `data/drawn-shapes.csv` holds shapes traced by hand from an old atlas, as points of longitude and latitude, each with its source. They may reach out to sea, because the sea covers them.

## Provinces and states

`data/provinces.csv` lists the provinces of the layer "Provinces and states", with their years and a source. The shape is written as in `added-shapes.csv`. More is possible here:

- The name `*` with a shape such as `ne:BR` stands for all provinces of today's Brazil. A province with a line of its own is left out of it.
- `ohm:Raetia`, without a year, takes every record of that name from OpenHistoricalMap, with its own years. `*` with `ohm:` takes all provinces that it has.
- A minus in front of a name leaves that one out of `ohm:`. The note says why.
- `within` names the states that a province can belong to. If it is empty, the state that holds most of it counts.

A province shows only while it lies inside a country and is not a land of its own on the map.

## North America by treaty

Cliopatria draws the land that each power settled or controlled, so forts appear as small lozenges and unsettled land stays blank.
From 1783 on, the importer replaces that in North America by the borders that treaties and laws set (`TreatyZones.cs` and `TreatyBorders.cs`).
The same goes for Puerto Rico, Guam, the Philippines, Cuba and Hawaii around 1898. The lists are in `data/treaties`:

| File | What it holds |
|---|---|
| `treaties.csv` | Each treaty, the day it took effect, and a link to its text or an article |
| `lines.csv` | Each border line and the article that names it: rivers, parallels, watersheds, and today's borders |
| `zones.csv` | A point inside each area that the lines enclose |
| `owners.csv` | Who held each area, from which treaty on |
| `states.csv` | Name, color and article of each colony that Cliopatria does not have |
| `capitals.csv` | Capitals of the Canadian colonies, and Ottawa until Wikidata has it in 1932 |
| `hudson-bay.geojson` | The watershed of Hudson Bay, made by `tools/hudson-bay.py` from heights (NOAA) and rivers (Natural Earth) |

- **Dates:** the map shows each year as it stood on 1 July, and a treaty counts from the day it took effect, not from its signing. So Louisiana
  is American from 1804, Florida from 1821, Texas from 1846, Oregon from 1847, Alaska from 1867 and Puerto Rico from 1899.
- **Two exceptions to the 1 July rule:** Kuwait is shown as occupied by Iraq in 1990 (August 1990 to February 1991), and Sinai as occupied by Israel in 1956 (October 1956 to March 1957), because otherwise no year would show them.
- **Disputed or shared land** is grey and has its own name: the Yazoo strip until 1795, West Florida from 1804 to 1820, northern Maine until 1842,
  the Oregon Country from 1819 to 1846, the land between the Nueces and the Rio Grande from 1836 to 1847, the Mesilla strip until 1853,
  and the San Juan Islands until 1872.
- **Canada** has its colonies as states of their own, inside the dashed outline of the British Empire: Quebec, from 1792 Upper and Lower Canada, from 1841 the
  Province of Canada, and beside them the Atlantic colonies, Vancouver Island, British Columbia, Rupert's Land and the North-Western Territory.
  Canada appears in 1867. It gets Rupert's Land and the North-Western Territory in 1871 (15 July 1870), British Columbia in 1872 (20 July 1871),
  Prince Edward Island in 1873, the Arctic islands in 1881 and Newfoundland in 1949. It leaves the British Empire's outline in 1932, as in Cliopatria.
  Provinces that Canada made from its own land, such as Manitoba, are not drawn.
- **Capitals** follow the same 1 July rule, so the seat of the Province of Canada moves from Kingston to Montreal, Toronto, Quebec, Toronto, Quebec and Ottawa.
  The lands of the Hudson's Bay Company and the Queen Charlotte Islands have none.
- **Native nations:** a treaty line shows what states agreed among themselves. Much of the land was still held by Native nations, which Cliopatria
  does not draw here after 1782. The popup says so.
- **The Confederacy** keeps the land it controlled each year as Cliopatria draws it, without areas under 3,000 km², and with all of Texas.
- **Left as Cliopatria draws them:** all years before 1783, the Arctic islands before 1881, Alaska before 1825, and Mexico except for its gaps.

The import stops if the lines do not close, or if they enclose an area that has no name.

## City tables

The importer writes two spreadsheets to `wwwroot/data/cities`: `populations.csv` and `capitals.csv`. Each row has its source
and license. The map shows capitals of large states first, then cities by population. A population between two figures up
to 100 years apart is estimated from both. A capital that Wikidata gives without dates counts for the whole life of its
state, but only while it lies inside (or close to) the state's borders.

`data/populations` holds the city lists, which can be edited by hand:

| File | What it has | Form |
|---|---|---|
| `us-census.csv` | US cities, 1790 to 2024 | One line per city, one column per census |
| `canada-census.csv` | Canadian cities, 1834 to 2006 | The same |
| `un-cities.csv` | Urban areas outside Europe, the USA and Canada, 1950 to 2020 | The same, every fifth year |
| `yearbooks.csv` | Cities outside Europe around 1900 and 1925, and towns of the American colonies | One line per figure |
| `cited.csv` | Major cities outside Europe before 1900, and ancient ones | One line per figure |
| `wikidata-cities.csv` | Cities that had 100,000 people, or 20,000 before 1900 | One line per city |

In the first three, an empty field means no figure, and 0 means that the town no longer existed on its own, for example after
joining a neighbor. In `yearbooks.csv` and `cited.csv` every line needs a citation, and says whether the figure is a `count` or an
`estimate`. Take single figures from published works, and never copy a whole table from a source that is not free to use. Where a
source gives a range, the citation says so. Buringh's figures win where they exist, then these lists, then Wikidata, which mostly
fills gaps. The import leaves out towns known never to have reached 5,000 people, unless they were capitals.

City names are written in Roman letters, with the original in parentheses if it is in another script, such as "Beijing (北京)".
`data/native-names.csv` has those originals for cities from the lists, and today's spelling where a list has an old one.
`data/roman-names.csv` has the Roman spelling of historical names that OpenHistoricalMap gives only in another script. The
import prints a warning with each name that is still missing there.

`data/buringh-corrections.csv` repairs mistyped coordinates in the European table. The import stops if an impossible one is left.

## Data and licenses

The code is MIT licensed. The map data keeps its own license:

| Data | License | Use |
|---|---|---|
| [Cliopatria 0.2.2](https://github.com/Seshat-Global-History-Databank/cliopatria) | CC BY 4.0 (credit required) | Historical borders |
| [OpenHistoricalMap](https://www.openhistoricalmap.org/copyright) | CC0, some lines CC BY 4.0 | Finer shapes for borders and provinces in and around central Europe, historical cities worldwide |
| [Treaty borders](data/treaties), our own list | CC0 | Borders of the United States, Canada and their neighbors since 1783 |
| [USGS Watershed Boundary Dataset](https://www.usgs.gov/national-hydrography/watershed-boundary-dataset) | Public domain | The Continental Divide and other watersheds that treaties named |
| [Historical Atlas](https://maps.lib.utexas.edu/maps/historical/history_shepherd_1911.html), William R. Shepherd, 1911 | Public domain | Rome before 338 BCE, the peoples of central and southern Italy until 264 BCE, and states of Italy, 1160 to 1798 |
| [Atlas of the Historical Geography of the Holy Land](https://archive.org/details/atlasofhistorica00smit), G. A. Smith and J. G. Bartholomew, 1915 | Public domain | Herod's kingdom and its successors, 36 BCE to 92 CE |
| [HRR 1789](https://commons.wikimedia.org/wiki/File:HRR_1789.png), Ziegelbrenner, Wikimedia Commons | CC BY 2.5 (credit required) | States of the Holy Roman Empire, 1720 to 1802 |
| [HRR 1648](https://commons.wikimedia.org/wiki/File:HRR_1648.png), Ziegelbrenner, Wikimedia Commons | CC BY 2.5 (credit required) | States of the Holy Roman Empire, 1649 to 1719, and some of them to 1792 |
| [Rheinbund 1806](https://commons.wikimedia.org/wiki/File:Rheinbund_1806,_political_map.png), [Rheinbund 1808](https://commons.wikimedia.org/wiki/File:Rheinbund_1808,_political_map.png) and [Rheinbund 1812](https://commons.wikimedia.org/wiki/File:Rheinbund_1812,_political_map.png), Ziegelbrenner, Wikimedia Commons | CC BY 2.5 (credit required) | States of the Confederation of the Rhine and their neighbors, 1806 to 1813 |
| [HRR 1400](https://commons.wikimedia.org/wiki/File:HRR_1400.png), Ziegelbrenner, Wikimedia Commons | CC BY 2.5 (credit required) | States of the Holy Roman Empire, 1390 to 1459 |
| Germany in the [year 1000](https://commons.wikimedia.org/wiki/File:Germany_in_the_year_1000_%28Droysen%29.jpg), in the [Hohenstaufen age](https://commons.wikimedia.org/wiki/File:Professor_G._Droysens_Allgemeiner_historischer_Handatlas_1886_%28134037781%29.jpg), and in the [14th](https://commons.wikimedia.org/wiki/File:Deutschland_im_XIV._Jahrhundert.jpg), [15th](https://commons.wikimedia.org/wiki/File:Deutschland_im_XV._Jahrhundert.jpg), [16th](https://commons.wikimedia.org/wiki/File:Deutschland_im_XVI._Jahrhundert.jpg), [17th](https://commons.wikimedia.org/wiki/File:Deutschland_im_XVII._Jahrhundert.jpg) and [18th century](https://commons.wikimedia.org/wiki/File:Deutschland_im_XVIII._Jahrhundert.jpg), Gustav Droysen, 1886 | Public domain | States of the Holy Roman Empire, 965 to 1389 and 1460 to 1648, and small ones 1763 to 1802 |
| [Germany and the German Confederation, 1815 to 1866](https://commons.wikimedia.org/wiki/File:%28Meyer%29_Germany_and_German_Confederation,_1815-1866.jpg), Meyers Historischer Handatlas, 1911 | Public domain | German states, 1814 to 1870 |
| [Germany and Italy in 1803](https://commons.wikimedia.org/wiki/File:Putzger_-_Deutschland_und_Italien_1803.jpg), F. W. Putzger, 1895 | Public domain | States of the Holy Roman Empire, 1803 to 1805 |
| India in [1765 and 1805](https://commons.wikimedia.org/wiki/File:Political_maps_of_India_in_the_years_1765_and_1805%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._28%29.jpg), [1837 and 1857](https://commons.wikimedia.org/wiki/File:Political_maps_of_India_in_the_years_1837_and_1857%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._29%29.jpg) and [about 1930](https://commons.wikimedia.org/wiki/File:Map_of_the_political_divisions_of_British_India%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._21%29.jpg), Imperial Gazetteer of India, Atlas, 1931 | Public domain | States of India, 1765 to 1946 |
| [Growth of Brandenburg-Prussia](https://commons.wikimedia.org/wiki/File:Growth_of_Brandenburg-Prussia.png), G. Droysen, 1886 | Public domain | Prussia and Warmia, 1467 to 1771 |
| [Herzogtum Warschau 1809](https://commons.wikimedia.org/wiki/File:Herzogtum-Warschau.png), Ziegelbrenner, Wikimedia Commons | CC BY 2.5 (credit required) | Duchy of Warsaw, and the south and east of Congress Poland until 1914 |
| [Hamas territorial control in Gaza, January 2026](https://commons.wikimedia.org/wiki/File:Hamas_territorial_control_in_Gaza%2C_January_2026.jpg), Evaporation123, Wikimedia Commons | CC0 | The line in Gaza in 2026, moved to the size of June 2026 |
| [Administrative boundaries (COD-AB)](https://data.humdata.org/dataset/cod-ab-syr) of Syria, Iraq, Yemen, Sudan, Somalia, Ethiopia and the State of Palestine, United Nations OCHA | CC BY 3.0 IGO (credit required) | Front lines in Syria, Iraq, Yemen, Sudan, Somalia and Ethiopia since 1991, and the Palestinian governorates |
| [ETOPO 2022](https://doi.org/10.25921/fd45-gt74), NOAA | CC0 | Heights, for the watershed of Hudson Bay |
| [European urban population](https://doi.org/10.17026/DANS-XZY-U62Q), Eltjo Buringh | CC0 | Populations of 2,261 European cities, 700 to 2000 |
| US census, from the [Census Bureau](https://www.census.gov/library/working-papers/1998/demo/POP-twps0027.html) and [Stanford's compilation](https://github.com/cestastanford/historical-us-city-populations) | Public domain | Populations of US cities, 1790 to 2024 |
| [Canadian census](data/populations/canada-census.csv), our own list from the printed volumes | CC0; the source, Statistics Canada, must be named | Populations of Canadian cities, 1834 to 2006 |
| [World Urbanization Prospects 2018](https://population.un.org/wup/), United Nations | CC BY 3.0 IGO (credit required) | Urban areas outside Europe, the USA and Canada since 1950 |
| [Old year-books](data/populations/yearbooks.csv), our own list | CC0 | City sizes around 1900 and 1925, each with the book it comes from |
| [Cited city sizes](data/populations/cited.csv), our own list | CC0 | Populations of major cities outside Europe, and of ancient Rome, each with the work it comes from |
| [Wikidata](https://www.wikidata.org/) | CC0 | Capitals, other populations and English city names |
| [Natural Earth 5.1.2](https://www.naturalearthdata.com/) | Public domain | Relief, coasts, rivers, modern borders, provinces and states of today, and cities |

Every imported border and city records its source, version and license. The importer refuses sources whose
license is not on the allowed list in `Provenance.cs`, which keeps GPL, share-alike and noncommercial data out.
OpenHistoricalMap has no single license, so each border line and city is checked by its own tags. Data tagged
share-alike, or copied from OpenStreetMap without a license tag, is refused. So is anything traced from a
Wikimedia Commons map that is not public domain, CC0 or CC BY 4.0 (see `data/commons-licenses.json`). One bad line refuses the whole border, so
`added-shapes.csv` cannot use it. Made-up test cities are left out too. `refused.json` in `data/borders`, `data/cities` and `data/provinces` lists what was refused and why.

Videos made with this map need the credits from the "Sources and licenses" window in their description.
