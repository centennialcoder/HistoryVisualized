import * as maplibregl from './lib/maplibre/maplibre-gl.mjs';
import { addYears, formatYear, makeScale, parseYear } from './timeline.js';
import { citiesFor, populationAt } from './cities.js';

const $ = id => document.getElementById(id);
const getJson = async url => {
  const r = await fetch(url);
  if (!r.ok) throw new Error(`${url}: ${r.status}`);
  return r.json();
};
const collection = features => ({ type: 'FeatureCollection', features });

const [index, detail, sources, cityCredits, cityData, lakeYears] = await Promise.all(
  ['data/borders/index.json', 'data/ohm/index.json', 'data/sources.json', 'data/ohm/city-credits.json', 'data/cities/places.json', 'data/base/lake-years.json'].map(getJson));
const sourceById = new Map(sources.map(s => [s.id, s]));
const changeYears = [...new Set([...index.changeYears, ...detail.changeYears])].sort((a, b) => a - b);

// Both sources use the same fields from here on. 'kind' is country, territory (a member state) or umbrella.
for (const b of index.borders) Object.assign(b, { key: `c${b.id}`, folder: 'borders', kind: b.umbrella ? 'umbrella' : 'country' });
for (const b of detail.borders) Object.assign(b, { key: `o${b.id}`, folder: 'ohm' });
const borderByKey = new Map([...index.borders, ...detail.borders].map(b => [b.key, b]));

const scale = makeScale(index.firstYear, index.lastYear);

// The address holds the view (#year=1500&map=6/47/8), so a view can be bookmarked or rendered again.
const hash = new URLSearchParams(location.hash.slice(1));
const [zoom, lat, lng] = (hash.get('map') ?? '').split('/').map(Number);
const hasView = [zoom, lat, lng].every(Number.isFinite);

const localFont = ['Segoe UI Regular'];
const geo = file => ({ type: 'geojson', data: `data/base/${file}.json` });
const detailZoom = 4; // coarse 1:50m shapes below this zoom, fine 1:10m shapes above
const byDetail = (id, file, make) => [
  { ...make, id: `${id}-50m`, source: `${file}-50m`, maxzoom: detailZoom },
  { ...make, id: `${id}-10m`, source: `${file}-10m`, minzoom: detailZoom },
];

const cityLayout = { 'text-field': ['get', 'name'], 'text-font': localFont, 'text-variable-anchor': ['left', 'right'], 'text-justify': 'auto', 'text-radial-offset': 0.65 };
const cityPaint = { 'text-color': '#3a0d0d', 'text-halo-color': 'rgba(255,255,255,0.8)', 'text-halo-width': 1.3 };
const cityLayer = (id, filter) => ({
  id, type: 'symbol', source: 'major-cities', filter,
  layout: { ...cityLayout, 'icon-image': ['case', ['get', 'capital'], 'capital', 'city'], 'symbol-sort-key': ['get', 'order'],
    'icon-size': ['*', ['case', ['get', 'capital'], 1.25, 1], ['match', ['get', 'size'], 0, 0.5, 1, 0.65, 2, 0.8, 3, 1, 1.3]],
    'text-size': ['match', ['get', 'size'], 0, 11, 1, 11.5, 2, 12.5, 3, 14, 16.5] },
  paint: cityPaint,
});

const map = new maplibregl.Map({
  container: 'map',
  center: hasView ? [lng, lat] : [15, 35],
  zoom: hasView ? zoom : 2,
  minZoom: 0.5,
  maxZoom: 10,
  attributionControl: { compact: true, customAttribution: sources.map(s => `${s.title} (${s.license})`) },
  style: {
    version: 8,
    // A true globe at every zoom. The "globe" setting would turn into flat Mercator above zoom 11.
    projection: { type: 'vertical-perspective' },
    sky: { 'atmosphere-blend': ['interpolate', ['linear'], ['zoom'], 0, 0.8, 5, 0.3, 7, 0] },
    sources: {
      relief: { type: 'raster', tiles: [new URL('data/relief/', location.href).href + '{z}/{x}/{y}.webp'], tileSize: 512, maxzoom: 5 },
      ...Object.fromEntries(['ocean', 'lakes', 'rivers', 'modern-borders'].flatMap(f =>
        ['50m', '10m'].map(d => [`${f}-${d}`, geo(`${f}-${d}`)]))),
      'river-names': geo('river-names'),
      'modern-cities': geo('modern-cities'),
      borders: { type: 'geojson', data: collection([]) },
      detail: { type: 'geojson', data: collection([]) },
      cities: { type: 'geojson', data: 'data/cities/others.json' },
      'major-cities': { type: 'geojson', data: collection([]) },
      names: { type: 'geojson', data: collection([]) },
    },
    layers: [
      { id: 'background', type: 'background', paint: { 'background-color': '#9db8cc' } },
      { id: 'relief', type: 'raster', source: 'relief' },
      // Fills are solid and the relief is laid over them. That way detailed borders fully cover the rough ones below.
      { id: 'umbrella-fill', type: 'fill', source: 'borders', filter: ['==', ['get', 'kind'], 'umbrella'], paint: { 'fill-color': ['get', 'color'], 'fill-opacity': 0.33, 'fill-antialias': false } },
      { id: 'polity-fill', type: 'fill', source: 'borders', filter: ['==', ['get', 'kind'], 'country'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      { id: 'polity-line', type: 'line', source: 'borders', filter: ['==', ['get', 'kind'], 'country'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 4, 1.4, 8, 2.6] } },
      { id: 'umbrella-line', type: 'line', source: 'borders', filter: ['all', ['==', ['get', 'kind'], 'umbrella'], ['get', 'outline']], layout: { 'line-join': 'round' }, paint: { 'line-color': '#6b0014', 'line-dasharray': [3, 2], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.9, 4, 2, 8, 3.2] } },
      { id: 'detail-fill', type: 'fill', source: 'detail', filter: ['==', ['get', 'kind'], 'country'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      { id: 'detail-line', type: 'line', source: 'detail', filter: ['==', ['get', 'kind'], 'country'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 4, 1.4, 8, 2.6] } },
      { id: 'territory-fill', type: 'fill', source: 'detail', filter: ['==', ['get', 'kind'], 'territory'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      { id: 'territory-line', type: 'line', source: 'detail', filter: ['==', ['get', 'kind'], 'territory'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 3, 0.3, 5, 0.9, 8, 1.8] } },
      { id: 'detail-umbrella-line', type: 'line', source: 'detail', filter: ['==', ['get', 'kind'], 'umbrella'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#6b0014', 'line-dasharray': [3, 2], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.9, 4, 2, 8, 3.2] } },
      // The border shapes have rough coasts, so the sea is drawn over them to give a true coastline.
      ...byDetail('ocean', 'ocean', { type: 'fill', paint: { 'fill-color': '#9db8cc' } }),
      // Laid over land and sea alike, so the slider shows the mountains and the sea floor. The picture has no lakes, so they go on top.
      { id: 'relief-over', type: 'raster', source: 'relief', paint: { 'raster-opacity': 0.4 } },
      ...byDetail('lakes', 'lakes', { type: 'fill', paint: { 'fill-color': '#9db8cc' } }),
      ...byDetail('rivers', 'rivers', { type: 'line', filter: ['<=', ['get', 'scalerank'], ['step', ['zoom'], 3, 3, 5, 5, 7, 6, 9, 8, 12]], paint: { 'line-color': '#4f86ad', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.4, 5, 1, 8, 2] } }),
      ...byDetail('modern-borders', 'modern-borders', { type: 'line', layout: { visibility: 'none' }, paint: { 'line-color': '#ffffff', 'line-dasharray': [2, 1.5], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 8, 2] } }),
      { id: 'modern-cities', type: 'symbol', source: 'modern-cities', filter: ['<=', ['get', 'min_zoom'], ['+', ['zoom'], 1]],
        layout: { visibility: 'none', 'text-field': ['concat', '• ', ['get', 'name']], 'text-font': localFont, 'text-size': 12, 'text-anchor': 'left', 'symbol-sort-key': ['get', 'scalerank'] },
        paint: { 'text-color': '#ffffff', 'text-halo-color': '#222', 'text-halo-width': 1.3 } },
      // Cities with no known population. The layer above them is placed first, so it wins where labels collide.
      { id: 'cities', type: 'symbol', source: 'cities', minzoom: 3, filter: ['==', ['get', 'rank'], 0],
        layout: { ...cityLayout, 'icon-image': 'city', 'icon-size': 0.5, 'text-size': 11, 'symbol-sort-key': ['+', ['*', ['get', 'rank'], 10000], ['get', 'from']] },
        paint: cityPaint },
      // River names follow smoothed curves made for each zoom level (RiverLabels.cs). Larger cities and state names win where they collide.
      // The spacing is small to give each name many spots to try along its river.
      { id: 'river-names', type: 'symbol', source: 'river-names', minzoom: 3, filter: ['==', ['get', 'level'], ['min', 8, ['floor', ['zoom']]]],
        layout: { 'symbol-placement': 'line', 'symbol-spacing': 110, 'text-max-angle': 60, 'text-field': ['get', 'name'], 'text-font': ['Segoe UI Italic'], 'text-letter-spacing': 0.08,
          'text-offset': [0, -0.65], 'text-padding': 2, 'symbol-sort-key': ['get', 'rank'],
          'text-size': ['interpolate', ['linear'], ['zoom'], 3, 11, 8, ['case', ['<=', ['get', 'rank'], 5], 14.5, 12]] },
        paint: { 'text-color': '#1d4f74', 'text-halo-color': 'rgba(255,255,255,0.75)', 'text-halo-width': 1.3 } },
      cityLayer('major-cities', ['all', ['<=', ['get', 'minZoom'], ['zoom']], ['!', ['get', 'top']]]),
      { id: 'names', type: 'symbol', source: 'names',
        layout: { 'text-field': ['get', 'name'], 'text-font': localFont, 'text-max-width': 7, 'text-padding': 3, 'text-variable-anchor': ['center', 'top', 'bottom', 'left', 'right'], 'text-radial-offset': 0.8, 'symbol-sort-key': ['-', 0, ['get', 'area']],
          'text-size': ['interpolate', ['linear'], ['zoom'],
            1, ['interpolate', ['linear'], ['get', 'area'], 1e5, 9, 1e7, 16],
            6, ['interpolate', ['linear'], ['get', 'area'], 1e3, 12, 1e6, 24]] },
        paint: { 'text-color': '#15110d', 'text-halo-color': 'rgba(255,250,240,0.85)', 'text-halo-width': 1.6 } },
      // The most important cities come before state names, which move aside for them.
      cityLayer('top-cities', ['all', ['<=', ['get', 'minZoom'], ['zoom']], ['get', 'top']]),
    ],
  },
});
map.addControl(new maplibregl.NavigationControl(), 'top-right');
map.addControl(new maplibregl.ScaleControl(), 'bottom-right');

// The buttons wrap on narrow screens, so app.css needs the panel's real height to keep the year above it.
new ResizeObserver(() => document.documentElement.style.setProperty('--controls', `${$('controls').offsetHeight}px`)).observe($('controls'));

/** Draws a dot or star at twice its size, so it stays sharp on dense screens. */
function drawIcon(points) {
  const canvas = Object.assign(document.createElement('canvas'), { width: 32, height: 32 });
  const c = canvas.getContext('2d');
  c.beginPath();
  if (points) for (let i = 0; i < points * 2; i++) {
    const angle = Math.PI * (i / points - 0.5), radius = i % 2 ? 6 : 13.5;
    c.lineTo(16 + radius * Math.cos(angle), 16 + radius * Math.sin(angle));
  } else c.arc(16, 16, 9, 0, 2 * Math.PI);
  c.closePath();
  c.lineWidth = 4; c.lineJoin = 'round'; c.strokeStyle = '#fff'; c.stroke();
  c.fillStyle = points ? '#a30d1d' : '#3a0d0d'; c.fill();
  return c.getImageData(0, 0, 32, 32);
}

// ---- Cities for a year ----

const placeById = new Map(cityData.places.map(p => [p.id, p]));
let shownCities = '';
function showCities() {
  // Where no list of city sizes covers the area yet, a missing figure says nothing about size.
  const early = ['all', ['==', ['get', 'rank'], 1], ['>', ['get', 'smallFrom'], year]];
  map.setFilter('cities', ['all', ['<=', ['get', 'from'], year], ['>=', ['get', 'to'], year], ['any', early, ['>=', ['zoom'], 6]]]);
  const list = citiesFor(cityData.places, year);
  const key = list.map(c => `${c.id},${c.name},${c.minZoom},${c.size},${c.capital}`).join();
  if (key === shownCities) return;
  shownCities = key;
  map.getSource('major-cities').setData(collection(list.map(c => ({
    type: 'Feature', geometry: { type: 'Point', coordinates: c.at },
    properties: { id: c.id, name: c.name, minZoom: c.minZoom, size: c.size, capital: c.capital, top: c.top, order: c.order },
  }))));
}

// ---- Lakes for a year ----

let shownLakes = null;
/** Some lakes, such as the Aral Sea, changed. The filter is set only when that happens, because it makes the map redraw them. */
function showLakes() {
  const period = lakeYears.filter(y => y <= year).length;
  if (period === shownLakes) return;
  shownLakes = period;
  for (const id of ['lakes-50m', 'lakes-10m'])
    map.setFilter(id, ['all', ['<=', ['coalesce', ['get', 'from'], year], year], ['>=', ['coalesce', ['get', 'to'], year], year]]);
}

// ---- Borders for a year ----

const chunks = new Map();
const loadChunk = id => { // id such as "ohm/3"
  if (!chunks.has(id)) {
    const request = getJson(`data/${id}.json`);
    request.catch(() => chunks.delete(id)); // allow a retry after a failed download
    chunks.set(id, request);
  }
  return chunks.get(id);
};
const chunkOf = b => `${b.folder}/${b.chunk}`;
const isOn = group => document.querySelector(`[data-group="${group}"]`).checked;
const activeIn = year => [...index.borders, ...(isOn('detail') ? detail.borders : [])].filter(b => b.from <= year && year <= b.to);

function insideRing([x, y], ring) {
  let inside = false;
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const [ax, ay] = ring[i], [bx, by] = ring[j];
    if ((ay > y) !== (by > y) && x < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
  }
  return inside;
}
const boxOf = geometry => {
  const box = [180, 90, -180, -90];
  for (const polygon of geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates)
    for (const [x, y] of polygon[0]) {
      box[0] = Math.min(box[0], x); box[1] = Math.min(box[1], y);
      box[2] = Math.max(box[2], x); box[3] = Math.max(box[3], y);
    }
  return box;
};
const covers = (b, geometry, [x, y]) => (b.box ??= boxOf(geometry))[0] <= x && x <= b.box[2] && b.box[1] <= y && y <= b.box[3]
  && (geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates).some(polygon => insideRing([x, y], polygon[0]) && !polygon.slice(1).some(hole => insideRing([x, y], hole)));


/**
 * OpenHistoricalMap gives member states of the Holy Roman Empire and provinces of a kingdom the same level.
 * Outside the empire, a territory inside a much larger state is taken to be a province and is left out.
 */
function withoutProvinces(active, shapeOf) {
  const isEmpire = b => b.kind === 'umbrella' && b.name === 'Holy Roman Empire';
  const empires = active.filter(isEmpire), countries = active.filter(b => b.kind === 'country');
  const isProvince = t => countries.some(c => c.area > 3 * t.area && covers(c, shapeOf(c), t.label)
    && (c.folder === 'ohm' || !empires.some(e => covers(e, shapeOf(e), t.label))));
  return active.filter(b => b.kind !== 'territory' || !isProvince(b));
}

/**
 * Where both sources outline the same empire, only one outline is drawn. Cliopatria's is kept while Cliopatria also colors the
 * empire as one state, so the line follows the color. Otherwise the detailed one is kept: Cliopatria's then covers only minor states.
 */
function oneOutline(active) {
  const names = (folder, kind) => new Set(active.filter(b => b.folder === folder && b.kind === kind).map(b => b.name));
  const colored = names('borders', 'country'), rough = names('borders', 'umbrella');
  const kept = active.filter(b => !(b.folder === 'ohm' && b.kind === 'umbrella' && colored.has(b.name) && rough.has(b.name)));
  const detailed = new Set(kept.filter(b => b.folder === 'ohm' && b.kind === 'umbrella').map(b => b.name));
  for (const b of kept) b.outline = b.folder === 'ohm' || !detailed.has(b.name);
  return kept;
}

const empireNames = new Set(detail.borders.filter(b => b.kind === 'umbrella').map(b => b.name));

/** The point of an empire that is farthest from its edges and from the detailed states drawn over it. */
function clearSpot(empire, shape, isCovered) {
  if (!isCovered(empire.label)) return empire.label;
  const [west, south, east, north] = boxOf(shape), size = 24, narrow = Math.cos((south + north) / 2 * Math.PI / 180);
  const clear = [], blocked = [];
  for (let i = -1; i <= size; i++) for (let j = -1; j <= size; j++) {
    const point = [west + (i + 0.5) / size * (east - west), south + (j + 0.5) / size * (north - south)];
    (covers(empire, shape, point) && !isCovered(point) ? clear : blocked).push(point);
  }
  let best = empire.label, most = 0;
  for (const p of clear) {
    const room = Math.min(...blocked.map(q => Math.hypot((p[0] - q[0]) * narrow, p[1] - q[1])));
    if (room > most) [best, most] = [p, room];
  }
  return best;
}

let year = null;
let shown = '';
let request = 0;
let popup = null;

/** Shows a year. Resolves to false if a newer request replaced this one. */
async function showYear(newYear) {
  year = Math.min(index.lastYear, Math.max(index.firstYear, newYear || 1));
  const mine = ++request;
  $('year').textContent = formatYear(year);
  if (document.activeElement !== $('slider') || playing) $('slider').value = scale.toFraction(year) * 10000;
  $('slider').setAttribute('aria-valuetext', formatYear(year));
  saveView();

  if (popup?.year !== year && popup?.hasCity) popup.remove(); // it gave the population of another year
  let active = activeIn(year);
  showCities();
  showLakes();
  const key = active.map(b => b.key).join();
  if (key === shown) return true;
  const ids = [...new Set(active.map(chunkOf))];
  const loaded = new Map(await Promise.all(ids.map(async id => [id, await loadChunk(id)])));
  if (mine !== request) return false;
  shown = key;
  popup?.remove(); // it described borders that are no longer shown
  const shapeOf = b => loaded.get(chunkOf(b))[b.id];
  active = oneOutline(withoutProvinces(active, shapeOf));
  const features = folder => collection(active.filter(b => b.folder === folder).map(b => ({
    type: 'Feature', geometry: shapeOf(b), properties: { key: b.key, color: b.color, kind: b.kind, area: b.area, outline: b.outline },
  })));
  map.getSource('borders').setData(features('borders'));
  map.getSource('detail').setData(features('ohm'));

  // One label per state: skip rough borders hidden under detailed ones, and umbrellas named like a member.
  // An empire keeps its name, because the detailed states over it are its members.
  const detailed = active.filter(b => b.folder === 'ohm');
  const cover = detailed.filter(b => b.kind !== 'umbrella');
  const members = new Set(active.filter(b => b.kind !== 'umbrella').map(b => b.name));
  const detailedNames = new Set(detailed.map(b => b.name));
  const isCovered = point => cover.some(d => covers(d, shapeOf(d), point));
  const labeled = active.filter(b => b.folder === 'ohm'
    ? b.kind !== 'umbrella' || !members.has(b.name)
    : !detailedNames.has(b.name) && !(b.kind === 'umbrella' && members.has(b.name)) && (empireNames.has(b.name) || !isCovered(b.label)));
  map.getSource('names').setData(collection(labeled.map(b => ({
    type: 'Feature', geometry: { type: 'Point', coordinates: b.folder === 'borders' && empireNames.has(b.name) ? clearSpot(b, shapeOf(b), isCovered) : b.label },
    properties: { name: b.name, area: b.area },
  }))));
  return true;
}

// ---- Playback ----

let playing = 0; // 1 forward, -1 backward, 0 stopped
let playToken = 0;

async function play(direction) {
  playing = direction;
  const token = ++playToken;
  $('play').setAttribute('aria-pressed', direction > 0);
  $('back').setAttribute('aria-pressed', direction < 0);
  let last = performance.now(), owed = 0;
  while (playing && token === playToken) {
    const now = await new Promise(requestAnimationFrame);
    if (token !== playToken) return;
    // Limit the step so a hidden tab or slow download does not cause a jump through history.
    owed += Math.min(250, Math.max(0, now - last)) / 1000 * Number($('speed').value);
    last = now;
    const step = Math.floor(owed);
    if (!step) continue;
    owed -= step;
    const target = addYears(year, step * direction);
    for (const b of activeIn(addYears(target, 50 * direction))) loadChunk(chunkOf(b)).catch(() => {});
    await showYear(target);
    if (year === index.firstYear && direction < 0 || year === index.lastYear && direction > 0) stop();
  }
}
const stop = () => play(0);
const toggle = direction => playing === direction ? stop() : play(direction);
const jump = target => { stop(); return showYear(target); };
const nextChange = () => jump(changeYears.find(y => y > year) ?? index.lastYear);
const previousChange = () => jump(changeYears.findLast(y => y < year) ?? index.firstYear);

$('play').onclick = () => toggle(1);
$('back').onclick = () => toggle(-1);
$('next').onclick = nextChange;
$('prev').onclick = previousChange;
$('slider').oninput = e => jump(scale.toYear(e.target.value / 10000));
$('goto').onsubmit = e => {
  e.preventDefault();
  const target = parseYear($('gotoYear').value);
  $('gotoYear').setCustomValidity(target === null ? 'Enter a year such as 1492 or 44 BC' : '');
  $('gotoYear').reportValidity();
  if (target !== null) jump(target);
};
$('gotoYear').oninput = e => e.target.setCustomValidity('');
addEventListener('keydown', e => {
  if (e.target.matches('input, select, button, summary') || e.ctrlKey || e.altKey || e.metaKey) return;
  if (e.key === ' ') toggle(1);
  else if (e.key === 'ArrowRight') nextChange();
  else if (e.key === 'ArrowLeft') previousChange();
  else return;
  e.preventDefault();
  e.stopPropagation(); // the map also pans with the arrow keys
}, true);
for (const y of [-3400, -2000, -1000, -500, 1, 500, 1000, 1500, 1700, 1800, 1900, index.lastYear]) {
  const tick = document.createElement('span');
  tick.textContent = formatYear(y).replace(' CE', '');
  tick.style.left = `${scale.toFraction(y) * 100}%`;
  $('ticks').append(tick);
}

// ---- Layers panel, details and credits ----

const pair = id => [`${id}-50m`, `${id}-10m`];
const groups = {
  polities: ['polity-fill', 'polity-line', 'detail-fill', 'detail-line', 'territory-fill', 'territory-line'],
  detail: [], // handled when the year is drawn, because labels and rough borders depend on it
  names: ['names'], cities: ['cities', 'major-cities', 'top-cities'], umbrellas: ['umbrella-fill', 'umbrella-line', 'detail-umbrella-line'],
  rivers: [...pair('rivers'), 'river-names'], modernBorders: pair('modern-borders'), modernCities: ['modern-cities'],
};
const setGroup = (name, on) => {
  for (const id of groups[name]) map.setLayoutProperty(id, 'visibility', on ? 'visible' : 'none');
  if (name === 'detail' && year !== null) showYear(year);
};
const setOpacity = value => {
  map.setPaintProperty('relief-over', 'raster-opacity', 1 - value);
  // The same mix as the sea gets: its own color with the relief picture's shallow water over it.
  const color = [[157, 115], [184, 172], [204, 212]].map(([sea, relief]) => Math.round(sea * value + relief * (1 - value)));
  for (const id of pair('lakes')) map.setPaintProperty(id, 'fill-color', `rgb(${color})`);
};
for (const box of document.querySelectorAll('[data-group]')) box.onchange = () => setGroup(box.dataset.group, box.checked);
$('opacity').oninput = e => setOpacity(e.target.value / 100);

const element = (tag, text, props = {}) => Object.assign(document.createElement(tag), { textContent: text, ...props });
const link = (text, href) => element('a', text, { href, target: '_blank', rel: 'noopener' });

const sourceLine = p => {
  const line = element('small', `Source: ${sourceById.get(p.source).title}, ${p.sourceVersion}, ${p.license}`);
  if (p.source === 'wikidata' && p.record) line.append(' (', link(p.record, `https://www.wikidata.org/wiki/${p.record}`), ')');
  if (p.source === 'openhistoricalmap') line.append(' (', link(p.record, `https://www.openhistoricalmap.org/${p.record}`), ')');
  return line;
};
const describeCity = p => {
  const parts = [element('h3', p.name)];
  if (p.localName) parts.push(element('p', p.localName));
  parts.push(element('p', `${formatYear(p.from)} to ${p.to === index.lastYear ? 'today' : formatYear(p.to)}`));
  if (p.credit ?? p.upstream) parts.push(element('p', `Based on: ${p.credit ?? p.upstream}`, { className: 'upstream' }));
  return [...parts, sourceLine(p)];
};
const count = n => Number(n.toPrecision(n < 1000 ? 1 : 2)).toLocaleString('en-US');
const describePlace = place => {
  const { city, population, capitals } = populationAt(place, year);
  const parts = city ? describeCity(city) : [element('h3', place.name)];
  const facts = [];
  const from = (source, record) => sourceLine({ source, record, sourceVersion: cityData.versions[source], license: sourceById.get(source).license });
  for (const c of capitals) {
    facts.push(element('p', `Capital of ${c.state}${c.dated ? '' : ' (exact years not given)'}`), from(c.source, c.record));
  }
  if (population) {
    const { people, estimated, years, source, citation } = population;
    const note = years.length > 1 ? `estimated from ${years.map(formatYear).join(' and ')}`
      : years[0] !== year ? `figure for ${formatYear(years[0])}` : estimated ? 'estimated by the source' : '';
    facts.push(element('p', `${years[0] === year && !estimated ? '' : 'About '}${years[0] === year ? people.toLocaleString('en-US') : count(people)} people${note ? ` (${note})` : ''}`), from(source));
    const cited = cityData.citations[citation];
    if (cited) facts.splice(-1, 0, cited.url ? link(cited.text, cited.url) : element('p', cited.text, { className: 'upstream' }));
  } else facts.push(element('p', 'Population not known for this year'));
  return [parts[0], ...facts, ...parts.slice(1)];
};
const describeBorder = b => {
  const parts = [element('h3', b.name)];
  if (b.localName && b.localName !== b.name) parts.push(element('p', b.localName));
  parts.push(element('p', `These borders: ${formatYear(b.from)} to ${b.to === index.lastYear ? 'today' : formatYear(b.to)}`));
  if (b.folder === 'borders' && b.to > index.sourceLastYear && year > index.sourceLastYear)
    parts.push(element('p', `The source ends in ${index.sourceLastYear}. Later years assume no change.`, { className: 'upstream' }));
  // Detailed borders of coastal states include territorial waters, so their area is not the land area.
  if (b.folder === 'borders') parts.push(element('p', `${b.area.toLocaleString('en-US')} km²`));
  if (b.wikipedia) {
    // The detailed borders name the language first, as in "de:Hochstift Fulda", because some states have no English page.
    const [, language, title] = b.folder === 'ohm' ? b.wikipedia.match(/^(\w+):(.+)$/) : [, 'en', b.wikipedia];
    const text = language === 'en' ? 'Wikipedia' : `Wikipedia (in ${new Intl.DisplayNames(['en'], { type: 'language' }).of(language)})`;
    parts.push(link(text, `https://${language}.wikipedia.org/wiki/${encodeURIComponent(title.replaceAll(' ', '_'))}`), element('p', ''));
  }
  else if (/^Q\d+$/.test(b.wikidata)) parts.push(link('Wikidata', `https://www.wikidata.org/wiki/${b.wikidata}`), element('p', ''));
  for (const r of (b.rivers ?? []).map(i => index.rivers[i]).filter(r => r.from <= year && year <= r.to))
    parts.push(element('p', `River border, ${r.name}: `, { className: 'upstream' })), parts.at(-1).append(link(r.citation, r.url));
  if (b.upstream?.length) {
    const more = b.upstream.length > 3 ? ` and ${b.upstream.length - 3} more` : '';
    parts.push(element('p', `Based on: ${b.upstream.slice(0, 3).map(i => detail.upstream[i]).join('; ')}${more}`, { className: 'upstream' }));
  }
  return [...parts, sourceLine(b)];
};

map.on('click', e => {
  const hits = ids => {
    const layers = ids.filter(id => map.getLayoutProperty(id, 'visibility') !== 'none');
    return layers.length ? map.queryRenderedFeatures(e.point, { layers }).map(f => f.properties) : [];
  };
  const borders = ids => [...new Set(hits(ids).map(p => p.key))].map(key => borderByKey.get(key));
  const major = hits(['top-cities', 'major-cities'])[0], city = major ?? hits(['cities'])[0];
  // The first match is the one on top. Rough borders count only where no detailed one covers them.
  const found = [borders(['territory-fill', 'detail-fill']), borders(['polity-fill', 'umbrella-fill'])].find(list => list.length) ?? [];
  if (!city && !found.length) return;
  const content = document.createElement('div');
  content.append(...(major ? describePlace(placeById.get(major.id)) : city ? describeCity(city) : []), ...found.flatMap(describeBorder));
  popup?.remove();
  popup = new maplibregl.Popup({ maxWidth: '300px' }).setLngLat(e.lngLat).setDOMContent(content).addTo(map);
  Object.assign(popup, { year, hasCity: !!city });
});

for (const s of sources) {
  const item = element('li', `${s.attribution}. `);
  item.append(link('Source', s.url), ' · ', link(`License (${s.license})`, s.licenseUrl));
  const credits = [...new Set([...detail.credits, ...cityCredits])];
  if (s.id === 'openhistoricalmap' && credits.length) {
    item.append(element('p', 'Some of its border lines and cities are CC BY 4.0 (border lines simplified here), credited to:'));
    const list = document.createElement('ul');
    list.append(...credits.map(c => element('li', c)));
    item.append(list);
  }
  $('sources').append(item);
}
$('aboutButton').onclick = () => $('about').showModal();
$('credits').onclick = () => $('licenses').showModal();

// ---- Start ----

let saveTimer;
function saveView() {
  clearTimeout(saveTimer);
  saveTimer = setTimeout(() => {
    const c = map.getCenter();
    history.replaceState(null, '', `#year=${year}&map=${map.getZoom().toFixed(2)}/${c.lat.toFixed(3)}/${c.lng.toFixed(3)}`);
  }, 300);
}
map.on('moveend', saveView);
map.on('error', e => console.error(e.error?.message ?? e));

await new Promise(resolve => map.isStyleLoaded() ? resolve() : map.once('style.load', resolve));
map.addImage('city', drawIcon(0), { pixelRatio: 2 });
map.addImage('capital', drawIcon(5), { pixelRatio: 2 });
for (const box of document.querySelectorAll('[data-group]')) setGroup(box.dataset.group, box.checked);
setOpacity($('opacity').value / 100);
await showYear(parseYear(hash.get('year') ?? '') ?? 1500);

/** For the later video export: draws one exact year and camera, and resolves when the frame is complete. */
window.atlas = {
  map, index, detail, showYear: jump, play, stop,
  async renderFrame(frameYear, camera) {
    stop();
    if (camera) map.jumpTo(camera);
    const idle = new Promise(resolve => map.once('idle', resolve));
    await showYear(frameYear);
    map.triggerRepaint();
    await idle;
  },
};
