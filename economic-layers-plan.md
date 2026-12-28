# Plan: economic layers and a development index

Status, 2026-12-28: steps 1, 2, 4 and 5 are done, 4 and 5 for a pilot of ten states; whether they go on beyond it is open. Mark has asked Correlates of War and Ian Morris for permission; no answer yet.

## The goal

Collect economic figures for states through history, by this project's rules, without touching the map work. The map comes last.
There are two products:

1. **Plain measures**, such as GDP, population and shipping tonnage.
2. **A development index** after Ian Morris, with his weak traits replaced and every score traceable to a figure.

## The rules that apply

- Only CC0, public domain, CC BY 4.0 and CC BY 3.0 IGO (`Provenance.cs`). No noncommercial or share-alike data.
- Every figure names its source and says whether it is a `count` or an `estimate`.
- Single figures may be cited from any published work. A whole table may not be copied from a source that is not free.
  This applies to McEvedy, Bairoch, Mitchell and Morris.
- A gap stays a gap. No figure is made up to fill the map.

## The main difficulty: whose figure is it?

Modern datasets such as Maddison give figures mostly for today's countries. The map shows the states of the time. "Germany 1820" in a dataset is
not a state on the map, and "Austria" is not the Habsburg Empire. So each figure is stored under the territory **its source** means,
and is never silently given to a state. A separate table links territories to map states later, and marks each link as
`same`, `close` or `sum of parts`. Without this, the map would show wrong numbers that look right.

## Files

All in `data/economy`, so they do not collide with the map session:

| File | Holds |
|---|---|
| `sources.csv` | Each source: accepted, open, ask permission or refused, and why |
| `measures.csv` | Each measure: unit, definition, and what it does not include |
| `territories.csv` | Each territory as its source defines it, with the years it has figures for |
| `war-eras.csv` | The technology ladder. Land only so far, a draft |
| `battle-odds.csv` | Battles between unequal opponents, used to test the ladder |
| `citations.csv` | The works that the figures come from, with the years and, if it is smaller, the area each one covers. Made by the import |
| `citations-by-hand.csv` | The same for figures entered by hand: book, page and link |
| `figures/<measure>.csv` | `territory,year,value,low,high,kind,citations,unit,note`, one line per figure. `citations` holds ids from the two lists above. `unit` is empty if the measure has only one. Population and GDP are made by the import; `city-share` by the index; the others are kept by hand |
| `index-states.csv` | The pilot states of the index: which territories, border and technology era stand for each year |
| `exchange-rates.csv` | Units of money to the pound, only for the index |
| `morris-scores.csv` | The few single scores of Morris that are cited |
| `index.csv`, `index-war.csv`, `index-check.csv`, `index-chart.html` | The scores, the parts of war-making, the check against Morris, and the chart. Made by `tools/compute-index.cs`, like `figures/city-share.csv` |
| `links.csv` | Later: territory to map state, with years (step 6) |

## Measures and sources

The decision on each source, with its reason, is in `data/economy/sources.csv`. In short:

| Measure | Source | License | Coverage |
|---|---|---|---|
| Population | Maddison Project 2023 | CC BY 4.0 | 169 territories to 2022; 90 have a figure for 1820, 48 have an earlier one |
| Population, early | HYDE 3.3 | CC BY 4.0 | From 10,000 BCE, on a grid, so it could be summed inside the map's own borders |
| GDP per capita, GDP | Maddison Project 2023 (GDP = per capita x population) | CC BY 4.0 | 55 territories have a figure for 1820, 35 have an earlier one |
| Energy per person | US Energy Information Administration, then cited figures | Public domain | Recent decades |
| Industrialization | CHAT (Comin and Hobijn): steel, electricity, railways, telegraph, telephones | **Open**, ask the authors | About 1800 to 2008 |
| Shipping capacity | CHAT, then UNCTAD | **Open** | About 1800 on; UNCTAD from 1980 |
| Shipbuilding | Own list from old Lloyd's Register returns and year-books | Out of copyright, by date | Main builders from 1892 |
| Government budgets | Own list from the Statesman's Year-Book, then the World Bank | Out of copyright; CC BY 4.0 | 1864 to about 1930, then from 1972. Govrev (31 countries, 1800 to 2012) would close the gap, but names no license |
| Investment capital | World Bank: investment as a share of GDP | CC BY 4.0 | From 1960. Before that, only cited figures |

**Maddison's condition:** a map or chart must cite the original papers behind each country, not only the database. So the import must carry those
citations along, and the popup or the credits must show them.

**Refused:** Seshat's databank (CC BY-SA) and the Global Macro Database (CC BY-NC-SA). **Permission needed:** Correlates of War, and Morris's score table.

**McEvedy** gives population, towns and trade in his atlases. They are in copyright, so use him for single cited figures and as a check on ours.

## The index

### What Morris did

Four traits, up to 250 points each, 1,000 in total. The best society in the year 2000 gets 250 on each trait.

| Trait | His measure | Problem |
|---|---|---|
| Energy capture | Kilocalories per person per day | Sound. Keep it. It dominates his total until modern times |
| Organization | Largest city | Says little about a state after about 1920 |
| War-making | His own judgment against the year 2000: West 250, East 12.5 | Almost everything before 1900 rounds to nothing |
| Information | Literacy x technology | Literacy stops telling rich countries apart after about 1920 |

He scored two regions, the cores of "West" and "East", not countries. **His scores can be a reference line on a chart, but cannot color a map
of states.** His text is marked as copyright, so publishing his full score table needs his permission. Our index would be computed from our own figures.

He gave the full method in *The Measure of Civilization* (2013) and used energy capture again in *Foragers, Farmers, and Fossil Fuels* (2015).
I found no revised index since 2013.

### What we would do

**Scale.** Show two versions: Morris's linear one, and a logarithmic one in which each tenfold rise counts the same. Only the second shows
differences before 1800.

**Joining old and new measures.** Do not switch in 1920 overnight. Compute both for 1880 to 1940, and scale the new one to fit the old there.

| Trait | Until about 1920 | After about 1920 |
|---|---|---|
| Energy | Food, fuel, animals, wind and water per person | Primary energy per person |
| Organization | Share of people in towns, and state revenue as a share of GDP | The same two. Largest city stays only as a comparison |
| Information | Literacy x era of technology (script, print, telegraph) | Years of schooling, and telephones, then internet users, per person |
| War-making | See below | See below |

### War-making

Score = **technology x size x staying power**. Each part is stored and shown separately, so anyone can disagree with one of them.

- **Technology**: the most advanced era in general use, not the first specimen. Separate ladders for land, sea and air. Landlocked states have no sea score.
- **Size**: soldiers and sailors under arms, and warship tonnage.
- **Staying power**: energy and state revenue behind them.
- **Nuclear weapons**: a separate mark, not a multiplier. Otherwise they swamp everything else.

First draft of the eras, each date to be sourced per state:

| Land | Sea | Air |
|---|---|---|
| Stone and bronze | Oared galley | None |
| Iron | Ocean-going sailing ship | Early aircraft |
| Heavy cavalry and stirrup | Broadside gunship | All-metal bomber and fighter |
| Matchlock and siege cannon | Steam and shell gun | Jet |
| Flintlock and bayonet | Ironclad | Guided weapons |
| Rifle and breechloader | Dreadnought and submarine | Stealth and drones |
| Machine gun and recoil artillery | Aircraft carrier | |
| Tank and motor transport | Nuclear submarine and missile | |
| Guided weapons and drones | | |

**How much is one era worth?** Provisionally 2, as Mark decided. The ranking is also shown with 1.5 and 3.

### Do battles support a factor of 2?

`data/economy/battle-odds.csv` has 17 battles. Two measures bracket the answer to "how many opponents make it even?":

- **Losses**: opponent losses for each own loss. This is the break-even if numbers do not multiply firepower (Lanchester's linear law).
- **Square law**: the root of losses times odds. This is the break-even if every man can fire at every other.

| Battle | Eras apart | Opponents per man | Break-even odds, square law to losses | Factor per era |
|---|---|---|---|---|
| Omdurman 1898 | 5 | 2.1 | 12 to 64 | 1.6 to 2.3 |
| Ulundi 1879 | 4 | 3.8 | 8 to 15 | 1.7 to 2.0 |
| Kambula 1879 | 4 | 8.8 | 12 to 17 | 1.9 to 2.0 |
| Rorke's Drift 1879 | 4 | 22.6 | 25 to 27 | 2.2 to 2.3 |
| Isandlwana 1879 (the British lost) | 4 | 11.1 | 2 to 5 | 1.2 to 1.5 |
| Palikao 1860 | 2 | 5.0 | 11 to 23 | 3.3 to 4.8 |
| Pyramids 1798 | 2 | 0.8 | 4 to 17 | 1.9 to 4.1 |
| Mount Tabor 1799 | 2 | 7.8 | 29 to 108 | 5.4 to 10.4 |
| Blood River 1838 | 3 | 41.4 | 204 to 1000 | 5.9 to 10.0 |

The median is **1.9 to 2.3 per era**, without Cajamarca, which was an ambush of an unarmed escort. So 2 is a reasonable start. It is not proof:

- The battles were picked because they are famous, and famous victories are lopsided. That pushes the factor up.
- The era numbers are our own judgment, and so is counting the Zulu as iron age, although some had guns.
- Position matters as much as weapons. The same rifles gave break-even odds of 2 to 5 in the open at Isandlwana and about 25 behind walls at Rorke's Drift, on the same day.
- Opponents of the **same** era differ just as much. Marathon and Gaugamela come out at 8 to 33.

**Wars between equals.** Median of the battles in CDB90 (CC0), as German advantage per man: against Russia 1914 to 1918 1.6 to 2.3 (8 battles),
against the Soviet Union 1943 2.7 to 3.5 (8) and 1944 to 1945 1.3 to 2.0 (15), against the Western Allies 1914 to 1918 1.1 to 1.3 (36). These are mostly
training, command and position, not technology. Stephen Biddle's regression in *Military Power* (2004) found no significant effect of the technology
gap on loss ratios in modern battles. So size and staying power must carry the modern scores, and the index needs a wide error band.

**Paper lethality is no substitute.** Trevor Dupuy rated weapons by how many people they could kill in an hour on a packed field: sword 23, longbow 36,
flintlock 43, breechloader 153, magazine rifle 495, First World War machine gun 3,463, Second World War tank 575,000. Real battles do not
grow like that, because troops spread out and take cover.

## Steps

1. **Licenses and format.** Done, except for seven sources: four with unclear terms, and three that need permission.
2. **Population and GDP** from Maddison. Done: `dotnet run tools/import-economy.cs`, after `tools/fetch-data.ps1`. See "What step 2 found".
3. **Industry, energy and shipping** from CHAT and UNCTAD, if their owners allow it.
4. **Budgets and shipbuilding** by hand for a pilot: Britain, France, Germany, Russia, Austria-Hungary, Italy, Ottoman Empire, USA, Japan and China,
   in 1870, 1890, 1913 and 1928. Done. See "What step 4 found".
5. **The index** for the same ten states, then a chart against Morris's published scores.
6. **The map**: link territories to states, then one layer at a time, starting with GDP per capita. Waits for the map session to finish.

Steps 1 to 5 add new files only. Registering sources in `Provenance.cs` waits until that session has committed.

Running the import through `Program.cs`, and telling the README about it, wait for the same reason.

## What step 2 found

17,875 figures of population, 21,361 of GDP per person and 15,880 of GDP. `Economy.cs` stops at a figure without a known source or territory.

- **Many figures have no paper of their own.** The workbook names none for 8,685 figures of GDP per person, and 8,145 of those are from 1950 on.
  They cite the database as a whole. For population it names no papers at all before 1990.
- **Some figures stand for only a part of the country**: England until 1700, Holland until 1807, Java until 1880, North Italy 1861 to 1871, the Cape Colony until 1900.
  They keep that note. GDP is not worked out for them, because multiplying by the people of the whole country would be wrong.
- **Five figures are left out**: China, Egypt, Iraq, Japan and Turkey have the same value in 1120 on one sheet and 1150 on another.
- **Former states go on to 2022**: the USSR, Yugoslavia and Czechoslovakia appear beside their successors. Never add up all territories,
  and end these three on the map when the state ended.

## What step 4 found

45 figures of revenue, 44 of spending and 21 of shipbuilding, from 13 old year-books and official tables. Of the 40 pairs of state and year:

| | That year | Within two years | Gap |
|---|---|---|---|
| Revenue | 30 | 9 | 1 (China 1870) |
| Spending | 29 | 9 | 2 (China 1870 and 1890) |
| Shipbuilding | 16 | 4 | 20 |

**Time.** Claude took about 15 minutes for all ten states, so about a minute and a half per state, with the pages checked by eye. A state alone would take longer,
because one table often served many states. Nobody has timed a person doing it.

**Budgets are worth going on with, shipbuilding only from 1892.** The year-books have a finance page for nearly every state and year. Ship launches
come from one table of Lloyd's Register, which starts in 1892 and names only the main builders. Russia, the Ottoman Empire and China are never named
in it. Before 1892 only Britain and the USA were found, and they counted differently: ships registered at home, and barges included.

**Budgets cannot be compared as they stand.** To put them on a map or in the index, they must first be divided by GDP in the same money, which we do not have.
Watch for these:

- **Currency.** Each figure has its own `unit`. Even one state changes: marks, then Reichsmarks.
- **Year.** A budget year goes under the calendar year that holds most of it; one from July to June goes under the year in which it ends.
- **Actual or planned.** Accounts are marked `count`, budgets `estimate`. For 1928 four of the eleven have only a budget: Austria, Hungary, France and Turkey.
- **Loans.** The measure leaves them out, but many states mixed them into "extraordinary" revenue. There the value is the ordinary revenue, and `high` is the total.
- **Federal states.** The German figures are the imperial government alone. Prussia and the others had budgets of their own, so Germany looks too small.
- **Austria and Hungary** had separate budgets until 1918. Each paid part of the common army, so do not add the common budget again.
- **China and the Ottoman Empire** are weak. The year-books themselves say that the figures are not to be trusted.

**Errors in the books.**

- The German budget for 1913-14 gives extraordinary revenue as 519,637,650 pounds, three times the ordinary. It looks like marks printed as pounds. The accounts of 1912-13 are used instead.
- Lloyd's launches of 1928 add up to 28,095 tons less than the printed world total. The US abstract has the same total and the same US figure, so the slip is in another country.
- The Soviet surplus of 1927-28 is 10 million roubles off its own sums, the Japanese one of 1872 by 200 pounds.
- For France in 1869 two sources disagree by 23 percent on revenue. Both are kept, as a range.

**Reading errors.** The computer-read text of the scans had wrong digits in several figures, such as 148,250,001 for 148,256,001. So every figure needs a look at the page.
All figures here were read from the page image, and none was taken from the text alone.

## What step 5 found

The index for ten states in 1870, 1890, 1913 and 1928: 39 rows, because Austria-Hungary was gone by 1928. Open `data/economy/index-chart.html` for the chart.
`dotnet run tools/compute-index.cs` works everything out again, from about 190 new figures in old year-books and from the cities and borders of the map.

**Against Morris in 1900.** His regions beside our states; ours for 1900 lie between 1890 and 1913:

| | West (his) | Britain, France, Germany, USA (ours) | East (his) | Japan (ours) |
|---|---|---|---|---|
| Energy | 100.25 | 94.0 | 53.40 | 39.8 |
| Organization | 61.80 | 49.3 | 16.39 | 17.8 |
| War-making | 5.00 | 5.0, set equal | 1.00 | 1.9 |
| Information | 3.19 | 3.3 | 0.30 | 0.8 |
| **Total** | **170.24** | **151.7** | **71.09** | **60.2** |

So the totals come out 11 and 15 percent below his. This is only a partial test: war-making is set to his value, the energy of a land without coal and the
multipliers for information are his too. Coal, big cities and literacy are our own.

**The rules, as they were built** (`DevelopmentIndex.cs`, `CityShares.cs`):

- **Energy**: 34,000 kilocalories a day for food, fodder and wood, the same for every state (25,000 to 38,000), plus the coal used. 230,000 is 250 points, as in Morris.
- **Organization**: people in cities of 100,000 or more. 250 points would be everyone. Morris gives 250 to the best place of 2000, but the city table counts
  city limits in some countries and whole urban regions in others then, so no such best can be named.
  **Revenue as a share of GDP is left out**, because there is no GDP in the money of the day.
- **Information**: literacy x how far telegraph and telephone had spread. 1.2 telegrams per person, or one telephone for ten people, is full use. Both numbers are provisional.
- **War-making**: era factor x the geometric mean of the army and what keeps it going (energy and revenue in gold pounds). The mean replaces the plain product
  in the plan, which would have made a state of twice the size four times as strong. The era of each state is a judgment, with a range, in `index-states.csv`.
- **The logarithmic version** starts at 4,000 kilocalories, and at 0.01 points for the other traits. That choice moves its totals.
- **Gaps**: a year without a figure lies between its neighbors, or takes the nearest within 15 years. A missing trait stays a gap: the total is then marked as too low, and there is no logarithmic one.

**The era factor hardly matters yet.** War-making is at most 25 of 292 points. With a factor of 3 instead of 2, the USA of 1928 gets 47 for it instead of 25. `index-war.csv` shows its parts and factors 1.5, 2 and 3.

**Weak spots, worst first:**

- **Navies are missing.** Sailors were found for only some states, and warship tonnage only for 1913 and 1928. Britain is therefore too low in war-making.
- **Coal of 1928**: no imports were found for France and Germany, only British coal for Italy, and no exports for Japan and Russia. France and Italy are too low. Oil and water power count only in the USA.
- **Lignite** is counted at full weight in 1870 and 1890, and seems to be left out in 1911 and 1928. This flatters Germany and Austria-Hungary early.
- **China and the Ottoman Empire**: no literacy before the 1920s, few cities, armies partly on paper, and no telegrams for China.
- **Literacy** is measured in many ways: recruits, marriage registers, adults, or everyone. For Japan it is only the share of children at school.
- **Exchange rates** are gold parities where there was one, else my own approximate values without a source. A wrong rate matters little: an error of 20 percent moves war-making by 5.
- The British population of 1914, and some year-book figures, were read from machine-read text and not checked on the page image.

The city table belongs to the map work. When it or the borders change, run the tool again, or a test may say that the saved scores no longer follow.

## Decided by Mark, 2026-12-28

1. The index covers states, not regions.
2. One era doubles the technology score, provisionally.
3. Ask Correlates of War and Ian Morris for permission.
