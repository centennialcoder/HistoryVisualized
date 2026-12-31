# Downloads the pinned map data into data/raw (about 680 MB). Files already present are kept.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$raw = Join-Path $PSScriptRoot '..\data\raw'
$ne = Join-Path $raw 'natural-earth'
$cliopatria = Join-Path $raw 'cliopatria'
New-Item -ItemType Directory -Force $ne, $cliopatria | Out-Null

function Get-DataFile($Url, $Path) {
    if (Test-Path $Path) { return }
    Write-Host "Downloading $(Split-Path $Path -Leaf)"
    Invoke-WebRequest $Url -OutFile "$Path.part" -UseBasicParsing
    Move-Item "$Path.part" $Path
}

$zip = Join-Path $cliopatria 'cliopatria.geojson.zip'
Get-DataFile 'https://github.com/Seshat-Global-History-Databank/cliopatria/raw/v0.2.2/cliopatria.geojson.zip' $zip
if (-not (Test-Path (Join-Path $cliopatria 'cliopatria.geojson'))) { Expand-Archive $zip $cliopatria }

$base = 'https://raw.githubusercontent.com/nvkelso/natural-earth-vector/v5.1.2/geojson'
foreach ($name in 'ne_50m_ocean', 'ne_10m_ocean', 'ne_50m_lakes', 'ne_10m_lakes', 'ne_10m_lakes_historic',
    'ne_50m_rivers_lake_centerlines', 'ne_10m_rivers_lake_centerlines',
    'ne_50m_admin_0_boundary_lines_land', 'ne_10m_admin_0_boundary_lines_land', 'ne_10m_populated_places_simple',
    'ne_10m_admin_0_countries', 'ne_10m_admin_1_states_provinces', 'ne_10m_rivers_north_america') {
    Get-DataFile "$base/$name.geojson" (Join-Path $ne "$name.geojson")
}

# Watersheds from the US Geological Survey (public domain): the Missouri and Hudson Bay basins, and the St. John River in Maine.
$usgs = Join-Path $raw 'usgs'
New-Item -ItemType Directory -Force $usgs | Out-Null
$wbd = 'https://hydro.nationalmap.gov/arcgis/rest/services/wbd/MapServer'
$shape = 'outSR=4326&maxAllowableOffset=0.005&geometryPrecision=4&f=geojson'
Get-DataFile "$wbd/1/query?where=huc2%20IN%20('09','10')&outFields=huc2,name&$shape" (Join-Path $usgs 'wbd-regions.geojson')
Get-DataFile "$wbd/2/query?where=huc4%3D'0101'&outFields=huc4,name&$shape" (Join-Path $usgs 'wbd-st-john.geojson')

$relief = Join-Path $ne 'NE2_HR_LC_SR_W.zip'
Get-DataFile 'https://naciscdn.org/naturalearth/10m/raster/NE2_HR_LC_SR_W.zip' $relief
$reliefDir = Join-Path $ne 'NE2_HR_LC_SR_W'
if (-not (Test-Path (Join-Path $reliefDir 'NE2_HR_LC_SR_W.tif'))) { Expand-Archive $relief $reliefDir -Force }

# OpenHistoricalMap changes daily and has no fixed releases, so each border and city records the snapshot date.
# Delete these files to fetch a newer snapshot.
$ohm = Join-Path $raw 'openhistoricalmap'
New-Item -ItemType Directory -Force $ohm | Out-Null
function Get-OhmQuery($Query, $Path) {
    if (Test-Path $Path) { return }
    Write-Host "Querying OpenHistoricalMap for $(Split-Path $Path -Leaf)"
    Invoke-WebRequest 'https://overpass-api.openhistoricalmap.org/api/interpreter' -Method Post -Body @{ data = $Query } `
        -UserAgent 'HistoryVisualized-importer' -OutFile "$Path.part" -UseBasicParsing
    Move-Item "$Path.part" $Path
}
# The Holy Roman Empire around 1400, in 1648 and in 1789, and the Confederation of the Rhine in 1806, 1808 and 1812, by Ziegelbrenner (Wikimedia Commons, CC BY 2.5). tools/trace-empire.cs traces all six.
$empire = Join-Path $raw 'hre-maps'
New-Item -ItemType Directory -Force $empire | Out-Null
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/6/67/HRR_1789.png' (Join-Path $empire 'HRR_1789.png')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/a/a0/HRR_1400.png' (Join-Path $empire 'HRR_1400.png')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/8/83/HRR_1648.png' (Join-Path $empire 'HRR_1648.png')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/d/d6/Rheinbund_1806,_political_map.png' (Join-Path $empire 'Rheinbund_1806.png')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/3/36/Rheinbund_1808,_political_map.png' (Join-Path $empire 'Rheinbund_1808.png')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/4/4d/Rheinbund_1812,_political_map.png' (Join-Path $empire 'Rheinbund_1812.png')
# Scanned pages of old atlases (Wikimedia Commons, public domain): Putzger 1803, and Droysen 1886 for the year 1000, the Hohenstaufen age and the 14th to 18th century. tools/trace-scan.cs traces them.
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/a/ac/Putzger_-_Deutschland_und_Italien_1803.jpg' (Join-Path $empire 'Putzger_1803.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/8/84/Germany_in_the_year_1000_%28Droysen%29.jpg' (Join-Path $empire 'Droysen_1886_year_1000.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/8/85/Professor_G._Droysens_Allgemeiner_historischer_Handatlas_1886_%28134037781%29.jpg' (Join-Path $empire 'Droysen_1886_Hohenstaufen.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/3/31/Deutschland_im_XIV._Jahrhundert.jpg' (Join-Path $empire 'Droysen_1886_14th_century.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/7/75/Deutschland_im_XV._Jahrhundert.jpg' (Join-Path $empire 'Droysen_1886_15th_century.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/1/17/Deutschland_im_XVI._Jahrhundert.jpg' (Join-Path $empire 'Droysen_1886_16th_century.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/d/d3/Deutschland_im_XVII._Jahrhundert.jpg' (Join-Path $empire 'Droysen_1886_17th_century.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/9/98/(Meyer)_Germany_and_German_Confederation,_1815-1866.jpg' (Join-Path $empire 'Meyer_1911_German_Confederation.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/a/a9/Deutschland_im_XVIII._Jahrhundert.jpg' (Join-Path $empire 'Droysen_1886_18th_century.jpg')
# India in 1765, 1805, 1837, 1857 and about 1930, from the atlas of the Imperial Gazetteer of India (Wikimedia Commons, public domain)
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/0/00/Political_maps_of_India_in_the_years_1765_and_1805%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._28%29.jpg' (Join-Path $empire 'Imperial_Gazetteer_plate_28.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/6/6f/Political_maps_of_India_in_the_years_1837_and_1857%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._29%29.jpg' (Join-Path $empire 'Imperial_Gazetteer_plate_29.jpg')
Get-DataFile 'https://upload.wikimedia.org/wikipedia/commons/7/78/Map_of_the_political_divisions_of_British_India%2C_published_in_the_%27Imperial_Gazetteer_of_India%27_%28Vol._XXVI%2C_Atlas%3B_1931_revised_edition%3B_plate_no._21%29.jpg' (Join-Path $empire 'Imperial_Gazetteer_plate_21.jpg')
# Population of 2,262 European cities, 700-2000, by Eltjo Buringh (CC0).
$buringh = Join-Path $raw 'buringh'
New-Item -ItemType Directory -Force $buringh | Out-Null
Get-DataFile 'https://ssh.datastations.nl/api/access/datafile/20415' (Join-Path $buringh 'european-urban-population.tab')

# Population and GDP per person since the year 1, Maddison Project Database 2023 (CC BY 4.0). tools/import-economy.cs reads it.
$maddison = Join-Path $raw 'maddison'
New-Item -ItemType Directory -Force $maddison | Out-Null
Get-DataFile 'https://dataverse.nl/api/access/datafile/421302' (Join-Path $maddison 'mpd2023.xlsx')

# Every border that touches Switzerland or its neighbors (south, west, north, east).
Get-OhmQuery '[out:json][timeout:170][maxsize:1000000000];relation["boundary"="administrative"]["admin_level"~"^[234]$"](43.5,2.0,51.5,17.5)->.r;.r out body;way(r.r);out tags geom;' (Join-Path $ohm 'central-europe.json')
# Dated cities and towns, worldwide.
Get-OhmQuery '[out:json][timeout:170];node["place"~"^(city|town)$"]["name"]["start_date"];out;' (Join-Path $ohm 'cities.json')
