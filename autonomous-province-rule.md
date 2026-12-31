# Plan: autonomous provinces, vassals and colonies

Status: steps 1 to 3 are done. Step 3 waits for Mark's look at the map.

## The goal

A land that ran its own affairs under an overlord should look like both: part of the empire, and a place of its own.
At the end there is one set of borders, without the "Finer detail" switch, and one layer that shows or hides these lands.

## What is wrong now

Checked in the map data on 2026-12-25.

**The finer detail hides states that the main data has.** Cliopatria has Serbia, Wallachia and Moldavia in 1835, each as a state of its own.
OpenHistoricalMap (OHM) has one shape for the whole Ottoman Empire, vassals included, and the page draws it on top. This happens in
every year from 1479 to 1908. A test of each state's label point found 32 states hidden under it in some year. Some were vassals (Transylvania, Crimea, Tunis,
Egypt under Muhammad Ali, Bulgaria). Others were not Ottoman at all in the years they are hidden, such as Greece in 1832.

**The two sources do not agree on names and years.** Austria is "Austria" in one and "Republic of Austria" in the other, so the program does not
always see that they are the same state. The same test found 217 pairs in which an OHM country covers a differently named Cliopatria state.
Many of these are the same state twice, others are real losses. Each needs a look.

**The main data rarely says who was subject to whom.** It has 43 groups with members, among them the British Empire, France and the Holy Roman Empire.
It has none for the Ottoman vassals or for Rome's client kingdoms. A few records say it in their name, such as "Joseon nominally subject to Ming Dynasty".

**The main data has gaps.** Examples:

| Land | What Cliopatria has |
|---|---|
| Wallachia | Missing in 1600-1601, 1772-1774, 1791, 1807-1811, 1828-1833 and 1849-1856 |
| Judea | Ends in 5 CE, so the kingdom of Herod Agrippa (41-44 CE) is missing |
| Iraq | Starts in 1932, so the kingdom under the British mandate is missing |
| Holy Roman Empire | Most members are lumped together as "Holy Roman Empire Minor States" |
| Colonies | Often lumped together, as in "British Africa" and "Portuguese Colonies" |

**The Holy Roman Empire is incomplete in both sources.** OHM has 114 member states in 1600, but 275 borders were refused in the whole
import, 249 of them because their lines were copied from OpenStreetMap without a license tag. The holes show Cliopatria's rough shapes.

## The rule

Two questions decide how a land is drawn in a given year:

1. Did it have its own ruler, government or assembly, or was it run by officials sent from the center?
2. Who decided on war and foreign affairs?

| Class | Own government | Foreign affairs | Drawn as | Examples to test |
|---|---|---|---|---|
| Independent | yes | itself | Own color, black border (as now) | Greece from 1832 |
| Tributary | yes | mostly itself | Own color, dashed band in the overlord's color | Joseon under the Ming, Ragusa |
| Vassal or autonomous state | yes | the overlord | Overlord's color, dashed band in its own color | Wallachia, Moldavia, Serbia 1815-1878, Transylvania, Herod's Judea |
| Fief of France | yes | mostly itself | Own color, dashed band in French blue. England's lands in France are red | Brittany, Burgundy, English Aquitaine |
| Mandate or protectorate | yes, supervised | the overlord | Same as a vassal | Iraq 1921-1932 |
| Colony | its own governor or assembly | the overlord | Same as a vassal, for every named colony | Virginia, New Spain, British Raj |
| Dominion | yes | the overlord until 1931 | Same as a vassal | Canada, Australia |
| Member of the Holy Roman Empire | yes | partly itself | Until 1648 the Empire's color, dashed band in its own color. From 1649 its own color inside the Empire's outline | Saxony, Bavaria, Cologne |
| Ordinary province | no | the center | Not drawn, part of the state | Ottoman Rumelia, Roman Asia |

More rules:

- **What it really was counts, not its title.** If law and practice differ, the drawing follows practice and the popup explains the law.
- **Each class has years.** Serbia goes from vassal to independent without becoming a different state, and keeps its color.
- **1 July decides the year**, as everywhere on the map. Iraq became independent on 3 October 1932, so it shows as independent from 1933.
- **One overlord in the drawing.** Where there were two, the one in actual control gives the color and the popup names the other. So Egypt is British from 1882,
  although Ottoman by law until 1914. Harder cases: Bosnia 1878-1908, Wallachia and Moldavia 1829-1856 (Ottoman, under Russian protection), Armenia between Rome and Parthia.
- **A shared king is not a vassalage.** Hanover and Britain, or Norway and Sweden, stay separate states.
- **Every line needs a source**, as in the treaty lists. The import stops without one.

## The drawing

- Fill: the overlord's color. Band: dashed, in the land's own color. For a tributary it is the other way round.
- The band is about 3 times as wide as a country border. That is 2, 4 and 8 pixels at zoom 1, 4 and 8.
- The band lies just inside the border, so that two vassals side by side each show their own. The thin black border stays.
- Zoomed far out (below zoom 3), and for a land too small for a band on the screen, there is only a thin dashed border in its color. The band appears when zooming in.
- The colors are chosen so that a land's band stands out against its overlord's color.
- The dashed red outline of an empire looks too similar. It goes away where the empire's color already shows its extent, and stays for the Holy Roman Empire after 1648.
- Popup: "Vassal of the Ottoman Empire, 1815 to 1878", with the source.


**The layer.** "Autonomous lands and colonies", on at first. When off, vassals and colonies merge into the overlord: one color, one name, no inner borders.
Tributaries keep their own color and only lose the band.

### What the trial showed

It is in `app.js` (`trial`) and works only in 1835, so 1834 still shows the old look.

- **The band works** at zoom 4 to 8 at 3 times the border's width. Side by side, two vassals each show their own.
- **Small lands:** a band appears once the land is about 5 bands wide on the screen, and never below zoom 3.
- **Colors need a rule.** Moldavia's own green is too close to the Ottoman green, so the trial gives it purple. Serbia's olive is readable but the
  weakest of the three. The importer must keep a vassal's color far from its overlord's.
- **Coasts need work before step 4.** The band is missing there, because the shapes reach out to sea and the sea covers them. Tried on Greece, only the
  land border had a band, with stray flecks on capes and islands. An island such as Ceylon would have none. The band needs shapes that end at the shore.
  The importer can make those for the lands in the list only, in step 3.
- **The rough borders show.** Without the finer detail, Wallachia's border has long straight edges, and there is a small gap at Galati.

### What step 2 did

The layer and the file are gone since step 9.

`data/ohm-left-out.csv` lists the years in which a detailed state is not drawn, with the reason: 18 lines, among them the Ottoman Empire,
Rome, the Frankish and Carolingian empires, and France before 1051. The land shows Cliopatria's borders instead, so these empires look rougher than before.
Every other state keeps its detailed border and its color.

What still covers something, as measured by area:

- **The same state under two names**, such as Austria or Yugoslavia. Harmless.
- **The detailed source is right or as good**, such as Cyprus under Venice from 1489. Nothing to do.
- **Real but small losses:** Monaco under Sardinia (1720-1793 and 1815-1858), Lippe and Anhalt under Westphalia (1808-1813), and the counties of
  Aragon and Pamplona under West Francia (844-849). They come back in step 9 at the latest.
- **Upper Hungary, 1683-1686**, an Ottoman vassal hidden under the Kingdom of Hungary. Hungary itself was a kingdom under the Habsburgs. Both belong to step 4.
- **Comtat Venaissin** belonged to the Pope, so it can become a land under the Papal States.

### What step 3 did

- `data/countries.csv` says which states are one country, so they share a color in both sources. Red for Britain and the two blues are set there, the rest are chosen by the program.
  Many states changed color once. From now on, adding a vassal changes only that vassal's color, and only if it is too close to its overlord's.
- `data/dependencies.csv` has a first nine lines: Serbia, Wallachia (from 1716), Moldavia (from 1711), the United Principalities, Egypt as decided, and Crete.
  All their sources are Wikipedia articles so far.
- Bands follow the coast. The switch "Vassals and autonomous lands" merges vassals into their overlord, and takes the band off tributaries.
- The popup says who the overlord was, in which years, and why.
- "Personal union of A with B" is no longer a name on the map, only in the popup.

Seen on the way, for step 4: Wallachia and Moldavia have no shape in 1769-1774, 1791, 1807-1813, 1828-1833 and 1849-1856 (a few years less for Wallachia), so they still look like
plain Ottoman, Russian or Austrian land then. The Karamanli shape runs on to 1839, although their rule ended in 1835. With the finer detail on, Austria has no name in 1720, because the detailed Hungary
covers the place of its label.

### What step 4 did

- `data/dependencies.csv` now has 64 lines, about lands under the Ottomans and what became of them. All sources are still Wikipedia articles.
- `data/added-shapes.csv` is new. It brings back lands that Cliopatria leaves out in some years: Wallachia and Moldavia under foreign troops, Bulgaria in 1879,
  Eastern Rumelia, Samos, Egypt from 1885 on, the Mahdist State from 1885, and Tripoli after the Karamanli.
- A new class, `occupied`: Wallachia and Moldavia under Russian or Austrian troops have the occupier's color, because actual control counts. The popup says that they stayed Ottoman by law.
- Sudan is its own land, cut off at 22 degrees north. It has Egypt's color, not the Ottomans', because Egypt conquered and governed it.
- Egypt is a vassal of the Sultan from 1805, a tributary from 1833, when Muhammad Ali had beaten him, and under Britain from 1882.
- The Crimea is a tributary from 1478 (in the sense of "own color, Ottoman border": it paid no tribute) and a vassal from 1701 to 1774. The change in 1701 is a judgment, not a date from a source.
- The Ottomans have the light green of Europa Universalis IV, and the first caliphates (Rashidun, Umayyad, Abbasid) a darker green.
  Austria is gold, set by hand, because the program made it nearly the same purple as Russia. These hand-set colors changed many automatic ones once more: Russia is now pale yellow and Egypt blue. Egypt is no longer close to the Ottoman green.

Left open:

- **No shape yet:** Mount Lebanon (1861-1915) and the Sharifs of Mecca. The Hejaz shows as plain Ottoman, or as Egyptian under Muhammad Ali.
- **Not decided:** the western Georgian states other than Guria, Bosnia before 1463, Montenegro before 1878, and Bosnia under Austria 1878-1908.
- **Starts too late in the source:** Tunis and Algiers have a shape of their own only from 1706, Tripoli from 1713.
- **Algiers** still has a shape after France took the city in 1830, and is then drawn as independent.
- **The Hungarian revolution** is still on the map in 1850, although it ended in August 1849. That belongs to step 4a.
- **Benghazi and Cyrenaica** are blank from 1713 to 1839.

### What step 4a did

- **Hungary, Croatia, Slavonia and Transylvania** are lands under Austria until 1867, with Austria's gold and a band of their own. Their shapes come from both sources:
  the outline from OHM, and the moving front with the Ottomans from Cliopatria. The detailed versions of these lands no longer cover the map.
- **Hungary 1530-1541** is divided between King Ferdinand (north and west) and King John (middle and east, under the Sultan). Buda becomes Ottoman from 1542.
- **The northeast** (Szatmar, Bereg) is Hungary's, except in 1622-1629 and 1646-1660, when it belonged to the princes of Transylvania.
- **Transylvania** was a land of the Hungarian crown, but governed apart from Hungary from 1690 to 1867, except in 1848-1849. So it is its own land under Austria.
- **Direct rule from Vienna** is plain Austria: the Military Frontier, the Banat of Temeswar (1718-1778), and northern Serbia and Oltenia (1718-1739).
- **Errors of Cliopatria put right:** Austria was called Spain in 1529-1555 and the Netherlands were called Austria. The campaigns of 1529 and 1683 against Vienna were drawn as conquered land.
  In 1718-1739 the border ran too far south; it now follows the West Morava, as a straight line at 43.88 degrees north. The gains of Karlowitz come in 1699, not 1700,
  and the losses of Belgrade in 1740, not 1741. The Hungarian revolution ends in 1849, not 1852.
- Austria's dashed red outline is gone from 1526 on, because its gold already shows how far it reached.

Left open:

- **The Military Frontier before 1699** has no shape, so Croatia shrinks at once in 1699. From 1553 on, much of its south was already under Vienna.
- **Eger** fell in 1596 but stays Hungarian until 1682.
- **The Voivodeship of Serbia and Banat** (1849-1860) is drawn as part of Hungary.
- **Bohemia, Moravia and the other lands in the Holy Roman Empire** came in step 8.
- **After 1867** Hungary has no band, as an equal half of Austria-Hungary.

### What step 4b did

- 34 lines for the fiefs of the French king, from Normandy and Aquitaine in 990 to Bourbon. They keep their own color and get a band in French blue (class `fief`).
- England's lands in France are now lands of their own, red with the French band: Normandy, Anjou and Aquitaine. England itself is called "Kingdom of England" from 1066 on,
  not "Norman England" or "Angevin Empire".
- Normandy is English only while the king held it: not under Robert Curthose (1088-1096, 1101-1106) nor under Geoffrey of Anjou and his son (1144-1154), and it is French from 1204.
- Northern France under Henry V and Henry VI (1415-1449) is "occupied": red inside with a blue band, which looks the same.
- Brittany is a vassal of the English king from 1166 to 1203. The source gave it to England in 1429-1439, and its west in 1344-1401. England held only Brest.
- Burgundy: the source called the duchy around Dijon "Kingdom of Arles" from 1034 to 1384. From 1385 to 1435 only its lands in France have the band. Those in the Empire are "Burgundian State", in the same color.
- Flanders and Artois keep the French band under the Habsburgs until 1529.
- Smaller errors of the source: Boulogne was a part of Portugal in 1236-1240, Calais English until 1578, Artois a part of the Free County of Burgundy in 1333-1384, and southern England French in 1218-1219.

Left open:

- The counties of La Marche, Saint-Pol and Nemours were only in the finer detail, which hid the bands. They are no longer drawn.
- Foix includes the Kingdom of Navarre from about 1482 to 1512, which was never a French fief.
- Ponthieu, English from 1279, has no shape.
- The Catalan counties were French by law until 1258, but not in practice, so they have no band.
- Provence and the Dauphiné belonged to the Empire. They wait for step 8, as do the Burgundian lands there.

### What step 4c did

- **French blue with a band, 1795 to 1813:** the Batavian Republic and the Kingdom of Holland, the Helvetic Republic and the Swiss Confederation, Valais, Neuchâtel,
  the Cisalpine, Ligurian, Subalpine and Roman Republics, the Italian Republic and the Kingdom of Italy, Etruria, Lucca, Naples, Spain under Joseph Bonaparte, Westphalia, Berg, Warsaw, Danzig and the Ionian Islands.
- **The Confederation of the Rhine** is under France from 1807 to 1813. Bavaria, Saxony, Württemberg, Baden and Hesse are tributaries: their own color with a French band. Westphalia, Berg and the small members are vassals. It was founded on 12 July 1806, and the map shows 1 July. Mecklenburg joined in 1808 and left in March 1813.
- **Occupied by France:** Hanover (1803-1805), Prussia (1807-1808), Lübeck (1807-1810), Portugal and the Papal States (1808). The Cisalpine Republic is Austrian in 1799, and Warsaw is Russian in 1813.
- **Murat** changed sides in January 1814, so Naples has no band in 1814. Sicily is its own kingdom from 1806 to 1814, because King Ferdinand kept it with British help.
- **Occupied Prussia** has a band in a lighter green. Prussia's own green is too close to French blue, and it is also the color of Germany.
- **Errors of Cliopatria put right:** it called Prussia "Confederation of the Rhine" in 1809-1813 and French in 1807-1808, Würzburg "Regensburg", Frankfurt "Würzburg", and many small states "Berg".
  It had the Cispadane Republic in 1800-1802, Lombardy as Austrian in 1800-1802, Venetia as Austrian until 1808, and Portugal and western Russia as French in 1811-1813.
- France's dashed red outline is gone from 1794 to 1814, because its blue already shows how far it reached. So are those of Spain and Portugal from 1809 to 1813, which followed the old borders.
- The Netherlands (a lighter purple) and Bavaria (pale blue) have a new color in all years, because their old ones were too close to French blue. So have about 20 smaller lands, among them the Papal States, Baden and Sudan.
- A mistake of ours: Sudan's band was hard to see on Egypt's color, because Egypt got a new color after Sudan had been compared with it. The importer now checks again.

Left open:

- **Spain:** the front moved all the time. The land of Joseph is what the source gives to France, with a straight line in the west and at Catalonia in 1812. In 1813 the rest is French.
- **1814:** Belgium and Lorraine are still called "Grand Duchy of Berg", which is still open. The source called Prussia "German Confederation" from 1815 to 1867. Since 2026-12-27 it is the Kingdom of Prussia until 1866 and the North German Confederation from 1867, because its constitution took effect on 1 July 1867. Hanover is a kingdom of its own from 1814: a shared king is not a vassalage.
- **Small states** of the Confederation of the Rhine, such as Isenburg, Arenberg and Leyen (Hohengeroldseck), have their own shapes from 1808 to 1813, traced from maps. In 1807 they are only part of "Confederation of the Rhine".
- **Parma** is a part of Spain in 1797-1802, and French after that.

### What step 5 did

- **Vassals, in Rome's color with a band of their own:** Numidia (from 104 BCE), Cappadocia (95 BCE to 16 CE), Galatia, Pontus (to 61), Commagene (to 16, and 41 to 71), Judea, Thrace (27 BCE to 45 CE),
  Mauretania (25 BCE to 39 CE), the Bosporan Kingdom (to 341), the Iceni in Norfolk (to 59), and Osroene (118 to 160 and 166 to 212).
- **Tributaries, in their own color with a Roman band:** Nabataea (61 BCE to 105 CE), Ptolemaic Egypt (55 to 30 BCE), Armenia in the years when Rome chose or crowned its king, Iberia and Lazica in the Caucasus (to 259).
  Tributary here means that they mostly ruled themselves. Whether money was paid is known only for some.
- **Judea** is Rome's from 63 BCE and Parthia's in 40 to 38 BCE. Herod's kingdom (37 to 4 BCE) now includes Galilee and the land east of the Jordan. From 6 CE Judea itself is a province,
  and the north is the "Herodian tetrarchy". Herod Agrippa has all of it in 41 to 43, and Agrippa II a part of the northeast in 54 to 92.
- **Armenia** changed sides many times. It has a Roman band in 65 to 54 BCE, 20 BCE to 34 CE, 47 to 50, 58 to 61, 64 to 113 and 118 to 160. In the years between, Parthia had the upper hand or nobody did, and it has no band.
- **Mauretania** is "occupied" in 33 to 26 BCE and 40 to 42 CE, when Rome governed it without a king.
- **Errors of Cliopatria put right:** Mithridates kept his conquests until 78 BCE, Cleopatra had all of the Roman east in 31 BCE, Rome held northwest Arabia in 25 to 20 BCE, Parthia held Syria until 37 BCE,
  most of Armenia was Roman in 60 to 67 CE, Trajan's conquests lasted until 126, and several kingdoms were annexed five to ten years late.
- **Colors:** only Armenia (now purple) and Cappadocia (now olive) changed, because their blues were too close to Rome's color.

Left open:

- **Herod's kingdom and its successors** (36 BCE to 92 CE) are traced from the 1915 atlas of the Holy Land by Smith and Bartholomew. Until 37 BCE Judea has the source's larger outline, so it shrinks sharply
  in 36 BCE, when Cleopatra held the coast. What lies outside the atlas's kingdom goes to Rome north of 31.5° N and to the Nabataeans south of it. That line is not in the atlas.
- **The land of the Iceni** is a box, because no source has a shape for it.
  The Ancient World Mapping Center has better ones, but under a share-alike license ([ODbL](https://github.com/AWMC/geodata/blob/master/README.md)). This project refuses such data (see the README), so it can only be used if Mark changes that rule.
- **No shape yet:** the kingdom of Cottius in the Alps, Noricum before its annexation, Emesa, Chalcis, Armenia Minor, and Cogidubnus in southern Britain.
- **Greek cities** on the Black Sea are still drawn as independent, also when Rome protected them.
- **Roman provinces in the west**, such as Gallia Narbonensis, have their own full color from OpenHistoricalMap and look like separate states. They went away in step 9.
- **Adiabene and Gordyene** have no band. They were nearer to Parthia. Parthia's own vassals are not in the list yet.

### What step 5a did

- **Rome is inside its own borders now.** Cliopatria had a square northwest of the city, which was really the land of Veii and Caere. Those two are Etruscan again, until Rome took them.
- **The new shapes** are traced from Shepherd's Historical Atlas of 1911, p. 29, which is in the public domain. It draws Roman territory "about 500 B.C.". The Tiber comes from Natural Earth. They are in `data/drawn-shapes.csv`.

| From | Rome holds | Basis |
|---|---|---|
| 750 BCE | The city and the land within five or six miles, east of the Tiber | Old border shrines at that distance. Very uncertain |
| 640 BCE | Both banks of the Tiber down to Ostia | Shepherd. The year is the traditional start of King Ancus, who is said to have founded Ostia |
| 396 BCE | Also Veii | Conquered in 396 BCE |
| 381 BCE | Also Tusculum | Annexed in 381 BCE |
| 373 BCE | Also Sutrium and Nepete | Colonies of 383 and 373 BCE, after Shepherd |
| 337 BCE | Latium and Campania | Cliopatria, as before |

- **The Etruscans end at the Tiber.** Until 551 BCE Cliopatria also gave them Latium, all around Rome. The Latins, Sabines and Volsci lived there, and the source has no shape for them, so it is blank, as it already was from 550 BCE on.
- **Another source looked at:** [siriusbontea/roman-empire](https://github.com/siriusbontea/roman-empire) (BSD-3-Clause). Its Rome of 500 BCE also holds Tibur and Tusculum, which were independent then, so Shepherd is the better one.

Left open:

- **The Latins, Volsci, Sabines and Samnites** have no shapes, so Rome's neighbors are blank.
- **Not drawn:** the Pomptine land and the coast colonies before 338 BCE, and Capua, which put itself under Rome in 343 BCE.
- **From 337 to 291 BCE** Rome is still as Cliopatria draws it, with straight edges.

### What step 6 did

- **The Near East:** Iraq (mandate 1920 to 1932, under its own king from 1922), Transjordan (1921 to 1945), Palestine (1918 to 1947), Lebanon (to 1943) and Syria (to 1945). The bands last until independence, not only until 1939.
- **French and Spanish protectorates:** Tunis (now 1881 to 1955), Morocco under its sultan (1912 to 1955), and Spanish Morocco (1913 to 1957).
- **British protectorates in Arabia:** Kuwait, Qatar, Bahrain, the Trucial States and the Aden Protectorate, until 1960 to 1971.
- **The former German colonies**, which were mandates too: Tanganyika, Ruanda-Urundi, both Cameroons, both Togolands, South West Africa, New Guinea and Japan's islands in the Pacific.
  They are "occupied" until 1919 and mandates after that. From 1946 they were trust territories of the United Nations, and the popup says so.
- **Damascus was not yet French on 1 July 1920.** The map now shows the short Arab Kingdom of Syria that year, with rough borders.
- **Iraq in 1941 to 1946** is occupied by Britain. The source had it as British without a name in 1943 to 1946.
- **Errors of Cliopatria put right:** Gaza was German in 1936 to 1944 and Egyptian too early, the Golan was German until 1944, and Jordan was British in 1946.
- **One color per country:** Iraq, Syria, Jordan, Morocco, Tunisia, Kuwait, Qatar, the Emirates, Bahrain, Togo, Cameroon, Tanzania, Namibia, New Guinea and Belgium with its Congo keep one color under all their names. About 40 other lands have a new color because of it, most of them in Africa and Arabia. Nigeria and the Gold Coast, which the source calls "British Gold Coast", are British red now.

Left open:

- **The states inside Syria** (Damascus, Aleppo, the Alawites, the Druze) are not drawn, and Hatay is Turkish from 1939, a few weeks early.
- **The desert between Iraq, Transjordan and Nejd** is blank in 1920 and 1921, as in the source. Its borders were first agreed in 1922.
- **Aqaba and Maan** belonged to the Hejaz until 1925, but the map gives them to Transjordan from 1921.
- **Samoa and Nauru** are not in the source, and of Japan's islands only the largest are.
- **Tangier**, Danzig and the Saar were under several states or the League of Nations. They have no band.
- **Other protectorates**, such as Uganda, Zanzibar, Malaya and Annam, came with the colonies in step 7.
- **Lake Razazah**, southwest of Baghdad, has a ring of band around it in the mandate years, although the lake was only made in the 1970s.

### What step 6a did

- **1918, after Brest-Litovsk:** vassals of Germany are the kingdoms of Poland (from 1917) and Lithuania, the Duchy of Courland, the Ukrainian State under Hetman Skoropadsky, and the Crimea.
  Estonia, Livonia and Belarus are "occupied", because the German army ruled there. Georgia was a German protectorate. Finland and the free part of Romania are tributaries.
- **Occupied in the First World War:** Belgium and Luxembourg, Serbia and Montenegro (by Austria-Hungary), and Wallachia.
- **Germany's side, 1939 to 1944:** Slovakia, Croatia, Vichy France (until 1942) and Mussolini's republic in the north of Italy (1944) are vassals, and Bohemia and Moravia a protectorate.
  Hungary, Romania and Bulgaria are tributaries from 1941. Hungary is "occupied" in 1944, and southern France in 1943 and 1944. Albania was under Italy, then Germany.
- **Occupied in the Second World War:** northern France, Belgium, the Netherlands, Luxembourg, Denmark, Norway, Serbia, Montenegro and Greece. Greece has an Italian and a German zone in 1942 and 1943.
- **Japan's side:** Manchukuo (1932 to 1945), Mengjiang, occupied China with the government of Wang Jingwei (from 1940), the Philippines and Burma. Thailand is a tributary.
- **Occupied France** has a band in a lighter blue, because French blue is too close to the green of Germany. The French colonies stay French blue.
- **Eastern Moldavia in 1917:** the source gives it to Russia. It is Romania again, because the Romanian government was in Iași.
- **Southern Italy** was blank in 1944 and is the Kingdom of Italy again.
- **The finer detail** no longer covers these lands. Its German Reich, French State, Hungary, Slovakia, Croatia and northern Italy are left out for the war years.

Left open:

- **Finland in 1941 to 1944** has no band. It fought beside Germany without a treaty of alliance.
- **Poland, the Baltic lands, Belarus and Ukraine under Germany in 1939 to 1944** are plain Germany. Neither source has the borders of the General Government or the Reich Commissariats.
- **Not drawn:** Azerbaijan under the Ottomans (1918), northern France and Albania in the First World War, and Iceland and Iran under the Allies.
- **Rough borders:** Courland and Livonia along the Daugava, free Romania in 1917 and 1918, the east of Poland in 1918, and Mengjiang in the south.
- **1945 and 1946:** done on 2026-12-27. The source gave Czechoslovakia, Hungary, Austria, Romania, Bulgaria and, until 1952, Poland to the Soviet Union. Hungary, Romania and Bulgaria are now occupied lands, the others states of their own. The Soviet zone of Germany stays in the Soviet color until 1948.

### What step 7 did

- **Spain:** New Spain, Guatemala, Cuba, Santo Domingo, Puerto Rico, Florida, Louisiana (1769 to 1800), Venezuela, New Granada, Peru, Chile, the Río de la Plata, the Philippines and Guam, with its lands in Africa.
- **Britain in America:** the thirteen colonies by name, East and West Florida, the Canadian colonies and the islands. Then India, Ceylon, Burma, Malaya, Borneo, Hong Kong, the Australian colonies, New Zealand, and its lands in Africa.
- **France, Portugal, the Netherlands, Denmark, Sweden, Russia, Germany, Belgium, Italy, Japan and the United States:** every colony that the source has land for.
- **Dominions:** Canada, Newfoundland, Australia, New Zealand and South Africa have Britain's color with a band until the Statute of Westminster of December 1931, and their own color from 1932.
- **Territories of the United States:** the Philippines, Puerto Rico, Guam, the Canal Zone and the Virgin Islands are colonies. Cuba, Haiti and the Dominican Republic are "occupied" while American troops governed them.
- **The Kingdom of Brazil** (1816 to 1821) had the same rank as Portugal, so it has no band.
- **From 1582 to 1639** the king of Spain was also king of Portugal. The source has one land for both, the Iberian Union, so Portuguese colonies have Spain's color in those years.
- **Two overlords:** the Sudan and the New Hebrides have Britain's color, and the popup names Egypt and France.
- **A colony has the color of the country it became,** so Nigeria keeps its color in 1960.
- **Shapes** come from the later independent state, cut to the land the overlord held in that year. The thirteen colonies, the Australian colonies and Maranhão use the states of today, from Natural Earth.
- **Mistakes of the source put right:** the thirteen colonies were blank in 1775, Persia and the Dutch East Indies were swapped in 1895 to 1897, French islands were Portuguese in 1805 to 1808, New York was Dutch until 1669 and New Sweden lasted until 1658,
  Hong Kong was British until 1999, western New Guinea was Indonesian from 1950, and some countries became independent a year or two late.

Left open:

- **Straight or modern borders:** Louisiana, Florida and Maranhão. The western claims of the thirteen colonies are left out.
- **Virginia** includes West Virginia and Kentucky, **Massachusetts** includes Maine, and Plymouth is a part of Massachusetts from the start.
- **India:** of several hundred princely states only Hyderabad and Kashmir are drawn, because the source has no others.
- **Small islands** that the source leaves out, such as Saint Thomas, Nauru and Samoa, are not drawn.
- **Remainders** of the old names, such as "British Colonial Empire" for part of New York and Georgia in the War of Independence, stay where no colony fits.

### What step 8 did

**The sources, compared for Franconia in 1600:**

| Source | Members there | License | Use |
|---|---|---|---|
| Cliopatria | None by name, all "Minor States". Elsewhere the large ones, such as Bavaria, Saxony and Brandenburg | CC BY 4.0 | yes |
| OpenHistoricalMap | 12 of 100 km² or more, such as Mainz, Würzburg, Bamberg, Ansbach and Nuremberg. Bayreuth was refused | CC0 or CC BY 4.0 for each line we use | yes |
| ETH Zurich, [territories around 1400](https://doi.org/10.3929/ethz-b-000472585) and [in the 16th century](https://doi.org/10.3929/ethz-b-000472583) | Not compared: the license rules it out | CC BY-NC-SA 4.0: share-alike and non-commercial | no |
| [HistoGIS](https://histogis.acdh.oeaw.ac.at/shapes/source/detail/216), Vienna | Only the ten Imperial Circles, fitted to OpenStreetMap | Not stated on the page of the map | no |
| [Historical Atlas of the Low Countries](https://doi.org/10.34894/BTKFHV) | Outside this region | CC BY-SA 4.0: share-alike | no |
| Shepherd's atlas of 1911 | Can be traced by hand | Public domain | for gaps, later |

- **The look:** until 1648 a member has the Empire's color and a band in its own (class `member`). From 1649 it has its own color and no band (class `imperial state`), and the dashed red outline shows the Empire.
- **The members:** every member of 100 km² or more that OpenHistoricalMap has under a free license, with the large ones of Cliopatria. The rest stays in the Empire's color without a name.
- **The outline from 1260 on** is made from the members, so it follows the borders on the map. Lines that start with `outline:` give the part of Prussia, Austria, Denmark and Sweden inside.
- **Lands of a king outside:** the lands of Spain (Burgundian Circle), Hungary (1475 to 1491) and Denmark (Holstein) inside the Empire have the Empire's color until 1648. The Duchy of Prussia has Poland's color with Brandenburg's band until 1657.
- **After 1648** the Spanish Netherlands, Franche-Comté and Milan are vassals of Spain, then the Austrian Netherlands and Milan of Austria. Bohemia is a vassal of Austria from 1649 to 1749, when it lost its own chancellery.
- **Italy and Switzerland** are members until 1499. The reform of 1500 left them out of the Imperial Circles, and the emperor no longer governed there. By law, Italy stayed under him until 1797.
- **The Empire is dark green** (#305c30). Its old green was too close to Austria, Prussia, Burgundy and Milan for their bands to show.
- **Errors of the source fixed:** the Palatinate was called Trier. The Wettins' Meissen was called Ascania. Saxony was part of Poland from 1700 to 1756 and Tuscany part of Austria from 1738 to 1796. Sweden held half of Germany from 1632 to 1635. Holland was Bavaria, and Brandenburg was Bavaria, then Bohemia.
- **The detailed layer** no longer has members of the Empire, because it would cover the bands.

**Left open:**

- **No free shape** for Trier, Baden, Bayreuth, Hesse-Darmstadt, Speyer, Passau, Münster and most of the Saxon duchies. They are in the Empire's color without a name.
- **Shapes of a later year:** Württemberg has that of 1804, Mecklenburg of 1808, Brunswick-Lüneburg of 1712, Pomerania of 1660 and the Landgraviate of Hesse that of Hesse-Kassel in 1700. OpenHistoricalMap often has one shape for centuries.
- **Occupations in the Thirty Years War** are shown only for Pomerania and Lorraine.
- **The Palatinate on the Rhine** has no Heidelberg and Mannheim. The source draws it that way.
- **Land without a named state:** 23% of the Empire in 1500, 19% in 1600, 16% in 1700 and 14% in 1789. Besides small states it has large ones, such as Trier, Münster, Hildesheim, Jülich, Bayreuth and Saxe-Weimar.
- **Savoy** sat in the Imperial Diet after 1500, but is shown as independent.

**The stem duchies, 924 to 961** (Mark, 2026-12-27): Saxony, Franconia, Swabia, Bavaria and Lotharingia are tributaries of East Francia: their own color with a band in its color. In 962 they become members of the Empire. The shapes are those of OpenHistoricalMap.

- The source has Lotharingia in East Francia from 926. Its two halves follow from 959, and Lower Lotharingia stays until 1100.
- Saxony has Thuringia until 961. Bavaria has Carinthia until 975. The source gave that to Hungary until 960.
- The marches in the east and Friesland were not stem duchies and stay in the color of East Francia.
- The map calls the kingdom East Francia until 961. The source calls it "East Franks" and, from 911, "Kingdom of Germany". It also outlined it as the Holy Roman Empire from 922; that name now starts in 962.

**The finer borders in the main map** (Mark, 2026-12-27): the goal is to bring all finer borders into the main borders and then remove the layer "Finer detail". Done so far:

- France and the Empire, 926 to 1313: the main source's border was about 25 km off, in both directions. It now follows the OHM border. Hainaut and Cambrai are in Lotharingia and the Empire; the land around Vitry is in France, with Champagne from 990.
- The counts of Flanders held Aalst inside the Empire from about 1050, so it stays with Flanders from then on.
- France's dashed outline is gone from 922 to 1313. Its color and the bands of its fiefs show how far it reached, and the outline had the old border.
- Bohemia (924 to 989), Croatia (926 to 1102) and Burgundy (936 to 1032) have the OHM borders together with what the main source gives them beyond those. Their second versions are gone.
- The source's Kingdom of Arles is called Kingdom of Burgundy.
- The heirs of Charlemagne, 844 to 961:
  - **844 to 855:** West, Middle and East Francia, after the Treaty of Verdun. The main source divided them only in 850. Alsace is in Middle Francia and later in Lotharingia, which the OHM shape leaves out.
  - **Lotharingia:** its own kingdom from 856 to 869, divided from 870 to 879, East Francia from 880, a vassal kingdom under Zwentibold from 895 to 900. From 901 it is a duchy with a band: of East Francia, from 912 of West Francia, from 926 of East Francia again.
  - **Kingdom of Italy, 856 to 961:** the source named it after its ruler (West Franks, East Franks, Spoleto, Upper or Lower Burgundy). A shared king does not rename a kingdom.
  - **Provence and Burgundy:** Lower Burgundy from 856 to 863 and from 880, Upper Burgundy from 888, both with the OHM borders, and one Kingdom of Burgundy from 933. From 864 to 869 Lower Burgundy is divided between Lotharingia and Italy.
  - **East and West Francia, 882 to 886:** the source gave all of it to the West Franks. They stay two kingdoms, also under Charles the Fat from 885 to 887.
  - **Stem duchies before 924:** Saxony and Franconia from 906, Bavaria from 907, Swabia from 915, tributaries of East Francia as from 924 on.
  - **France:** the Kingdom of Aquitaine (845 to 877) and the Duchy of Burgundy (918 to 989) are fiefs.
  - **March of Verona, 952 to 961:** a tributary of East Francia.
- The Middle Ages, 975 to 1511:
  - **Venice, 705 to 1536:** the lagoon, which the source mostly left out, then Treviso (1339 to 1381 and from 1389), the mainland from 1406, Friuli from 1421, and Istria from 1300. Its lands overseas stay as the main source has them, except Corfu, which starts in 1386.
  - **Papal States, 1279 to 1511:** the finer line, with Ferrara and Benevento. Before 1279 they stay as they were. The Comtat Venaissin has a band of the Papal States.
  - **Hungary, 1001 to 1526:** the Carpathians are its border. The source gave the southeast of Transylvania to Volhynia, Bulgaria and the Mongols, and the north to Bohemia in 1305 to 1313. The Mongols stay in 1241 only. Belgrade and Syrmia stay with the main source.
  - **Poland, 1025 to 1100:** the finer line, but without Pomerania.
  - **Majorca, 1277 to 1344:** a vassal of Aragon, with Montpellier. Aragon held the islands from 1286 to 1298.
  - **Cospaia, 1441 to 1825:** new, 3 km².
- Austria and its neighbors before the Habsburgs (Mark, 2026-12-28). The source had only the Empire there:
  - **Austria:** part of Bavaria until 975, margraviate from 976, duchy from 1156, Bohemian from 1252, Habsburg from 1279 (shown as Austria). Always gold. Hungary holds the land around Vienna from 1001 to 1042, as both sources have it. The shape is that of the duchy after 1390, so it is too large for the first decades.
  - **Carinthia** until 1269 and from 1286 to 1334, **Carniola** from 1040, **Styria** from 1036 (Hungarian from 1254 to 1259), **Tyrol** from 1140 to 1362. The source called Tyrol "Styria" from 1260 to 1271.
  - **Bavaria, 1101 to 1259:** it ended in 1100 in the source. From 1181 it has the smaller borders of the Wittelsbachs, and Lower Bavaria is apart from 1255.
- Great Moravia and Nitra end in 907. The source had one shape for 900 to 910.
- Hungary has one color, also before 1000.
- The dashed outlines of empires and leagues follow the borders corrected in `data/added-shapes.csv`.
- Early modern, 1512 to 1799:
  - **Papal States:** the finer line until 1797, with Parma and Piacenza from 1512 to 1515 and from 1522 to 1544. Sora and Fondi belong to Naples.
  - **Venice, 1537 to 1796:** the finer line on the mainland, in Istria and in Dalmatia since 1700, and the islands of Dalmatia from 1421, which the source left out (Austrian from 1797). Aquileia and Gradisca are Austrian. In 1797 the Provisional Municipality is occupied by France.
  - **Dutch Republic, 1600 to 1794:** the finer line. The front against Spain until 1648 stays as the main source has it.
  - **The Swiss, 1649 to 1797:** their allies are lands of their own without a band: the Three Leagues, the Valais, Geneva, Mulhouse and Neuchâtel.
  - **France, to 1791:** the finer line with Savoy, Lorraine and Spain, and with the Netherlands from 1649 to 1678. The later outlines of France have no license we can use. Briançon was given to Savoy from 1588 to 1720. Lorraine is French from 1766, not 1769. The Barrois stays with Lorraine, whose duke governed it.
  - **Savoy and Sardinia, Genoa:** the finer line. Nice is with Savoy from 1500. The source gave it to Genoa, France or Monaco in many years. Monaco has only Monaco, Menton and Roquebrune until 1793.
  - **Small lands:** Noli (protectorate of Genoa), Bouillon (protectorate of France, occupied from 1793), the Republic of Liège in 1790, and Orange until 1712, which the source counted as Dutch or French.
  - **Liège, 1512 to 1793:** its land west of the Meuse was given to the Netherlands.
  - **Novellara** is left out, as a fief of the Empire under 100 km².
- German and Italian states, 1800 to 1870:
  - **The two Hesses, Nassau, Frankfurt, Hesse-Homburg, Waldeck, Isenburg (1814 and 1815):** the finer line. The source gave Kassel to Hanover, Mainz to Frankfurt and Koblenz to Nassau. The Grand Duchy of Hesse stays whole after 1866, although its north was in the North German Confederation.
  - **1866:** 1 July decides. Nassau and Frankfurt are still their own, because Prussian troops came in July. The Electorate of Hesse and Hanover are occupied by Prussia.
  - **Thuringia:** the source moved these states about from year to year. Saxe-Coburg and Gotha, Saxe-Altenburg and Reuss-Gera have the finer line. Until 1826 Gotha is with Altenburg. Saxe-Meiningen is new: the source had its land as Saxe-Coburg and Gotha. Weimar, Meiningen and Schwarzburg have the rough shapes of 1850 in all years, and Reuss-Greiz is missing.
  - **"Grand Duchy of Berg", 1814 to 1819:** it ended in 1813. In 1814 the Rhineland is Prussian, the land south of the Moselle Bavarian (governed with Austria), and Alsace French.
  - **Hohenzollern:** Hechingen and Sigmaringen are apart from 1806 to 1849, then Prussian. The source gave Sigmaringen itself to Baden.
  - **Papal States:** the finer line until 1860, with Benevento and Pontecorvo and the mountains south of Bologna. In 1861 to 1870 only Lazio.
  - **Sardinia, Parma, Modena, Italy:** the finer line. Nice is with Sardinia until 1859. The source had it as Monaco until 1847 and as Ottoman from 1848 to 1852. Venetia is Italian from 1867.
  - **Monaco, 1848 to 1939:** 2 km² at its real place. The source drew it at Nice. Menton and Roquebrune, free cities from 1848 to 1861, are with Sardinia and then France.
  - **Sizes:** where a line filled a gap in a land, the importer counted the rest of the land twice, so the Papal States and Venice were shown about twice too large in numbers (not on the map). Corrected.
  - **San Marco, 1848 and 1849:** new, the city alone.
  - **Switzerland, 1815 to 1874:** the finer line. Neuchâtel is a land of its own until 1847, without a band: a Swiss canton whose prince was the king of Prussia.
  - **Limburg** is Dutch from 1839.
- **1871 to today** (batch 7, 2026-12-28):
  - **Italy, Switzerland, Austria, Hungary, Poland, Luxembourg, Slovakia, Slovenia, Croatia, Bosnia, Yugoslavia:** the finer line. Germany, Czechoslovakia, Romania, Greece, Albania and the Soviet Union got what lies beyond it.
  - **The Italian northeast, 1919 to 1940:** Gorizia's hinterland, Zadar and Lastovo are Italian. The source gave them to Yugoslavia. The front of 1916 to 1918 stays.
  - **Czechoslovakia, 1969 to 1992:** a state of its own. The source has the Soviet Union until 1991. In 1938 it is still whole, because the borderlands were lost in October and November.
  - **Slovakia and Hungary, 1939 to 1944:** Bratislava is Slovak throughout, and Košice is Hungarian.
  - **Yugoslavia's names:** Kingdom of Serbs, Croats and Slovenes until 1929, Democratic Federal Yugoslavia in 1945, Federal People's Republic from 1946 to 1962. The color stays.
  - **Hungary, 1956 and 1957:** the People's Republic. The revolution did not include a 1 July.
  - **Austria, 1945:** one state. The source had only the occupation zones.
  - **Poland and the Soviet Union, 1945 to 1950:** the border before the exchange of 1951.
  - **New lands:** Free State of Fiume (1921 to 1923), Free Territory of Trieste (1947 to 1953, the zone under British and American troops), and the Saar Protectorate (1947 to 1956, a protectorate of France).
  - **Monaco, 1940 to today:** 2 km² at its real place.
  - **Islands** that the source left out: Dalmatia from 1814, and the small Italian islands from 1861.
  - **Croatia and Bosnia, 1992 to 1995:** the land that Serb and Croat forces held stays as the source has it, by the rule of actual control. The finer layer had the legal borders.
- **Goths, Franks and Lombards, 418 to 843** (batch 2, 2026-12-28):
  - **Visigoths, Burgundians, Soissons, Frisia, Carantania, Lombards, Papal States until 773:** the finer line. So has the Eastern Roman land in Italy, which also fills the gaps around Genoa and Naples.
  - **Vassals with a band:** Spoleto (570 to 774) and Benevento (577 to 774, and 788 to 792 under the Franks), Alamannia (500 to 746), Carantania (745 to 787 under Bavaria, then until 828 under the Franks), and the Kingdom of Aquitaine (781 to 844, a fief). Friuli and Tuscia were closer to the king, so they wait for the layer of provinces.
  - **Italy, 476 to 499:** the source leaves it empty. Now it has the Kingdom of Odoacer until 492 and the Ostrogoths from 493.
  - **Gaul, 661 to 673:** the source calls nearly all of it Aquitaine. Now it is the Kingdom of the Franks, and Aquitaine has its size of 674.
  - **Spain, 458:** the source gives it to the Visigoths for that year alone. Now it is Roman.
  - **Provence, 710 to 723:** Kingdom of the Franks. The source had two other names.
  - **Toulouse, 508 and 509:** Frankish, after the battle of 507.
  - **One color each** for the Lombards, the Ostrogoths, the Visigoths and the Franks, whatever the name of the state. In `data/countries.csv` every name has its own line with the same late color. Joining the names into one country would change the colors of about 130 other lands.
  - **Outlines of empires:** an outline that covers a part of a vassal now covers all of it. Before, the line could run through the vassal, as in Alamannia, in Hungary in 1666 and in Napoleon's Kingdom of Italy.
  - **Left as the source has it:** Bavaria and Thuringia have no Frankish band, and the Visigoths hold Spain until 717.
- What is left, in batches: [finer-borders-list.md](finer-borders-list.md).

**Where to go on** (stopped on 2026-12-26):

1. Build the tests and run them. The import and the other 419 tests passed. Seven tests of `LandsAreUnderTheRightOverlord` expected the old look or a wrong name. They are changed, but not run again.
2. Find better borders for the members. Mark does not like the ragged small shapes or the land without a name. Candidates:
   - [Princes and Townspeople](https://doi.org/10.7910/DVN/ZGSJED), Harvard Dataverse, CC0: border maps and the lord of about 2,400 cities in each year. The shapes seem to be computed from the cities, not drawn from real borders. Its documentation will tell. The site refuses scripts and the built-in browser, so Mark has to download it.
   - [Shepherd's atlas of 1911](https://maps.lib.utexas.edu/maps/historical/history_shepherd_1911.html): Central Europe about 1648 and about 1786, to be traced by hand.
   - **Best found (2026-12-27), by one author on Wikimedia Commons, CC BY 2.5 or share-alike by choice:** [the Empire around 1400](https://commons.wikimedia.org/wiki/File:HRR_1400.png) (3715 x 3966 pixels) and [in 1789](https://commons.wikimedia.org/wiki/File:HRR_1789.png) (2362 x 1928). Flat colors with clear borders, so a program can trace them. The author drew them after modern atlases (Putzger 1965, Westermann 1969 and others). CC BY 2.5 is not yet on the list of allowed licenses.
   - **Spruner-Menke, Hand-Atlas, 1880, public domain:** [plate 43](https://commons.wikimedia.org/wiki/File:Spruner-Menke_Handatlas_1880_Karte_43.jpg) (1492 to 1618), [plate 45](https://commons.wikimedia.org/wiki/File:Spruner-Menke_Handatlas_1880_Karte_45.jpg) (1648 to 1742) and [the southwest in 1789](https://commons.wikimedia.org/wiki/File:Spruner-Menke_Handatlas_1880_Karte_47.jpg). About 10,400 x 8,700 pixels for the first two. Much finer than Shepherd, but full of lettering, so harder to trace.
   - Droysen's Handatlas of 1886 and Putzger's Schul-Atlas of 1905 are also there in the public domain.
   - Not usable because of the license or price: the ETH Zurich data (CC BY-NC-SA), the Low Countries atlas (CC BY-SA), most other maps on Wikimedia Commons (CC BY-SA), Germany 1789 by Höckmann (sold). HistoGIS has only the Imperial Circles.

### What step 9 did

The layer "Finer detail (central Europe)" is gone (2026-12-28). There is one set of borders.

- **No longer on the map:** 23 Roman provinces and the Globular Amphora culture (3399 to 2799 BCE), a culture and not a state. The provinces are back since step 10.
- **Southern Gaul, 121 to 51 BCE:** the source leaves most of it empty, which the layer hid. It is Roman now, with the shape of Gallia Narbonensis.
- **Left as the source has it:** Pannonia is partly empty until about 50 CE, and the land beyond the Rhine from about 260.
- **OpenHistoricalMap** is now only a place to take shapes from, with `ohm:` in `data/added-shapes.csv`.
- **Removed:** `TwinFitter.cs`, which made room for the finer borders and no longer changed any record; `data/ohm-left-out.csv`; and the folder `data/ohm` of the map data. The credits of the cities are now in `cities/credits.json`, and the lists of refused data are `borders/refused.json` and `cities/refused.json`.
- **Colors:** the states of OpenHistoricalMap still count as neighbors when colors are chosen, so no color changed.
- **Kept for step 10:** `data/wikipedia-pages.json` and the command `wikipedia`. The lands that wait for the layer of provinces are in [finer-borders-list.md](finer-borders-list.md).

### What step 10 did

The layer "Provinces and states" is there (2026-12-28): 2,509 provinces. It is off when the map opens (Mark, 2026-12-28). The list is `data/provinces.csv`, the code `Provinces.cs`.

- **Rome:** the western provinces and the regions of Italy from OpenHistoricalMap. The East, Africa, Dacia and Britain are made from the shapes of the kingdoms before them, or of the Empire, so they are approximate.
- **Lands that waited:** the two halves of the Lombard kingdom, Friuli, Tuscia, Saxony, Friesland, Hersfeld, Hainaut and the others, in the years in which they are not lands of their own.
- **1806 to today in central Europe:** everything that OpenHistoricalMap has with a free license, such as the provinces of Prussia and the Austrian crownlands.
- **With their own years:** USA (Virginia with Kentucky and West Virginia, Massachusetts with Maine), Canada, Australia, West Germany and Germany, Switzerland, Belgium, the Netherlands, Spain, Italy, France since 2016, the United Kingdom, Mexico, Brazil, Argentina, Colombia, South Africa, Nigeria, Russia, Ukraine, Poland, Czechia, Turkey, Iran, India, Pakistan, China, Japan, Malaysia, Indonesia.
- **Only from 2022:** about 70 more countries, as in Natural Earth.
- **Left out:** countries whose provinces in Natural Earth are known to be out of date (such as Kenya, Nepal, Norway, Ghana, DR Congo, Ethiopia, Kazakhstan) or too small to draw (such as Hungary, Uganda, the Philippines).
- **Missing:** the thirteen colonies before 1776, US territories, the French departments, Bavaria, Saxony, Baden, Bohemia and Thuringia before 1945 (license), Rome after Diocletian, and any province of the Ottomans, China or Persia before today. The search does not find provinces yet.
- **Repaired on the way:** since step 9 the Play button stopped with an error.

### Seen on the way

- **The Commonwealth of Nations** is a league, not a state. The source uses its name from 2000 on for the United Kingdom with its overseas territories, so the map says "United Kingdom" there.
- **An open page during an import** mixed old names with new shapes: Britain was called Barbados, and Sweden had no color. The page now notices this and reloads.

## The data

One new list, `data/dependencies.csv`, edited by hand:

| Column | Example |
|---|---|
| land | Principality of Serbia |
| overlord | Ottoman Empire |
| class | vassal |
| from, to | 1815, 1878 |
| note | Autonomy confirmed by the Sultan in 1830 |
| citation, url | required |

The importer adds class and overlord to each record, and splits a record where its class changes during its years.
Missing lands need a shape too. In order of preference: Cliopatria in another year, OHM, treaty lines like those of North America, and last our own drawing from a source with a suitable license.

**One set of borders.** OHM stops being a layer. It becomes a place to take single shapes from, each one chosen by us and
fitted to its Cliopatria neighbors. Everything else in OHM is no longer drawn.

## The steps

Each step ends with Mark looking at the map before the next one starts.

1. **Trial.** Draw Serbia, Wallachia and Moldavia in 1835 by the rule. Settle width, dashes, coasts and small lands.
2. **Stop the hiding.** Leave out OHM's Ottoman Empire, then go through the other covered states.
3. **The list and the layer.** `dependencies.csv`, the importer, bands along the coast, a rule for the colors, the popup, the switch, and tests.
4. **The Ottomans**, 1400s to 1914. Done, except for what is listed under "What step 4 did".
   4a. **Austria and Hungary**, 1526 to 1867: Hungary, Croatia, Slavonia and Transylvania under Austria, and their borders with the Ottomans. Done, except for what is listed under "What step 4a did".
   4b. **France's fiefs**, 990 to about 1550, with England's lands in France. Done, except for what is listed under "What step 4b did".
   4c. **Napoleon's client states**, 1795 to 1813, as vassals of France: French blue inside, a band in their own color. Done, except for what is listed under "What step 4c did".
5. **Rome's client kingdoms**, about 100 BCE to 117 CE: Judea, Cappadocia, Commagene, Mauretania, Thrace, Nabataea, Bosporus, Armenia. Done, except for what is listed under "What step 5 did".
   5a. **Early Rome**, 750 to 338 BCE. Done, except for what is listed under "What step 5a did".
6. **Mandates and protectorates** between the wars: Iraq, Transjordan, Palestine, Syria and Lebanon, Tunisia, Morocco, Arabia and the former German colonies. Done, except for what is listed under "What step 6 did".
   6a. **Client states of the World Wars**: Germany's vassals in the East after the Treaty of Brest-Litovsk (1918), and the smaller Axis states (1939-1945). Done, except for what is listed under "What step 6a did".
7. **Colonies**, one region at a time: the Americas, then Asia, then Africa. The Canadian colonies change to the new look. Done, except for what is listed under "What step 7 did".
8. **The Holy Roman Empire.** Start by comparing sources and their licenses for one region and one year, before drawing anything. The look and the import are done. Mark is not satisfied with the borders of the members, see "Where to go on" under "What step 8 did".
9. **One set of borders.** Remove the "Finer detail" switch and what is left of the OHM layer. Update the README and `code-explained.md`. Done, see "What step 9 did".
10. **A layer of provinces and states** (Mark, 2026-12-27), after step 9: the internal borders of a country, to switch on and off. The provinces of Rome (the 23 of the OHM layer, and the East, which it lacks), the states of the USA, the provinces of Canada and others that can be found. Today's are in Natural Earth (public domain, already used); old ones are harder to find. Done, see "What step 10 did".

China's tributaries, Japan's empire and the princely states of India fit the same rule and can follow in any order.

## First list for the Ottomans

From general knowledge, to be checked against sources before use.

| Land | Years under the Ottomans | To settle |
|---|---|---|
| Wallachia | 1400s to 1878 | When tribute became vassalage |
| Moldavia | 1500s to 1878 | The same. Joined with Wallachia in 1859 |
| Crimean Khanate | 1478 to 1774 | |
| Transylvania | 1541 to 1699 | Start: 1541 or 1570 |
| Ragusa | 1458 to 1808 | Drawn as a tributary. Start year |
| Tunis | 1705 to 1881 | Autonomous province or vassal |
| Tripoli under the Karamanli | 1711 to 1835 | The same |
| Egypt | 1805 to 1914 | Shown as British from 1882 |
| Serbia | 1815 to 1878 | Start: 1815 in practice, 1830 by law |
| Samos | 1830s to 1912 | Not in the data as far as checked. Too small for a band at most zoom levels |
| Mount Lebanon | 1861 to 1915 | Needs a shape |
| Bulgaria | 1878 to 1908 | |
| Eastern Rumelia | 1878 to 1885 | Needs a shape |
| Crete | 1898 to 1913 | Cliopatria has it as "Cretan State" |

## First list for Napoleon and the World Wars

From general knowledge, to be checked against sources before use. "Detailed" means that only the finer detail (OHM) has the shape.

| Land | Years | Drawn as | To settle |
|---|---|---|---|
| Batavian Republic, then Kingdom of Holland | 1795 to 1810 | Vassal of France | The rough data has one name for both |
| Cisalpine, Ligurian, Roman and Helvetic Republics | 1797 to 1805 | Vassal of France | The Cispadane Republic is in the wrong years in the rough data (1800-1802) |
| Italian Republic, then Kingdom of Italy | 1802 to 1814 | Vassal of France | Napoleon was its president and king himself |
| Kingdom of Etruria | 1801 to 1807 | Vassal of France | |
| Kingdom of Naples | 1806 to 1815 | Vassal of France | Murat changed sides in 1814 |
| Kingdom of Westphalia, Grand Duchy of Berg | 1806 to 1813 | Vassal of France | Westphalia starts only in 1809 in the rough data, in 1808 in the detailed |
| Duchy of Warsaw | 1807 to 1813 | Vassal of France | Starts only in 1809 in the rough data. The king of Saxony was its duke |
| Spain under Joseph Bonaparte | 1808 to 1813 | Vassal of France | Needs a border against the Spanish who fought on |
| Confederation of the Rhine: Bavaria, Saxony, Württemberg, Baden and others | 1806 to 1813 | Larger members tributaries, small ones vassals | Allies with their own governments, but bound to send troops |
| Swiss Confederation, Danzig, Lucca | 1803 to 1814 | Vassal of France | Lucca is detailed only |
| Lithuania, Poland, Courland and the Baltic lands, Belarus, Ukraine | 1918 | Vassal of Germany | No shapes in either source. The rough Ukraine starts in 1919. On 1 July 1918 the map shows Germany, Russia and "Polish Armed Forces" |
| Finland, Georgia | 1918 | Vassal of Germany, or independent | Both have shapes in 1918 |
| Hungary | 1940 to 1944 | Tributary of Germany | Occupied from March 1944 |
| Croatia | 1941 to 1945 | Vassal of Germany | German and Italian troops held it. Italy shared control until 1943 |
| Slovakia | 1939 to 1945 | Vassal of Germany | Detailed only |
| Romania, Bulgaria, Finland | 1940 to 1944 | Tributary of Germany, or independent | Allies with their own governments |
| Vichy France | 1940 to 1944 | Vassal of Germany | Occupied from November 1942 |
| Italian Social Republic | 1943 to 1945 | Vassal of Germany | Detailed only |
| Albania | 1939 to 1944 | Vassal of Italy, then of Germany | |

## Decided with Mark on 2026-12-25

1. Tributaries have reversed colors: their own inside, the overlord's in the band.
2. Members of the Holy Roman Empire change their look at 1648.
3. Every named colony gets a band, not only those with self-rule.
4. The Ottomans come first after the trial.
5. The width and dashes of the trial are right. Zoomed far out there is no band, only a thin dashed border in the land's color.
6. The band follows the coast too.
7. Members of the Holy Roman Empire smaller than the free cities of Bremen or Frankfurt are not shown at all. Frankfurt, the smaller, has 106 km² in OHM,
   so the limit is 100 km². That keeps 78 of OHM's 114 members in 1600.
8. Before 1648, only the part of a state inside the Holy Roman Empire gets the Empire's color. Its lands outside have their own full color, unless they had another overlord.
   Ducal Prussia belonged to Brandenburg under Poland, so it has Poland's color with a dashed band in Brandenburg's.
9. Where two powers shared control, the one in actual control gives the color. Egypt from 1882 is British, not Ottoman.
10. The Papal States have only what the pope controlled. The Romagna and the Marches stay with the Franks and the Empire until 1278.
11. Small independent states are shown, whatever their size. The limit of 100 km² is only for members of the Holy Roman Empire.
12. Monaco is a tributary of France since the treaty of 1918, because France guides its foreign policy. Before that it was a protectorate of France (1642 to 1792) and of Sardinia (1815 to 1859).

## Decided with Mark on 2026-12-26

10. **One color per country, for as long as the state goes on.** A new government or name does not change it: the French monarchy, republics and empires are all one blue.
    Where there is no continuity the color may change, as from ancient Greece to Byzantium to modern Greece, or from the Parthians to the Sasanians. Britain is red, France is blue, the United States is another blue.
11. **Egypt.** The state of Muhammad Ali and the Khedivate are one country with one color. A vassal of the Ottomans from 1805, a tributary (own color, Ottoman band) once it has
    beaten them, and a British vassal from 1882.
12. **France's fiefs** get a French dashed band, also those held by the English king, who was the French king's vassal for them. England's lands in France so have England's color and a French band.
    Mark's reason: by law the English king was a vassal, but he was mostly at war with France and was the real ruler. So the band stays through the Hundred Years' War,
    except from 1361 to 1368, when the Treaty of Brétigny had freed Aquitaine from France.
13. **A shared king does not rename a kingdom.** Hungary in 1436 is labeled "Kingdom of Hungary". The union is told in the popup, not on the map.
14. **The Ottomans are green as in Europa Universalis IV**, and the original Caliphate is another green, the Islamic one.
15. **Occupied lands have the occupier's color**, also in a short war, with the band in their own color. So Wallachia is Austrian gold in 1790. The popup says "Occupied by" and who held it by law.
16. **Napoleon's client kingdoms are vassals of France. In the World Wars, Hungary is a tributary of Germany. Croatia and the eastern European states after Brest-Litovsk are its vassals.**
17. **The larger members of the Confederation of the Rhine are tributaries of France.** They are Bavaria, Saxony, Württemberg, Baden and Hesse.

## Decided with Mark on 2026-12-28

18. **CC BY 2.5 is allowed**, for the maps of the Empire and of the Confederation of the Rhine by Ziegelbrenner on Wikimedia Commons.
19. **Church lands in the Empire share one color**, pink, as is usual in atlases. Each keeps its own border and name.
20. **The states of 1789 are shown from 1720 to 1792**, until 1762 with older owners where they are known. Those of 1648 are shown until 1719, and until 1792 for small states that the map of 1789 leaves out. Borders inside the Empire changed little in those years. Known differences: Baden was two margraviates until 1771, and Oldenburg was Danish until 1773. The Palatinate counts as Bavaria from 1778, and Ansbach and Bayreuth as Prussia in 1792.
21. **The states of 1808 are shown from 1808 to 1810, those of 1812 from 1810 to 1813.** In 1810 the northwest still has the borders of 1808, because France took it only in December. The south has those of 1812 in the whole year 1810. Hanover, Fulda, Hanau, Bayreuth, Erfurt and Katzenelnbogen are "occupied" by France, which governed them itself.

## Mark's notes of 2026-12-26, checked against the data

"Rough" is Cliopatria, "detailed" is OHM.

| Note | What the data has | Goes to |
|---|---|---|
| Sudan may not have been under the Ottomans in the same way | One rough shape for Egypt and Sudan, 1822-1884. It must be cut before Sudan can look different | Step 4 |
| Egypt under Britain | After 1884 the rough data has only "British Africa" there, and Egypt returns in 1922. It needs a shape for 1885-1921 | Step 4 |
| The Hejaz strip | Rough: Ottoman, but under Egypt 1834-1841 and under Diriyah 1805-1813. The detailed Ottoman shape is gone since step 2 | Step 4 |
| Tunis and the Karamanli | Both are states in the rough data: Tunis 1706-1884, Tripoli 1713-1835. Algiers 1706-1833 is a third | Step 4 |
| Hungary in 1778 should be Austria's vassal | The rough data has no Hungary between 1547 and 1918, only the Habsburg Monarchy. The detailed one does: 1527-1805 in the north, 1699-1805 for the whole | Step 4a |
| Slavonia, Croatia | Detailed only: Croatia 1699-1804, Slavonia 1745-1805, the Military Frontier 1699-1762 | Step 4a |
| Transylvania and Hungary | A state in the rough data until 1695, then part of the Habsburg Monarchy. The detailed Hungary of 1699-1805 leaves it out, with nothing in its place. To research: a land of the Hungarian crown, but governed apart from Hungary from 1690 to 1867 | Step 4a |
| The Crimean Khanate as a tributary | A rough state, 1450-1782 | Step 4, needs research |
| 1720: Austria reaches too far south of the Danube | The rough data gives Austria Belgrade in 1718-1740. That much is right: the Treaty of Passarowitz of 1718 gave Austria northern Serbia, a strip of Bosnia and Oltenia, until 1739. How far south the line runs has to be compared | Step 4a |
| 1600-1800: too much for the Ottomans south of the cultivation line | The detailed Ottoman shape is gone since step 2. The rough one still has to be compared | Step 4 |
| 1555: more of Hungary not Ottoman in the detailed data | The rough data gives Habsburg Hungary to Spain until 1555 | Step 4a |
| "Habsburg Monarchy" should be Austria | Renamed in step 3 | Step 3 |

## Left for later

- Ending all borders at the shore, instead of drawing the sea over them. It may slow the map down.

## Still open

1. Which other places looked wrong in the finer detail? A list of year and place is enough.
2. The small losses that step 2 left, listed there.
