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

const [index, sources, cityCredits, cityData, lakeYears] = await Promise.all(
  ['data/borders/index.json', 'data/sources.json', 'data/cities/credits.json', 'data/cities/places.json', 'data/base/lake-years.json'].map(getJson));
const sourceById = new Map(sources.map(s => [s.id, s]));
const { changeYears } = index;

// The color of Austria and its lands already shows how far it reached. The source's outline of it still has the borders that data/added-shapes.csv corrects.
// The empire of the Carolingians ended in 888. The source keeps its name for France and its neighbors until 989.
index.borders = index.borders.filter(b => !(b.umbrella && b.from >= 888 && b.to <= 989 && b.name.endsWith('Carolingian Empire')));
index.borders = index.borders.filter(b => !(b.umbrella && (b.name === 'Austria' && b.from >= 1459
  || / subject to Holy Roman Empire$/.test(b.name)
  || /^(French (First Republic|Directory|Consulate)|First French Empire)$/.test(b.name) && b.to <= 1814 || /^(Spanish|Portuguese) Empire$/.test(b.name) && b.from >= 1809 && b.to <= 1813)));
for (const b of index.borders) Object.assign(b, { kind: b.umbrella ? 'umbrella' : 'country', outline: b.umbrella && hasOutline(b) });
const borderById = new Map(index.borders.map(b => [b.id, b]));

/** Some outlines of empires are not drawn, because the colors and bands of the lands show the same more exactly. */
function hasOutline(b) {
  if (/^(Holy Roman Empire|East Francia)$/.test(b.name)) return b.to > 1648; // until then the color shows its extent
  // France's lands show their king by a band, and the source's line is about 25 km off.
  if (/^(Carolingian Empire|(.* nominally subject to )?Kingdom of France)$/.test(b.name) && b.from >= 922 && b.to <= 1313) return false;
  // The same rough line, between kingdoms of their own.
  return !(/^((.* nominally subject to )?Carolingian Empire)$/.test(b.name) && b.from >= 850 && b.to <= 921);
}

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
      bands: { type: 'geojson', data: collection([]) }, // lands under an overlord, with shapes that end at the shore
      merged: { type: 'geojson', data: collection([]) }, // borders to paint over when those lands are not told apart
      cities: { type: 'geojson', data: 'data/cities/others.json' },
      'major-cities': { type: 'geojson', data: collection([]) },
      names: { type: 'geojson', data: collection([]) },
      provinces: { type: 'geojson', data: collection([]) },
      'province-names': { type: 'geojson', data: collection([]) },
    },
    layers: [
      { id: 'background', type: 'background', paint: { 'background-color': '#9db8cc' } },
      { id: 'relief', type: 'raster', source: 'relief' },
      // Fills are solid and the relief is laid over them.
      { id: 'umbrella-fill', type: 'fill', source: 'borders', filter: ['==', ['get', 'kind'], 'umbrella'], paint: { 'fill-color': ['get', 'color'], 'fill-opacity': 0.33, 'fill-antialias': false } },
      { id: 'polity-fill', type: 'fill', source: 'borders', filter: ['==', ['get', 'kind'], 'country'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      // The band lies just inside the border. Zoomed far out, and for a land too small for it on the screen, a thin dashed border replaces it.
      { id: 'dependent-band', type: 'line', source: 'bands',
        filter: ['all', ['>=', ['get', 'area'], ['step', ['zoom'], 1e9, 3, 15000, 4, 5200, 5, 1900, 6, 700, 7, 200, 8, 70]]],
        layout: { 'line-join': 'round' }, paint: { 'line-color': ['get', 'band'], 'line-dasharray': [2.5, 1.2],
          'line-width': ['interpolate', ['linear'], ['zoom'], 1, 2.1, 4, 4.2, 8, 7.8], 'line-offset': ['interpolate', ['linear'], ['zoom'], 1, 1.4, 4, 2.8, 8, 5.2] } },
      // Below the borders of the countries, which are thicker and black.
      { id: 'province-line', type: 'line', source: 'provinces', minzoom: 2.5, layout: { 'line-join': 'round', visibility: 'none' },
        paint: { 'line-color': '#2b2320', 'line-opacity': ['interpolate', ['linear'], ['zoom'], 2.5, 0.45, 5, 0.75], 'line-width': ['interpolate', ['linear'], ['zoom'], 2.5, 0.5, 5, 1, 8, 1.7] } },
      { id: 'polity-line', type: 'line', source: 'borders', filter: ['==', ['get', 'kind'], 'country'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 4, 1.4, 8, 2.6] } },
      { id: 'merged-line', type: 'line', source: 'merged', layout: { 'line-join': 'round' }, paint: { 'line-color': ['get', 'color'], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 1.6, 4, 3, 8, 5] } },
      { id: 'dependent-line', type: 'line', source: 'bands',
        filter: ['all', ['<', ['get', 'area'], ['step', ['zoom'], 1e9, 3, 15000, 4, 5200, 5, 1900, 6, 700, 7, 200, 8, 70]]],
        layout: { 'line-join': 'round' }, paint: { 'line-color': ['get', 'band'], 'line-dasharray': [2.5, 1.2], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 1.2, 4, 1.8, 8, 2.8] } },
      { id: 'umbrella-line', type: 'line', source: 'borders', filter: ['all', ['==', ['get', 'kind'], 'umbrella'], ['get', 'outline']], layout: { 'line-join': 'round' }, paint: { 'line-color': '#6b0014', 'line-dasharray': [3, 2], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.9, 4, 2, 8, 3.2] } },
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
      // A name shows once its province is large enough on the screen. The names of countries come first.
      { id: 'province-names', type: 'symbol', source: 'province-names', minzoom: 3,
        filter: ['>=', ['get', 'area'], ['step', ['zoom'], 90000, 4, 25000, 5, 7000, 6, 2000, 7, 500, 8, 0]],
        layout: { visibility: 'none', 'text-field': ['get', 'name'], 'text-font': ['Segoe UI Italic'], 'text-max-width': 7, 'text-padding': 3, 'text-variable-anchor': ['center', 'top', 'bottom', 'left', 'right'], 'text-radial-offset': 0.8,
          'symbol-sort-key': ['-', 0, ['get', 'area']], 'text-size': ['interpolate', ['linear'], ['zoom'], 3, 10.5, 8, 14] },
        paint: { 'text-color': '#3b2f28', 'text-halo-color': 'rgba(255,250,240,0.8)', 'text-halo-width': 1.4 } },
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
// The buttons work before this, so whatever changes the map waits for it.
const styleReady = new Promise(resolve => map.isStyleLoaded() ? resolve() : map.once('style.load', resolve));
// MapLibre opens its box of credits at the start, which covers part of the map. The info button still opens it.
const creditsBox = document.querySelector('.maplibregl-ctrl-attrib');
creditsBox.classList.remove('maplibregl-compact-show');
creditsBox.open = false;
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

/**
 * The numbers of states change with every import. If the files were replaced after this page loaded the index, a shape would get
 * the name and color of another state, so the page reloads. It waits, because the import may still be writing, and gives up after 5 times in a row.
 */
let reloading = false; // one reload per page, however many chunks are from another import
function sameImport(chunk, of = index) {
  if (chunk.import === of.import) return chunk;
  if (reloading) return new Promise(() => {});
  const last = JSON.parse(sessionStorage.getItem('reloads') ?? '{"at":0,"count":0}');
  const count = Date.now() - last.at < 60_000 ? last.count + 1 : 1;
  if (count > 5) throw new Error('The map data was replaced');
  reloading = true;
  sessionStorage.setItem('reloads', JSON.stringify({ at: Date.now(), count }));
  setTimeout(() => location.reload(), 3000);
  return new Promise(() => {}); // never shows the mixed-up shapes
}

// A phone closes a page that uses too much memory. As ordinary lists, the points of a few centuries take hundreds of megabytes,
// so a shape is kept as whole thousandths of a degree (the files have three decimals) and turned back only to draw it.
const pack = ({ type, coordinates }) => {
  const numbers = [];
  const measure = part => typeof part[0][0] === 'number' ? (part.forEach(([x, y]) => numbers.push(Math.round(x * 1000), Math.round(y * 1000))), part.length) : part.map(measure);
  const lengths = measure(coordinates);
  return { type, lengths, numbers: Int32Array.from(numbers) };
};
const unpack = ({ type, lengths, numbers }) => {
  let at = 0;
  const build = part => typeof part === 'number' ? Array.from({ length: part }, () => [numbers[at++] / 1000, numbers[at++] / 1000]) : part.map(build);
  return { type, coordinates: build(lengths) };
};

/** Lets only a few files be read at once, because each takes much memory for a moment. */
let reading = 0;
const readers = [];
async function inTurn(work) {
  if (reading < 4) reading++;
  else await new Promise(resolve => readers.push(resolve)); // takes over the place of the one that ends
  try { return await work(); }
  finally { if (readers.length) readers.shift()(); else reading--; }
}

const chunks = new Map(); // the one used longest ago comes first
const maxChunks = 69; // one year and the years that playing loads ahead, forward and backward, need at most 64
const loadChunk = id => {
  const request = chunks.get(id) ?? inTurn(async () => {
    const { import: made, ...shapes } = await sameImport(await getJson(`data/borders/${id}.json`));
    return new Map(Object.entries(shapes).map(([key, shape]) => [key, pack(shape)]));
  });
  if (!chunks.has(id)) request.catch(() => chunks.delete(id)); // allow a retry after a failed download
  chunks.delete(id);
  chunks.set(id, request);
  if (chunks.size > maxChunks) chunks.delete(chunks.keys().next().value);
  return request;
};
const isOn = group => document.querySelector(`[data-group="${group}"]`).checked;
const activeIn = year => index.borders.filter(b => b.from <= year && year <= b.to);
const statusOf = b => index.dependencies[b.dependency]; // undefined for an independent state
const looksLikeOverlord = b => !!statusOf(b) && !['tributary', 'fief', 'imperial state'].includes(statusOf(b).class);
/** After 1648 a member of the Holy Roman Empire has its own color and no band. The outline shows that it belongs to the Empire. */
const hasBand = b => !!statusOf(b) && statusOf(b).class !== 'imperial state';
/** A tributary or a fief keeps its own color. Any other land under an overlord has the overlord's, and its own color goes into the band. */
const colorOf = b => looksLikeOverlord(b) ? statusOf(b).color : b.color;
const bandOf = b => looksLikeOverlord(b) ? b.color : statusOf(b).color;

/** Loads the shapes of the borders, and returns a function that gives them. */
async function shapesOf(active) {
  const ids = [...new Set(active.map(b => b.chunk))];
  const loaded = new Map(await Promise.all(ids.map(async id => [id, await loadChunk(id)])));
  // A land under an overlord has more than one shape: see Dependencies.cs.
  return (b, part) => {
    const shape = loaded.get(b.chunk).get(part === undefined ? `${b.id}` : `${b.id}-${part}`);
    return shape && unpack(shape);
  };
}

let year = parseYear(hash.get('year') ?? '') ?? 1500;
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
  await styleReady;
  if (mine !== request) return false;

  if (popup?.year !== year && popup?.hasCity) popup.remove(); // it gave the population of another year
  const active = activeIn(year);
  showCities();
  showLakes();
  const provincesShown = showProvinces().catch(error => console.error(error)); // the borders do not wait for it
  const key = active.map(b => b.id).join() + (isOn('dependents') ? ' told apart' : '');
  if (key === shown) { if (shownProvinces) await provincesShown; return mine === request; }
  const shapeOf = await shapesOf(active);
  if (mine !== request) return false;
  shown = key;
  popup?.remove(); // it described borders that are no longer shown
  map.getSource('borders').setData(collection(active.map(b => ({
    type: 'Feature', geometry: shapeOf(b), properties: { id: b.id, color: colorOf(b), kind: b.kind, area: b.area, outline: b.outline },
  }))));
  const under = active.filter(hasBand), apart = isOn('dependents');
  map.getSource('bands').setData(collection(!apart ? [] : under.map(b => ({
    type: 'Feature', geometry: shapeOf(b, 'shore'), properties: { band: bandOf(b), area: b.area },
  }))));
  map.getSource('merged').setData(collection(apart ? [] : under.filter(looksLikeOverlord).flatMap(b => active.map(other => shapeOf(b, other.id)).filter(Boolean)
    .map(geometry => ({ type: 'Feature', geometry, properties: { color: colorOf(b) } })))));

  // One label per state: skip umbrellas named like a member.
  const members = new Set(active.filter(b => b.kind !== 'umbrella').map(b => b.name));
  // "Personal union of A with B" is a note for the popup. On the map A and B have their own names.
  const isNote = b => b.kind === 'umbrella' && /^(Personal union of|Alliance between) | subject to /.test(b.name);
  const labeled = active.filter(b => !isNote(b) && (apart || !looksLikeOverlord(b))).filter(b => b.kind !== 'umbrella' || !members.has(b.name));
  map.getSource('names').setData(collection(labeled.map(b => ({
    type: 'Feature', geometry: { type: 'Point', coordinates: b.label },
    properties: { name: b.name, area: b.area },
  }))));
  if (shownProvinces) await provincesShown; // so they keep up while playing, but their first download holds up nothing
  return mine === request;
}

// ---- Provinces for a year ----

let provinces = null, provinceById = new Map(); // a promise, made when the layer is turned on for the first time
const provinceChunks = new Map();
const loadProvinces = () => {
  provinces ??= getJson('data/provinces/index.json').then(p => {
    provinceById = new Map(p.provinces.map(x => [x.id, x]));
    addCredits(p.credits);
    return p;
  });
  provinces.catch(() => provinces = null); // allow a retry after a failed download
  return provinces;
};
const provinceChunk = (id, of) => {
  if (!provinceChunks.has(id)) {
    const chunk = getJson(`data/provinces/${id}.json`).then(c => sameImport(c, of));
    provinceChunks.set(id, chunk);
    chunk.catch(() => provinceChunks.delete(id));
  }
  return provinceChunks.get(id);
};
let shownProvinces = '';
let provincesMayLoad = false; // the start turns this on once the map is drawn
async function showProvinces() {
  if (!isOn('provinces') || !provincesMayLoad) return;
  const list = await loadProvinces(), wanted = year;
  const active = list.provinces.filter(p => p.from <= wanted && wanted <= p.to);
  const key = active.map(p => p.id).join();
  if (key === shownProvinces) return;
  const ids = [...new Set(active.map(p => p.chunk))];
  const loaded = new Map(await Promise.all(ids.map(async id => [id, await provinceChunk(id, list)])));
  if (wanted !== year) return; // a newer year is on its way
  shownProvinces = key;
  map.getSource('provinces').setData(collection(active.map(p => ({ type: 'Feature', geometry: loaded.get(p.chunk)[p.id], properties: {} }))));
  map.getSource('province-names').setData(collection(active.map(p => ({
    type: 'Feature', geometry: { type: 'Point', coordinates: p.label }, properties: { id: p.id, name: p.name, area: p.area },
  }))));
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
    for (const b of activeIn(addYears(target, 50 * direction))) loadChunk(b.chunk).catch(() => {});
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
  polities: ['polity-fill', 'dependent-band', 'polity-line', 'merged-line', 'dependent-line'],
  provinces: ['province-line', 'province-names'],
  dependents: [], // handled when the year is drawn, because colors and labels depend on it
  names: ['names'], cities: ['cities', 'major-cities', 'top-cities'], umbrellas: ['umbrella-fill', 'umbrella-line'],
  rivers: [...pair('rivers'), 'river-names'], modernBorders: pair('modern-borders'), modernCities: ['modern-cities'],
};
const setGroup = (name, on) => {
  for (const id of groups[name]) map.setLayoutProperty(id, 'visibility', on ? 'visible' : 'none');
  if ((name === 'dependents' || name === 'provinces' && on) && request) showYear(year); // not before the first year is asked for
};
const setOpacity = value => {
  map.setPaintProperty('relief-over', 'raster-opacity', 1 - value);
  // The same mix as the sea gets: its own color with the relief picture's shallow water over it.
  const color = [[157, 115], [184, 172], [204, 212]].map(([sea, relief]) => Math.round(sea * value + relief * (1 - value)));
  for (const id of pair('lakes')) map.setPaintProperty(id, 'fill-color', `rgb(${color})`);
};
for (const box of document.querySelectorAll('[data-group]')) box.onchange = () => styleReady.then(() => setGroup(box.dataset.group, box.checked));
$('opacity').oninput = () => styleReady.then(() => setOpacity($('opacity').value / 100));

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
  parts.push(element('p', `These borders: ${formatYear(b.from)} to ${b.to === index.lastYear ? 'today' : formatYear(b.to)}`));
  const status = statusOf(b);
  if (status) {
    const kind = status.class[0].toUpperCase() + status.class.slice(1), start = status.overlord.replace(/^(?=(Holy Roman|Ottoman|British|Russian|Austrian|Roman|German) Empire|Roman Republic|Kingdom of|Angevin Empire|Muhammad|Khedivate|French (Third|Fourth|Fifth|First|Directory|Consulate)|First French|Second Spanish|Empire of|Commonwealth of|Second French|First Spanish|(Dutch|Batavian|Portuguese) Republic|Republic of|Netherlands|United States|Iberian Union|Estado Novo|Bourbon)/, 'the ');
    parts.push(element('p', `${status.class === 'occupied' ? 'Occupied by' : `${kind} of`} ${start}, ${formatYear(status.from)} to ${formatYear(status.to)}`), element('p', `${status.note}. `, { className: 'upstream' }));
    parts.at(-1).append(link(status.citation, status.url));
  }
  if (b.to > index.sourceLastYear && year > index.sourceLastYear)
    parts.push(element('p', `The source ends in ${index.sourceLastYear}. Later years assume no change.`, { className: 'upstream' }));
  parts.push(element('p', `${b.area.toLocaleString('en-US')} km²`));
  if (b.wikipedia) parts.push(link('Wikipedia', `https://en.wikipedia.org/wiki/${encodeURIComponent(b.wikipedia.replaceAll(' ', '_'))}`), element('p', ''));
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
  for (const s of (b.detailed ?? []).map(i => index.detailed[i]))
    parts.push(element('p', 'Shape partly from OpenHistoricalMap: ', { className: 'upstream' })), parts.at(-1).append(link(s.name, `https://www.openhistoricalmap.org/${s.record}`), ` (${s.license})`);
  if (b.drawn === 'hand') parts.push(element('p', 'Shape partly drawn by hand, so it is rough.', { className: 'upstream' }));
  else if (b.drawn) {
    parts.push(element('p', 'Shape partly drawn after ', { className: 'upstream' }));
    parts.at(-1).append(link(sourceById.get(b.drawn).title, sourceById.get(b.drawn).url));
  }
  if (b.provinces) parts.push(element('p', 'Shape partly from the provinces of today, after Natural Earth.', { className: 'upstream' }));
  return [...parts, sourceLine(b)];
};

const describeProvince = p => {
  const parts = [element('h3', p.name), element('p', `Province or state: ${p.country}`), element('p', `${formatYear(p.from)} to ${p.to === index.lastYear ? 'today' : formatYear(p.to)}`)];
  if (p.note) parts.push(element('p', `${p.note}.`, { className: 'upstream' }));
  if (p.wikipedia) parts.push(link('Wikipedia', `https://en.wikipedia.org/wiki/${encodeURIComponent(p.wikipedia.replaceAll(' ', '_'))}`), element('p', ''));
  if (p.url) parts.push(link(p.citation, p.url), element('p', ''));
  return [...parts, sourceLine({ ...p, sourceVersion: sourceById.get(p.source).version })];
};

map.on('click', e => {
  const hits = ids => {
    const layers = ids.filter(id => map.getLayoutProperty(id, 'visibility') !== 'none');
    return layers.length ? map.queryRenderedFeatures(e.point, { layers }).map(f => f.properties) : [];
  };
  const borders = ids => [...new Set(hits(ids).map(p => p.id))].map(id => borderById.get(id));
  const major = hits(['top-cities', 'major-cities'])[0], city = major ?? hits(['cities'])[0];
  let found = borders(['polity-fill', 'umbrella-fill']);
  const states = new Set(found.filter(b => b.kind !== 'umbrella').map(b => b.name));
  found = found.filter(b => b.kind !== 'umbrella' || !states.has(b.name)); // Netherlands, and the empire Netherlands
  const province = city ? undefined : provinceById.get(hits(['province-names'])[0]?.id);
  if (!city && !found.length && !province) return;
  const content = document.createElement('div');
  content.append(...(major ? describePlace(placeById.get(major.id)) : city ? describeCity(city) : province ? describeProvince(province) : []), ...found.flatMap(describeBorder));
  popup?.remove();
  popup = new maplibregl.Popup({ maxWidth: '300px' }).setLngLat(e.lngLat).setDOMContent(content).addTo(map);
  Object.assign(popup, { year, hasCity: !!city });
});

let ohmCredits;
const credited = new Set();
/** Names more mappers in the window of sources, each of them once. */
function addCredits(names) {
  for (const name of names) if (!credited.has(name)) { credited.add(name); ohmCredits.append(element('li', name)); }
}
for (const s of sources) {
  const item = element('li', `${s.attribution}. `);
  item.append(link('Source', s.url), ' · ', link(`License (${s.license})`, s.licenseUrl));
  if (s.id === 'openhistoricalmap') {
    item.append(element('p', 'Some of its border lines and cities are CC BY 4.0 (border lines simplified here), credited to:'));
    const list = document.createElement('ul');
    item.append(list);
    ohmCredits = list;
  }
  $('sources').append(item);
}
addCredits([...index.detailedCredits, ...cityCredits]);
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

const kinds = { country: 'State', umbrella: 'Empire or league', city: 'City', modern: 'Modern city' };

/** All states by name, and all cities by place. The smaller cities are downloaded here, on the first search. */
async function searchEntries() {
  const states = new Map();
  for (const b of index.borders) {
    if (!states.has(b.name)) states.set(b.name, { kind: b.kind, name: b.name, names: [b.name, ...everydayNames(b.name)], borders: [], area: 0 });
    const state = states.get(b.name);
    if (b.kind !== 'umbrella') state.kind = b.kind;
    state.borders.push(b);
    state.area = Math.max(state.area, b.area);
    // "Georgia (country)" is searched without the note.
    if (b.kind !== 'umbrella' && b.wikipedia) state.names.push(b.wikipedia.replace(/ \(.*\)$/, ''));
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
    const target = entry.borders.some(b => b.from <= start && start <= b.to) ? start : entry.borders[0].from;
    const now = entry.borders.filter(b => b.from <= target && target <= b.to);
    const shapeOf = await shapesOf(now);
    if (mine !== findToken || year !== start) return; // the visitor has moved on
    const found = now.map(b => ({ b, shape: shapeOf(b) }));
    turnOn(found.some(f => f.b.kind !== 'umbrella') ? 'polities' : 'umbrellas');
    const points = found.flatMap(({ shape }) => (shape.type === 'Polygon' ? [shape.coordinates] : shape.coordinates).flatMap(polygon => polygon[0]));
    const { clientWidth: width, clientHeight: height } = map.getContainer();
    const side = innerWidth > 700 && $('layers').open ? $('layers').offsetWidth + 24 : 24;
    const largest = found.reduce((a, f) => f.b.area > a.b.area ? f : a);
    const view = viewOf(points, { width: Math.max(width / 2, width - 2 * side), height: Math.max(height / 3, height - 2 * ($('controls').offsetHeight + 50)), screenHeight: height, fallback: largest.b.label, maxZoom: 9 });
    map.flyTo({ ...view, bearing: 0, pitch: 0 });
    await showYear(target);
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

await styleReady;
map.addImage('city', drawIcon(0), { pixelRatio: 2 });
map.addImage('capital', drawIcon(5), { pixelRatio: 2 });
for (const box of document.querySelectorAll('[data-group]')) setGroup(box.dataset.group, box.checked);
setOpacity($('opacity').value / 100);
await showYear(year); // or the year of a button that was pressed in the meantime
// The provinces are a large download, so they come after the map. The time limit is for slow connections and for a map that is already playing.
Promise.race([new Promise(resolve => map.once('idle', resolve)), new Promise(resolve => setTimeout(resolve, 5000))]).then(() => {
  provincesMayLoad = true;
  return showProvinces();
}).catch(error => console.error(error));

/** For the later video export: draws one exact year and camera, and resolves when the frame is complete. */
window.atlas = {
  map, index, showYear: jump, play, stop,
  async renderFrame(frameYear, camera) {
    stop();
    if (camera) map.jumpTo(camera);
    const idle = new Promise(resolve => map.once('idle', resolve));
    provincesMayLoad = true;
    await showYear(frameYear);
    await showProvinces();
    map.triggerRepaint();
    await idle;
  },
};
