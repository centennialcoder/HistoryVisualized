import * as maplibregl from './lib/maplibre/maplibre-gl.mjs';
import { addYears, formatYear, makeScale, parseYear } from './timeline.js';
import { citiesFor, populationAt, sizeLimits } from './cities.js';
import { everydayNames, makeSearch, simplify, viewOf } from './search.js';

const $ = id => document.getElementById(id);
const getJson = async url => {
  const r = await fetch(url, { cache: 'no-cache' }); // asks the server whether the saved copy is still current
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

const cityLayout = { 'text-field': ['coalesce', ['get', 'label'], ['get', 'name']], 'text-max-width': 12, 'text-font': localFont, 'text-variable-anchor': ['left', 'right'], 'text-justify': 'auto', 'text-radial-offset': 0.65 };
const cityPaint = { 'text-color': '#3a0d0d', 'text-halo-color': 'rgba(255,255,255,0.8)', 'text-halo-width': 1.3 };
const dotSizes = [0.5, 0.65, 0.8, 1, 1.3]; // one more than the size limits in cities.js
const cityLayer = (id, filter) => ({
  id, type: 'symbol', source: 'major-cities', filter,
  layout: { ...cityLayout, 'icon-image': ['case', ['get', 'capital'], 'capital', 'city'], 'symbol-sort-key': ['get', 'order'],
    'icon-size': ['*', ['case', ['get', 'capital'], 1.25, 1], ['at', ['get', 'size'], ['literal', dotSizes]]],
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
  const key = list.map(c => `${c.id},${c.label ?? c.name},${c.minZoom},${c.size},${c.capital}`).join();
  if (key === shownCities) return;
  shownCities = key;
  map.getSource('major-cities').setData(collection(list.map(c => ({
    type: 'Feature', geometry: { type: 'Point', coordinates: c.at },
    properties: { id: c.id, name: c.label ?? c.name, minZoom: c.minZoom, size: c.size, capital: c.capital, top: c.top, order: c.order },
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

/** The borders drawn in a year, out of the active ones, and a function that gives their shapes. */
async function drawn(active) {
  const ids = [...new Set(active.map(chunkOf))];
  const loaded = new Map(await Promise.all(ids.map(async id => [id, await loadChunk(id)])));
  const shapeOf = b => loaded.get(chunkOf(b))[b.id];
  return { shapeOf, pick: () => oneOutline(withoutProvinces(active, shapeOf)) };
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
  const { shapeOf, pick } = await drawn(active);
  if (mine !== request) return false;
  shown = key;
  popup?.remove(); // it described borders that are no longer shown
  active = pick();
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
  $('stop').setAttribute('aria-disabled', !direction); // app.css shows a square when stopped and two bars while playing
  $('stop').title = direction ? 'Pause (Space)' : 'Stopped';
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
$('stop').onclick = () => { stop(); $('stop').blur(); }; // without the focus, Space plays again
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
  if (e.key === ' ') playing ? stop() : play(1);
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
  if (p.source === 'treaties' && p.record?.startsWith('https://')) line.append(' (', link('article', p.record), ')');
  return line;
};
const describeCity = p => {
  const parts = [element('h3', p.label ?? p.name)];
  if (p.localName && !p.label?.includes(p.localName)) parts.push(element('p', p.localName));
  parts.push(element('p', `${formatYear(p.from)} to ${p.to === index.lastYear ? 'today' : formatYear(p.to)}`));
  if (p.credit ?? p.upstream) parts.push(element('p', `Based on: ${p.credit ?? p.upstream}`, { className: 'upstream' }));
  return [...parts, sourceLine(p)];
};
const count = n => Number(n.toPrecision(n < 1000 ? 1 : 2)).toLocaleString('en-US');
const describePlace = place => {
  const { city, population, capitals } = populationAt(place, year);
  const parts = city ? describeCity(city) : [element('h3', place.label ?? place.name)];
  const facts = [];
  const from = (source, record) => sourceLine({ source, record, sourceVersion: cityData.versions[source], license: sourceById.get(source).license });
  for (const c of capitals) {
    facts.push(element('p', `Capital of ${c.state}${c.dated ? '' : ' (exact years not given)'}`), from(c.source, c.record));
  }
  if (population) {
    const { people, estimated, years, source, citation } = population;
    const note = years.length > 1 ? `estimated from ${years.map(formatYear).join(' and ')}`
      : years[0] !== year ? `figure for ${formatYear(years[0])}` : estimated ? 'estimated by the source' : '';
    facts.push(element('p', `${years[0] === year && !estimated ? '' : 'About '}${years[0] === year ? people.toLocaleString('en-US') : count(people)} people${source === 'un-cities' ? ' in the whole urban area' : ''}${note ? ` (${note})` : ''}`), from(source));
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
  if (b.treaties) {
    // Newest first. Only the borders of North America come from treaties and laws, also for an empire that reaches further.
    const line = element('p', 'North American borders by treaty or law: ', { className: 'upstream' });
    [...b.treaties].reverse().forEach((i, n) => line.append(n ? ', ' : '', index.treaties[i].url ? link(index.treaties[i].name, index.treaties[i].url) : index.treaties[i].name));
    parts.push(line);
    if (year < 1890) parts.push(element('p', 'Treaties and laws set these lines. Much of this land was still held by Native nations.', { className: 'upstream' }));
  }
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
$('credits').onclick = () => $('licenses').showModal();

// ---- Legend of city sizes ----

$('sizesButton').onclick = () => $('sizes').showModal();
$('sizeRows').append(...dotSizes.map((size, i) => {
  const from = sizeLimits[i - 1]?.toLocaleString('en-US'), to = sizeLimits[i]?.toLocaleString('en-US');
  const row = element('tr', '');
  row.append(...['city', 'capital'].map(icon => {
    const cell = element('td', ''), scale = size * (icon === 'capital' ? 1.25 : 1);
    const image = drawIcon(icon === 'capital' ? 5 : 0), canvas = element('canvas', '', { width: image.width, height: image.height });
    canvas.getContext('2d').putImageData(image, 0, 0);
    canvas.style.width = `${image.width / 2 * scale}px`; // the map draws the icons at twice the resolution
    cell.append(canvas);
    return cell;
  }), element('td', !from ? `under ${to}` : !to ? `${from} or more` : `${from} to ${to}`));
  return row;
}).reverse());

// ---- Search ----

const kinds = { country: 'State', territory: 'Member state', umbrella: 'Empire or league', city: 'City', modern: 'Modern city' };

/** All states by name, and all cities by place. The smaller cities are downloaded here, on the first search. */
async function searchEntries() {
  const states = new Map();
  for (const b of borderByKey.values()) {
    if (!states.has(b.name)) states.set(b.name, { kind: b.kind, name: b.name, names: [b.name, ...everydayNames(b.name)], borders: [], area: 0 });
    const state = states.get(b.name);
    if (b.kind !== 'umbrella') state.kind = b.kind;
    state.borders.push(b);
    state.area = Math.max(state.area, b.area);
    // "de:Hochstift Fulda" and "Georgia (country)" are searched without the language and the note.
    if (b.kind !== 'umbrella' && b.wikipedia) state.names.push(b.wikipedia.replace(/^\w{2,3}:/, '').replace(/ \(.*\)$/, ''));
    if (b.localName) state.names.push(b.localName);
  }
  for (const s of states.values()) {
    s.borders.sort((a, b) => a.from - b.from);
    s.from = s.borders[0].from;
    s.to = Math.max(...s.borders.map(b => b.to));
    s.weight = Math.min(1, 0.2 + Math.log10(1 + s.area) / 9) * (s.kind === 'umbrella' ? 0.6 : 1);
  }

  const cities = cityData.places.map(place => {
    const starts = [...place.cities.map(c => c.from), ...place.capitals.map(c => c.from), ...place.figures.map(f => f[0])].sort((a, b) => a - b);
    const from = starts.find(y => citiesFor([place], y).length);
    return { kind: 'city', name: place.name, names: [place.name, ...place.cities.flatMap(c => [c.name, c.localName ?? '']), place.label ?? ''], at: place.at, place, from,
      weight: Math.min(1, Math.log10(1 + Math.max(0, ...place.figures.map(f => f[1]))) / 7) };
  }).filter(c => c.from !== undefined);
  const near = new Map(); // the lists overlap, so a town already listed under the same name nearby is not listed again
  const isNew = (spelling, [x, y]) => {
    const name = simplify(spelling);
    const known = near.get(name) ?? near.set(name, []).get(name);
    return !known.some(([a, b]) => Math.abs(a - x) < 0.3 && Math.abs(b - y) < 0.3) && known.push([x, y]) > 0;
  };
  for (const c of cities) for (const name of new Set(c.names)) isNew(name, c.at);

  const [small, modern] = await Promise.all(['data/cities/others.json', 'data/base/modern-cities.json'].map(getJson));
  const towns = new Map();
  for (const { properties: p, geometry } of small.features) {
    const at = geometry.coordinates, key = `${p.name}/${at.map(x => x.toFixed(1))}`;
    if (towns.has(key)) towns.get(key).records.push(p);
    else if (isNew(p.name, at)) towns.set(key, { kind: 'city', name: p.name, names: [p.name, p.localName ?? ''], at, records: [p], weight: 0 });
  }
  for (const t of towns.values()) t.from = Math.min(...t.records.map(r => r.from));
  const today = modern.features.filter(f => isNew(f.properties.name, f.geometry.coordinates)).map(({ properties: p, geometry }) =>
    ({ kind: 'modern', name: p.name, names: [p.name], at: geometry.coordinates, modern: p, weight: Math.min(1, Math.log10(1 + Math.max(0, p.pop_max)) / 7) * 0.8 }));
  return [...states.values(), ...cities, ...towns.values(), ...today];
}

const isShownIn = (entry, y) => entry.borders ? entry.borders.some(b => b.from <= y && y <= b.to)
  : entry.place ? citiesFor([entry.place], y).length > 0
  : entry.modern ? y >= 1950 : entry.records.some(r => r.from <= y && y <= r.to);

const turnOn = group => {
  const box = document.querySelector(`[data-group="${group}"]`);
  if (!box.checked) { box.checked = true; setGroup(group, true); }
};

let findToken = 0;
/** Goes to a state or city. The year changes only if it is not on the map now: then to the first year that shows it. */
async function goTo(entry) {
  const mine = ++findToken;
  stop();
  popup?.remove();
  const start = year;
  if (innerWidth <= 700) $('layers').open = false; // it covers most of a narrow map
  if (entry.borders) {
    if (entry.borders.every(b => b.folder === 'ohm')) turnOn('detail');
    const usable = entry.borders.filter(b => b.folder !== 'ohm' || isOn('detail'));
    const now = usable.some(b => b.from <= start && start <= b.to);
    // Provinces of a larger state are left out of the map. A few years are tried, because each may need a download.
    let target, found = [], province = null;
    for (const y of [...new Set([...now ? [start] : [], ...usable.map(b => b.from)])].slice(0, 4)) {
      const { shapeOf, pick } = await drawn(activeIn(y));
      if (mine !== findToken || year !== start) return; // the visitor has moved on
      const named = list => list.filter(b => b.name === entry.name).map(b => ({ b, shape: shapeOf(b) }));
      found = named(pick());
      if (found.length) { target = y; break; }
      province ??= { y, found: named(activeIn(y)) };
    }
    const hidden = !found.length;
    if (hidden) ({ y: target, found } = province);
    turnOn(found.some(f => f.b.kind !== 'umbrella') ? 'polities' : 'umbrellas');
    const points = found.flatMap(({ shape }) => (shape.type === 'Polygon' ? [shape.coordinates] : shape.coordinates).flatMap(polygon => polygon[0]));
    const { clientWidth: width, clientHeight: height } = map.getContainer();
    const side = innerWidth > 700 && $('layers').open ? $('layers').offsetWidth + 24 : 24;
    const largest = found.reduce((a, f) => f.b.area > a.b.area ? f : a);
    const view = viewOf(points, { width: Math.max(width / 2, width - 2 * side), height: Math.max(height / 3, height - 2 * ($('controls').offsetHeight + 50)), screenHeight: height, fallback: largest.b.label, maxZoom: 9 });
    map.flyTo({ ...view, bearing: 0, pitch: 0 });
    if (!await showYear(target) || !hidden || mine !== findToken) return;
    const about = document.createElement('div');
    about.append(...describeBorder(largest.b));
    about.children[0].after(element('p', 'Not outlined on this map, because it was part of a larger state.'));
    popup?.remove();
    popup = new maplibregl.Popup({ maxWidth: '300px' }).setLngLat(largest.b.label).setDOMContent(about).addTo(map);
    popup.year = year;
    return;
  }
  turnOn(entry.modern ? 'modernCities' : 'cities');
  map.flyTo({ center: entry.at, zoom: Math.max(7, map.getZoom()), bearing: 0, pitch: 0 }); // every city is drawn from zoom 7
  if (!await showYear(entry.modern || isShownIn(entry, start) ? start : entry.from) || mine !== findToken) return;
  const content = document.createElement('div');
  const { modern, place, records } = entry;
  content.append(...(place ? describePlace(place)
    : records ? describeCity(records.find(r => r.from <= year && year <= r.to))
    : [element('h3', modern.name), element('p', 'Modern city'), sourceLine(modern)]));
  popup?.remove();
  popup = new maplibregl.Popup({ maxWidth: '300px' }).setLngLat(entry.at).setDOMContent(content).addTo(map);
  Object.assign(popup, { year, hasCity: !modern });
}

let search = null; // a promise, made on first use
const prepareSearch = () => {
  search ??= searchEntries().then(makeSearch);
  search.catch(() => search = null); // allow a retry after a failed download
  return search;
};
let results = [], chosen = -1, searchToken = 0;
const closeResults = () => {
  searchToken++;
  $('results').hidden = true;
  $('search').setAttribute('aria-expanded', false);
  $('search').removeAttribute('aria-activedescendant');
};
const showResults = (...items) => {
  $('results').replaceChildren(...items);
  $('results').hidden = false;
  $('search').setAttribute('aria-expanded', true);
};
const choose = i => {
  chosen = i;
  [...$('results').children].forEach((item, k) => item.setAttribute('aria-selected', k === i));
  $('search').setAttribute('aria-activedescendant', `result${i}`);
  $('results').children[i].scrollIntoView({ block: 'nearest' });
};
const note = text => element('li', text, { className: 'note' });
const pickResult = async i => {
  const { entry } = results[i];
  $('search').value = entry.name;
  closeResults();
  $('search').blur(); // hides the keyboard of a phone, and lets Space and the arrow keys control the map again
  // On a slow connection the borders of another year take a while.
  const slow = setTimeout(() => showResults(note(`Loading ${entry.name}…`)), 400), token = searchToken;
  try {
    await goTo(entry);
    clearTimeout(slow);
    if (token === searchToken) closeResults();
  }
  catch (error) { clearTimeout(slow); console.error(error); if (token === searchToken) showResults(note('The download failed. Try again.')); }
};

/** Lists what fits the typed text. Resolves to false if the text changed in the meantime. */
async function updateResults() {
  const mine = ++searchToken, text = $('search').value;
  results = []; chosen = -1;
  if (!text.trim()) { closeResults(); return true; }
  let find;
  try { find = await prepareSearch(); }
  catch (error) { console.error(error); if (mine === searchToken) showResults(note('The search could not load. Try again.')); return false; }
  if (mine !== searchToken) return false;
  results = find(text, entry => isShownIn(entry, year));
  if (!results.length) { showResults(note('No country or city found')); return true; }
  showResults(...results.map(({ entry, shown, name, label }, i) => {
    // A city found by another of its names shows both, such as "Constantinople (Istanbul)".
    const title = entry.at && name !== simplify(entry.name) ? `${label} (${entry.name})` : entry.name;
    const item = element('li', title, { id: `result${i}`, role: 'option' });
    const facts = [kinds[entry.kind]];
    if (entry.borders) facts.push(`${formatYear(entry.from)} to ${entry.to === index.lastYear ? 'today' : formatYear(entry.to)}`);
    // Several towns can share a name, so those also say where they are.
    if (entry.at && results.some(r => r.entry !== entry && r.entry.at && r.entry.name === entry.name)) {
      const [x, y] = entry.at;
      facts.push(`${Math.abs(y).toFixed(1)}° ${y < 0 ? 'S' : 'N'}, ${Math.abs(x).toFixed(1)}° ${x < 0 ? 'W' : 'E'}`);
    }
    if (!shown && !entry.modern) facts.push(`goes to ${formatYear(entry.from)}`);
    item.append(element('small', facts.join(' · ')));
    item.onclick = () => pickResult(i);
    return item;
  }));
  choose(0);
  $('results').scrollTop = 0;
  return true;
}
$('search').onfocus = () => { prepareSearch().catch(() => {}); if ($('search').value) { $('search').select(); updateResults(); } };
$('search').oninput = updateResults;
// The list does not close when the field loses the focus: on some phones that happens before the tap on a result arrives.
$('results').onmousedown = e => e.preventDefault(); // keeps the focus in the field
for (const type of ['pointerdown', 'focusin']) addEventListener(type, e => { if (!$('find').contains(e.target)) closeResults(); }, true);
$('search').onkeydown = e => {
  if (e.key === 'Escape') { closeResults(); return; }
  const step = { ArrowDown: 1, ArrowUp: -1 }[e.key];
  if (!step || !results.length || $('results').hidden) return;
  e.preventDefault();
  choose((chosen + step + results.length) % results.length);
};
$('find').onsubmit = async e => {
  e.preventDefault();
  if ((!results.length || $('results').hidden) && !await updateResults()) return;
  if (results.length) pickResult(Math.max(0, chosen));
};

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
