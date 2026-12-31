# How the code works

This is a tour of the code for someone who wants to understand or change it. To run the program, see the [README](README.md).

## The main idea

All the hard work is done once, ahead of time. A C# program (the *importer*) turns large downloaded files into small ones that a
browser can load quickly. The web page then only picks the right files for a year and draws them.

```mermaid
flowchart LR
    A[Downloaded sources<br>data/raw] --> B[Importer<br>C#]
    L[Hand-made lists<br>data] --> B
    B --> C[Map files<br>wwwroot/data]
    C --> D[Web server<br>C#, only serves files]
    D --> E[Map page<br>JavaScript + MapLibre]
```

Because the server does no calculations, the `wwwroot` folder can also be put on any host for static websites.

| Folder | What it holds |
|---|---|
| `tools/fetch-data.ps1` | Downloads the sources into `data/raw` |
| `data/` | Small files kept in git: city lists, corrections, license lookups |
| `src/HistoryVisualized.Import` | The importer |
| `src/HistoryVisualized.Web` | The web server, and the map page in `wwwroot` |
| `tests/HistoryVisualized.Tests` | Automated tests for the importer |

## Three ideas used everywhere

**Years.** A year is one whole number: 1839 is 1839 CE and -44 is 44 BCE. There is no year 0, so the code uses `Timeline.Next` and
`Timeline.Previous` (or `addYears` in JavaScript) instead of adding 1. Every border, city record and capital has a `from` and a `to` year,
and it is on the map if the shown year lies between them, both included.

**Records.** A state is not one shape. It has a new record each time its borders change, so the Papal States appear many times
with different years.

**Sources.** Each kind of data must name its source and license. `Provenance.cs` lists the sources and the only licenses allowed:
CC0, public domain, CC BY 4.0, CC BY 3.0 IGO, CC BY 2.5 and MIT. `Sources.Require` stops the import if a source has any other license.

## The importer

`Program.cs` is the starting point. With no arguments it runs the first four of these steps at the same time, and then the last:

| Step | Code | Result in `wwwroot/data` |
|---|---|---|
| `borders` | `BorderImporter.cs`, `OhmImporter.cs` | `borders/` |
| `cities` | `CityImporter.cs`, `CityTables.cs` | `cities/` |
| `base` | `BaseImporter.cs`, `OceanCutter.cs`, `RiverLabels.cs` | `base/`: sea, lakes, rivers, modern borders and cities |
| `relief` | `ReliefTiler.cs` | `relief/`: the shaded background, cut into image tiles |
| `provinces` | `Provinces.cs` | `provinces/`: the borders inside a country. It reads the finished borders, so it also runs after `borders` |

Four more commands are run separately:

- `commons` looks up the license of each Wikimedia map that OpenHistoricalMap cites.
- `wikidata` looks up capitals and city populations.
- `wikipedia` looks up the Wikipedia page of each state in OHM: English, or else German, Italian or French. The popups of the provinces link to them.
- `pack` zips the finished map files together with their credits.

### Borders, step by step

There is one set of borders, made from two sources. **Cliopatria** covers the whole world but is rough. **OpenHistoricalMap** (OHM) is much finer, and is
downloaded for central Europe only. Its shapes are used only where a line of `data/added-shapes.csv` asks for one. `BorderImporter.Run` does the following:

1. **Read Cliopatria.** Some records are groups, such as "(Holy Roman Empire)". If their members are on the map at the same time,
   the group becomes an *umbrella*, drawn as a dashed outline.
2. **Continue to today.** Cliopatria ends in 2024. States that still exist then are assumed to continue to `Timeline.LastShown`.
3. **Move borders onto rivers that used to be borders** (`RiverBorders.cs`).
4. **Align with modern borders** (`BorderSnapper.cs`).
5. **Extend to the coast** (`CoastFitter.cs`).
6. **Read the OHM borders** (`OhmImporter.cs`), to take shapes from in step 9. Provinces are read only if the list names one.
7. **Choose colors** (`Palette.cs`), one for each country in `data/countries.csv` whatever its government.
8. **Give North America to the states that held it by treaty** (`TreatyZones.cs`, `TreatyBorders.cs`).
9. **Correct shapes, and fill in lands that the source leaves out in some years** (`AddedShapes.cs`), from `data/added-shapes.csv`.
10. **Mark the lands under an overlord** (`Dependencies.cs`), from `data/dependencies.csv`.
11. **Write the files.**

Steps 3, 4, 5, 8 and 9 improve the rough outlines. They never change the downloaded files.

#### Aligning with modern borders: `BorderSnapper`

Many old borders ran where a border runs today. If a rough border stays within 12 km of an exact modern one for at least 20 km,
it is moved onto it.

The difficult part is moving two neighbors without opening a gap between them. In Cliopatria, neighbors share exactly the same
points along their common border. So the code collects every edge of every outline once, decides once per edge whether it moves, and then
rebuilds all outlines from those decisions. Both neighbors always get the same answer.

To replace an edge, it finds the shortest way along the modern border between the two places nearest to the edge's ends.
Small areas that would be squashed keep their old outline.

#### Rivers that used to be borders: `RiverBorders`

`data/river-borders.csv` names the rivers, the years and the source. For each river, the code finds the way along Natural Earth's
river lines between the listed points. `BorderSnapper` then moves the borders of those years onto it, with a wider reach (25 km),
because a source says that the border was this river.

A neighbor that outlives the listed years moves too if it shares the border, or a gap would open. Points on a listed river are then left alone when the
borders are aligned with modern ones.

#### Extending to the coast: `CoastFitter`

Rough borders often stop a few kilometers inland. The code grows both the state and the sea by 12.5 km, joins them, and shrinks the
result by 12.5 km. This fills gaps narrower than 25 km and leaves wider ones open.

It then removes what the state should not get: land across the water, and land that a neighbor holds. Borders are pushed a
little way out to sea. That looks wrong on its own, but the map draws the sea on top, so the visible edge is the exact coastline.

The world is handled in squares of 5 degrees, because shapes on a globe can only be measured simply within a small area.

`DatedLakes.cs` does the same once more for the old shore of the Aral Sea, only for records that start before 1987.
Later records get the dried seabed, split along Natural Earth's modern border: each part goes to the state that holds most of the shore around it.

#### North America by treaty: `TreatyZones` and `TreatyBorders`

`TreatyZones` draws the lines of `data/treaties/lines.csv` over North America. Together they cut the land into about 40 zones, such as
"louisiana" or "gadsden". No two treaties ever divided a zone, so each zone always belongs to exactly one state. That is why the
borders of neighbors can have no gap or overlap.

A line is a list of points, or it follows a river, a state line, a watershed or today's border between two points. Zones reach a little way out to
sea, like the borders of `CoastFitter`. Islands, also those in the Great Lakes, belong to the zone they lie in.

`TreatyBorders` then goes through the years. In each stretch of years in which nothing changes, it takes the zones out of every Cliopatria
record and adds them to the state that held them. A record is split where this changes during its years. Umbrellas such as "(British Empire)" get
the land of their members. Colonies that Cliopatria lacks come from `states.csv`, which also says until when they belong to the British Empire. `LandArea.cs` works out the new size in km², without the sea and large lakes.

#### Reading OpenHistoricalMap: `OhmImporter`

In OHM, a border is a set of separate lines. `Rings.cs` joins them end to end into closed outlines. If a line is missing, the
whole border is refused, because guessing would be wrong.

`OhmLicense.cs` checks the license of the border and of each of its lines. One line with an unsuitable license refuses the
whole border. The reasons are saved in `borders/refused.json`.

`OhmDate.cs` turns full dates into years. The map shows each year as it stood on 1 July, so a border that changed in March
1815 already shows its new shape in 1815.

#### Colors: `Palette`

Each country keeps one color for its whole history. `data/countries.csv` says which states are the same country under another
government or name, such as the French monarchy, republics and empires. Britain, France and the United States have a color chosen by hand there.
There are 28 colors for far more states, so colors repeat. Starting with the largest states, each one gets the color that differs most from states
nearby at the same time. The states of OHM count as neighbors too, although they are not drawn: without them, the colors of the whole map would change. A land too close to the color of its overlord then gets another one, so its band can be seen. This repeats until nothing changes, because an overlord can be a vassal itself, as Egypt was.

#### Lands missing in some years: `AddedShapes`

Cliopatria gives Wallachia to Russia while Russian troops were there, and shows Egypt from 1885 on only as part of British Africa. `data/added-shapes.csv` brings such lands back
with a shape from another year. The new land is the part of that shape that the listed states hold, so its other neighbors do not change.
A line can also borrow a shape from OpenHistoricalMap, or add land to a state that is already there. Hungary from 1547 on is made that way: its outline is
borrowed, but only the land that Austria holds in Cliopatria at the time goes into it, so the front with the Ottomans still moves.

Where neither source is right, a line takes a shape from `data/drawn-shapes.csv` instead. Early Rome is made that way, because Cliopatria's Rome lay beside the city until 338 BCE. So is Herod's kingdom.
The popup then names the atlas.

The Holy Roman Empire comes from fifteen maps, traced into `data/empire`. `tools/trace-empire.cs` traced six map pictures: 1400 (used from 1390 to 1459), 1648 (1649 to 1719), 1789 (1720 to 1802), and for the Confederation of the Rhine 1806 (1806 and 1807), 1808 (1808 to 1810) and 1812 (1810 to 1813). No map for 1701 to 1762 could be used, so both reach into those years, and lines of their own change the owners. Small states that the map of 1789 leaves out have the shapes of 1648 until 1762, and mostly those of 1786 from 1763 to 1802. For each, the last lines of `data/added-shapes.csv` first give
everything that the map covers to the small members, and then each state its own part. The order matters: the lines before them hold the older shapes.

Scanned pages of old atlases have no flat colors, so `tools/trace-scan.cs` traces them in another way: each state grows from points in `data/empire/1803-states.csv` until another color fits the paper better. It made 1000 (used from 965 to 1180), 1240 (used from 1181 to 1299; the scan is so large that it is traced at half its size), 1375 (used from 1300 to 1389, until 1349 with some lands of 1240 that lasted so long), 1475 (used from 1460 to 1500), 1547 (1501 to 1617), 1630 (1618 to 1648), 1786 (small states, 1763 to 1802), 1803 (1803 to 1805), and for the German Confederation 1850 (1814 to 1870).
Where such a scan has one color for two neighbors and no clear line, `added-shapes.csv` takes the shape from the map of 1648 or 1475. The map of 1803 leaves small states without a name; they have the shapes of 1789 and 1786.
`Sources.TracedYears` lists the maps in use, and `Sources.TracedFrom` the atlas that the popup names.

The British colonies in America and Australia are inside one large shape in Cliopatria. Their borders are those of the states of today (`ne:US-VA` for Virginia), cut to the land that Britain held in that year.
A province from Natural Earth ends at the beach, so `AddedShapes.ReadProvinces` lets it reach out to sea like the other shapes.

#### Vassals and other lands under an overlord: `Dependencies`

`data/dependencies.csv` lists who was under whom, in which years, and as what. The importer cuts a land's record where its status changes.
A vassal has its overlord's color and a dashed band in its own. A tributary or a fief of France has its own color and a band in its overlord's.
A member of the Holy Roman Empire is drawn like a vassal until 1648. From 1649 it is an `imperial state`, with its own color and no band, inside the dashed outline.
`Outlines.cs` makes that outline out of the members, so it follows the borders on the map. For states that are only partly inside, such as Prussia, `added-shapes.csv` has a line that starts with `outline:`.
The class `occupied` is for a land that kept its own government under foreign troops. It looks like a vassal, but the popup says "Occupied by".
A chunk holds two more kinds of shapes for these lands. `12-shore` is record 12 without the sea, because the sea would cover a band along the coast.
`12-34` is the border between 12 and 34, which have the same overlord or are vassal and overlord. The page paints over it when the "Vassals and autonomous lands" layer is off.

#### The files it writes

- `index.json` holds everything except the shapes: name, years, color, label position, area, source and license.
- `0.json`, `1.json` and so on (called *chunks*) hold the shapes. A chunk has 120 records, in order of start year.

The page loads the index once, and loads a chunk only when it needs one of its shapes.
Index and chunks carry the same `import` stamp. The numbers of states change with every import, so if the stamps differ, the page reloads instead of
giving a shape the name of another state.

### Provinces and states: `Provinces`

`data/provinces.csv` lists the provinces. For each one, `Fit` goes through the years and finds the country that holds most of it.
It leaves out years in which the map has the province as a land of its own, or no country holds half of it.

Only the inside borders are written. `Inner` takes the outline of the province and cuts off what lies within 0.2 degrees of the country's border,
because two sources never agree exactly and the border would be drawn twice. A short straight piece then joins the line to the border.

`Tiles` cuts the lands into squares of five degrees. Squares with the same content are one object, so a change in Siberia costs nothing in Poland.

### Cities, step by step

City information comes from several sources that spell names differently and disagree about positions. `CityTables.cs`
joins it into *places*. A place is one spot on the map, with its dated names, its population figures and the periods when it was a capital.

- **Matching:** names are compared in lower case without accents, and must be close together. A shared Wikidata number also counts.
- **Which population wins:** Buringh's European table, then the lists in `data/populations` in the order that `CityImporter.cs` reads them, then
  Wikidata. A later source only adds years that the earlier ones do not cover. A figure of 0 marks the end of a town that joined another.
- **What is left out:** towns known never to have reached 5,000 people, unless they were capitals.
- **Names:** `LabelOf` puts the original after the Roman spelling when it is in another script. The spellings come from `data/roman-names.csv` and
  `data/native-names.csv`. The map and the popups show `label`, everything else uses `name`.
- **Capitals:** OHM's own capital for a border wins. Otherwise Wikidata's is used, but only if it lies inside or close to the state's border in
  those years. The Canadian colonies are not in Cliopatria, so their capitals come from `data/treaties/capitals.csv`.

`populations.csv` and `capitals.csv` hold the same information as spreadsheets. The map does not use them.

### The base map

- `OceanCutter.cs` cuts the sea into pieces of at most about 1,500 points. As one huge shape with thousands of islands, it was drawn wrongly, with strips
  of sea across India.
- `DatedLakes.cs` gives four old lakes, such as the Aral Sea, their years, and the lakes left of them their first year. The page shows a lake only in its years.
- `Reservoirs.cs` gives man-made lakes the years in which they existed.
- `ReliefTiler.cs` cuts one large relief picture into 512-pixel tiles for zoom levels 0 to 5. The tiles use the usual web map grid, but the page
  bends them around a globe.

## The map page

There is no framework and no build step. The browser runs these files as they are:

| File | What it does |
|---|---|
| `index.html`, `app.css` | The page: map, year, layer panel, buttons and slider. Also says when the map is loading or cannot start |
| `app.js` | Almost everything: map setup, showing a year, playback, popups |
| `cities.js` | Decides which cities matter most in a year |
| `timeline.js` | Year arithmetic, reading typed years, and the slider scale |
| `search.js` | Finds states and cities by name, also when misspelled, and works out the view that shows a whole state |
| `lib/maplibre/` | MapLibre GL JS, the library that draws the globe |

### The layers

The map is a stack of layers. The order matters, because later layers cover earlier ones:

1. Relief picture
2. Umbrellas and states, with the bands of lands under an overlord, and the thin lines of provinces if turned on
3. The sea
4. The relief picture again, partly see-through
5. Lakes and rivers
6. Modern borders and cities, if turned on
7. River, city and state names. Where they collide, cities and states win

The provinces are off at first, and their files are loaded when the layer is turned on for the first time.

`hasOutline` in `app.js` leaves out the outlines of empires that only repeat what the colors and bands show, such as that of the Holy Roman Empire until 1648.

State colors are solid. The second relief picture brings the mountains and the sea floor back on top.
The "Color strength" slider changes how see-through that picture is. It shows no lakes, so lakes lie above it, tinted to match the sea.

River names run along the rivers. MapLibre drops a name where its line bends too sharply, and real rivers wiggle almost everywhere, so
`RiverLabels.cs` makes a smoothed copy of each river for every zoom level. Only the names use it. `RiverNames.cs` picks the English name.

The projection is `vertical-perspective`, a true globe at every zoom level. MapLibre's setting named `globe` would change to flat Mercator
when zoomed in.

### Showing a year: `showYear`

Everything goes through this one function: the slider, the buttons, playback and the start of the page. It:

1. Finds the records whose years include the shown year.
2. Updates the cities, and the lakes that changed over time.
3. Stops if the borders are the same as those already on the map.
4. Loads the chunks it does not have yet.
5. Stops if a newer year was asked for in the meantime. Without this, a slow download could overwrite a later year.
6. Gives the shapes to MapLibre, with one name label per state.

### Playback: `play`

On every screen refresh, the loop works out how many years are due at the chosen speed. It moves by whole years and keeps the remainder.
It also starts loading the chunks needed 50 years ahead, so playback rarely waits.

### Cities: `citiesFor`

Each city gets a score: its population in that year, multiplied if it is a capital, with more for a larger state. Capitals of the largest
states always come first. A city's place in the ranking decides from which zoom level it shows. Large cities (`largeZoom`) show by zoom 5 whatever
their place: those above 100,000 people since 1900, and above 20,000 before. The dot sizes in `sizeLimits` also fill the "City sizes" window.

Between two population figures up to 100 years apart, `estimate` assumes steady percentage growth. A single figure counts for 25 years, and a last one from 1990 or later until today. The popup
says when a number is an estimate.

### The address bar and `window.atlas`

The year and view are kept in the address, for example `#year=1839&map=6.78/42.170/-81.052`, so a view can be bookmarked.

`window.atlas` lets other code control the map. `atlas.renderFrame(year, camera)` draws one exact picture and waits until it is complete. It is
there for a future video export, which does not exist yet.

## The tests

`dotnet test tests/HistoryVisualized.Tests` runs in a few seconds. The tests use small made-up shapes, such as a square state with
a sea to the south, and check one rule each. They do not cover the JavaScript.

`MapTests.cs` is different: it looks in the finished map files for the owner of about 100 places before and after each treaty, and of the islands in the
Great Lakes. It is skipped if there is no map data. After changing the importer, run the import first, then the tests, and also look at the map.

## Where to change things

| To change | Look at |
|---|---|
| The last year shown | `Timeline.LastShown` |
| The population of a city | The lists in `data/populations` (see the README) |
| How a city name is spelled | `data/roman-names.csv` and `data/native-names.csv` |
| Rivers that used to be borders | `data/river-borders.csv` (each line needs a citation) |
| Borders in North America since 1783 | `data/treaties` (see the README) |
| Which licenses are allowed | `Allowed` in `Provenance.cs`, and `Known` in `OhmLicense.cs` |
| The years of a reservoir | `data/reservoirs.csv` (each line needs a source; read by `Reservoirs.cs`) |
| The name written along a river | `Better` in `RiverNames.cs` |
| A lake that changed | `Periods` in `DatedLakes.cs` (the old outline must be in Natural Earth's historic lakes) |
| How far borders may move | The constants at the top of `BorderSnapper.cs` and `CoastFitter.cs` |
| The colors of states, and which states are one country | `data/countries.csv`, and `Palette.Build` for the automatic ones |
| The shape of a land in years when the source has none | `data/added-shapes.csv` |
| A shape traced from an old atlas | `data/drawn-shapes.csv` (each needs a source) |
| Who was a vassal, a tributary or a colony of whom | `data/dependencies.csv` (each line needs a source) |
| Provinces and states, and their years | `data/provinces.csv` (each line needs a source; see the README) |
| The region where OHM has shapes to borrow | The OpenHistoricalMap query in `tools/fetch-data.ps1` |
| How the map looks | The `layers` list in `app.js` |
| Which cities show first | `citiesFor` in `cities.js` |
| Everyday names in the search, such as "France" for the French Fifth Republic | `everyday` in `search.js` |

Changes to the importer or its data need a new import. Changes in `wwwroot` only need a page reload.

## Known limits

- Borders on rivers that are no longer borders are as rough as Cliopatria, unless `added-shapes.csv` borrows the shape from OHM or the river is in `river-borders.csv`.
- Two imports of the same data can differ by tiny amounts, probably because shapes are joined in a different order each time.
- Reservoirs appear at full size in one year. Some small ones that Natural Earth does not mark as reservoirs show in every year.
- Old lakes change in one step, although they really shrank over years.
- River names are the modern ones in every year. Canals have a line but no name, although most did not exist yet in older years.
- Some treaty lines in North America are approximate, because the treaty named no exact place: the north-west corner of the United States from 1783 to 1818,
  the border of Texas between the Nueces and the Red River, and the crest of the Rocky Mountains north of 53 degrees. The edge of Rupert's Land is
  worked out from heights. Along the surveyed border of Labrador it is usually about 5 km off.
- New Brunswick has its border of 1851 with Quebec, Labrador its border of 1927 and Alaska its border of 1903 in all earlier years too. The neutral ground at the Sabine River (1806 to 1821) is not shown.
- The Stikine Territory (1862 to 1863), the North Shore coast that belonged to Newfoundland from 1809 to 1825, and the Red River Colony are not shown.
- US states, Canadian provinces and other provinces from Natural Earth have their borders of today in all their years. Territories before statehood are not shown.
- Ontario and Quebec have one shape from 1867 to 1911, although they grew in 1889 and 1898. The Northwest Territories show from 1912 on.
- The provinces of the Roman East have the shapes of the kingdoms before them, and one shape for all their years. The provinces after Diocletian's reform are missing.
- For most countries outside Europe and North America, the provinces are those of Natural Earth's 2022 state. They start in 2022, or in the year of the last change that `provinces.csv` names.
- After 2024 the borders are assumed, not known.
