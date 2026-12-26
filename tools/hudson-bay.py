"""Works out the watershed of Hudson Bay, the legal limit of Rupert's Land, and writes data/treaties/hudson-bay.geojson.

Only needed to make that file again. Needs Python with numpy, shapely and pillow, and the Natural Earth files of tools/fetch-data.ps1.
Heights: NOAA NCEI, ETOPO 2022 (CC0), https://doi.org/10.25921/fd45-gt74. About 9 MB are downloaded.
"""
import heapq, json, pathlib, urllib.request
import numpy as np
from PIL import Image, ImageDraw
from shapely import box, union_all
from shapely.geometry import Polygon, shape

root = pathlib.Path(__file__).resolve().parent.parent / 'data'
earth = root / 'raw' / 'natural-earth'
rows, columns = 841, 2671  # every second minute of arc: 44 to 72 degrees north, 141 to 52 degrees west
url = ('https://www.ngdc.noaa.gov/thredds/dodsC/global/ETOPO2022/60s/60s_bed_elev_netcdf/ETOPO_2022_v1_60s_N90W180_bed.nc.dods'
       '?lat%5B8040:2:9720%5D,lon%5B2340:2:7680%5D,z%5B8040:2:9720%5D%5B2340:2:7680%5D')
data = urllib.request.urlopen(url, timeout=120).read()
at = data.index(b'\nData:\n') + 7


def values(count, kind):
    global at
    result = np.frombuffer(data, kind, count, at + 8)
    at += 8 + result.nbytes
    return result.astype(float)


lat, lon = values(rows, '>f8'), values(columns, '>f8')
height = values(rows * columns, '>f4').reshape(rows, columns)
step = lon[1] - lon[0]
area = box(-142, 43, -51, 73)


def draw(files, paint):
    image = Image.new('L', (columns, rows), 0)
    canvas = ImageDraw.Draw(image)
    for file in files:
        for feature in json.loads((earth / f'{file}.geojson').read_text(encoding='utf-8'))['features']:
            if feature['geometry'] and (g := shape(feature['geometry'])).intersects(area):
                for part in getattr(g, 'geoms', [g]):
                    paint(canvas, part)
    return np.array(image) > 0


def pixels(line):
    return [((x - lon[0]) / step, (y - lat[0]) / step) for x, y in line.coords]


def fill(canvas, polygon):
    canvas.polygon(pixels(polygon.exterior), fill=1)
    for hole in polygon.interiors:
        canvas.polygon(pixels(hole), fill=0)


sea = draw(['ne_10m_ocean'], fill)
rivers = draw(['ne_10m_rivers_lake_centerlines', 'ne_10m_rivers_north_america'], lambda canvas, line: canvas.line(pixels(line), fill=1))
height[rivers & ~sea] -= 80  # water follows the known rivers, also where the land is almost flat
x, y = np.meshgrid(lon, lat)
# The Ogoki (1943) and Long Lake (1939) diversions now send water to Lake Superior that ran to Hudson Bay before.
for west, east, north in (-88.7, -87.6, 50.66), (-86.75, -85.9, 49.12):
    height[(abs(y - north) < .03) & (x > west) & (x < east)] = 900

# Rising water: starting from the sea, always continue from the lowest place reached. Each place drains to the sea it was reached from.
HUDSON, OTHER = 1, 2
hudson = ((x > -95.5) & (x < -64.6) & (y > 51) & (y < 66)) | ((x > -86) & (x < -70) & (y >= 66) & (y < 69.6))
basin = np.where(sea, np.where(hudson, HUDSON, OTHER), 0)
basin[0][~sea[0]] = basin[:, 0][~sea[:, 0]] = OTHER  # the southern and western edges
z, reached = height.ravel().tolist(), basin.ravel().tolist()
queue = [(0.0 if sea.flat[i] else max(z[i], 0.0), int(i)) for i in np.flatnonzero(basin.ravel())]
heapq.heapify(queue)
while queue:
    level, i = heapq.heappop(queue)
    if 0 < i % columns < columns - 1:
        for j in (i - columns - 1, i - columns, i - columns + 1, i - 1, i + 1, i + columns - 1, i + columns, i + columns + 1):
            if 0 <= j < len(z) and not reached[j]:
                reached[j] = reached[i]
                heapq.heappush(queue, (max(level, z[j]), j))

land = (np.array(reached).reshape(rows, columns) == HUDSON) & ~sea
strips = []
for r in range(rows):
    edges = np.flatnonzero(np.diff(np.r_[0, land[r].view(np.int8), 0]))
    strips += [box(lon[a] - step / 2, lat[r] - step / 2, lon[b - 1] + step / 2, lat[r] + step / 2) for a, b in zip(edges[::2], edges[1::2])]
mainland = max(union_all(strips, grid_size=1e-5).geoms, key=lambda p: p.area)
outline = [[round(a, 3), round(b, 3)] for a, b in Polygon(mainland.exterior).simplify(.035).exterior.coords]
(root / 'treaties' / 'hudson-bay.geojson').write_text(json.dumps({'type': 'FeatureCollection', 'features': [
    {'type': 'Feature', 'properties': {'name': 'hudson'}, 'geometry': {'type': 'Polygon', 'coordinates': [outline]}}]}, separators=(',', ':')) + '\n', encoding='utf-8', newline='\n')
print(len(outline), 'points')
