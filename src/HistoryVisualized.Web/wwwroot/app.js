import * as maplibregl from './lib/maplibre/maplibre-gl.mjs';
import { addYears, formatYear, makeScale, parseYear } from './timeline.js';

const $ = id => document.getElementById(id);
const getJson = async url => {
  const r = await fetch(url);
  if (!r.ok) throw new Error(`${url}: ${r.status}`);
  return r.json();
};
const collection = features => ({ type: 'FeatureCollection', features });

const [index, detail, sources, cityCredits] = await Promise.all(
  ['data/borders/index.json', 'data/ohm/index.json', 'data/sources.json', 'data/ohm/city-credits.json'].map(getJson));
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
      'modern-cities': geo('modern-cities'),
      borders: { type: 'geojson', data: collection([]) },
      detail: { type: 'geojson', data: collection([]) },
      cities: { type: 'geojson', data: 'data/ohm/cities.json' },
      names: { type: 'geojson', data: collection([]) },
    },
    layers: [
      { id: 'background', type: 'background', paint: { 'background-color': '#9db8cc' } },
      { id: 'relief', type: 'raster', source: 'relief' },
      // Fills are solid and the relief is laid over them. That way detailed borders fully cover the rough ones below.
      { id: 'umbrella-fill', type: 'fill', source: 'borders', filter: ['==', ['get', 'kind'], 'umbrella'], paint: { 'fill-color': ['get', 'color'], 'fill-opacity': 0.33, 'fill-antialias': false } },
      { id: 'polity-fill', type: 'fill', source: 'borders', filter: ['==', ['get', 'kind'], 'country'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      { id: 'polity-line', type: 'line', source: 'borders', filter: ['==', ['get', 'kind'], 'country'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 4, 1.4, 8, 2.6] } },
      { id: 'umbrella-line', type: 'line', source: 'borders', filter: ['==', ['get', 'kind'], 'umbrella'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#6b0014', 'line-dasharray': [3, 2], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.9, 4, 2, 8, 3.2] } },
      { id: 'detail-fill', type: 'fill', source: 'detail', filter: ['==', ['get', 'kind'], 'country'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      { id: 'detail-line', type: 'line', source: 'detail', filter: ['==', ['get', 'kind'], 'country'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 4, 1.4, 8, 2.6] } },
      { id: 'territory-fill', type: 'fill', source: 'detail', filter: ['==', ['get', 'kind'], 'territory'], layout: { 'fill-sort-key': ['-', 0, ['get', 'area']] }, paint: { 'fill-color': ['get', 'color'], 'fill-antialias': false } },
      { id: 'territory-line', type: 'line', source: 'detail', filter: ['==', ['get', 'kind'], 'territory'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#000000', 'line-width': ['interpolate', ['linear'], ['zoom'], 3, 0.3, 5, 0.9, 8, 1.8] } },
      { id: 'detail-umbrella-line', type: 'line', source: 'detail', filter: ['==', ['get', 'kind'], 'umbrella'], layout: { 'line-join': 'round' }, paint: { 'line-color': '#6b0014', 'line-dasharray': [3, 2], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.9, 4, 2, 8, 3.2] } },
      { id: 'relief-over', type: 'raster', source: 'relief', paint: { 'raster-opacity': 0.4 } },
      // The border shapes have rough coasts, so the sea is drawn over them to give a true coastline.
      ...byDetail('ocean', 'ocean', { type: 'fill', paint: { 'fill-color': '#9db8cc' } }),
      ...byDetail('lakes', 'lakes', { type: 'fill', paint: { 'fill-color': '#9db8cc' } }),
      ...byDetail('rivers', 'rivers', { type: 'line', filter: ['<=', ['get', 'scalerank'], ['step', ['zoom'], 3, 3, 5, 5, 7, 6, 9, 8, 12]], paint: { 'line-color': '#4f86ad', 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.4, 5, 1, 8, 2] } }),
      ...byDetail('modern-borders', 'modern-borders', { type: 'line', layout: { visibility: 'none' }, paint: { 'line-color': '#ffffff', 'line-dasharray': [2, 1.5], 'line-width': ['interpolate', ['linear'], ['zoom'], 1, 0.7, 8, 2] } }),
      { id: 'modern-cities', type: 'symbol', source: 'modern-cities', filter: ['<=', ['get', 'min_zoom'], ['+', ['zoom'], 1]],
        layout: { visibility: 'none', 'text-field': ['concat', '• ', ['get', 'name']], 'text-font': localFont, 'text-size': 12, 'text-anchor': 'left', 'symbol-sort-key': ['get', 'scalerank'] },
        paint: { 'text-color': '#ffffff', 'text-halo-color': '#222', 'text-halo-width': 1.3 } },
      { id: 'cities', type: 'symbol', source: 'cities', minzoom: 3, filter: ['==', ['get', 'rank'], 0],
        layout: { 'text-field': ['concat', '● ', ['get', 'name']], 'text-font': localFont, 'text-anchor': 'left', 'text-size': ['match', ['get', 'rank'], 1, 12.5, 11], 'symbol-sort-key': ['+', ['*', ['get', 'rank'], 10000], ['get', 'from']] },
        paint: { 'text-color': '#3a0d0d', 'text-halo-color': 'rgba(255,255,255,0.8)', 'text-halo-width': 1.3 } },
      { id: 'names', type: 'symbol', source: 'names',
        layout: { 'text-field': ['get', 'name'], 'text-font': localFont, 'text-max-width': 7, 'text-padding': 3, 'symbol-sort-key': ['-', 0, ['get', 'area']],
          'text-size': ['interpolate', ['linear'], ['zoom'],
            1, ['interpolate', ['linear'], ['get', 'area'], 1e5, 9, 1e7, 16],
            6, ['interpolate', ['linear'], ['get', 'area'], 1e3, 12, 1e6, 24]] },
        paint: { 'text-color': '#15110d', 'text-halo-color': 'rgba(255,250,240,0.85)', 'text-halo-width': 1.6 } },
    ],
  },
});
map.addControl(new maplibregl.NavigationControl(), 'top-right');
map.addControl(new maplibregl.ScaleControl(), 'bottom-right');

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

  let active = activeIn(year);
  map.setFilter('cities', ['all', ['<=', ['get', 'from'], year], ['>=', ['get', 'to'], year], ['any', ['==', ['get', 'rank'], 1], ['>=', ['zoom'], 6]]]);
  const key = active.map(b => b.key).join();
  if (key === shown) return true;
  const ids = [...new Set(active.map(chunkOf))];
  const loaded = new Map(await Promise.all(ids.map(async id => [id, await loadChunk(id)])));
  if (mine !== request) return false;
  shown = key;
  popup?.remove(); // it described borders that are no longer shown
  const shapeOf = b => loaded.get(chunkOf(b))[b.id];
  active = withoutProvinces(active, shapeOf);
  const features = folder => collection(active.filter(b => b.folder === folder).map(b => ({
    type: 'Feature', geometry: shapeOf(b), properties: { key: b.key, color: b.color, kind: b.kind, area: b.area },
  })));
  map.getSource('borders').setData(features('borders'));
  map.getSource('detail').setData(features('ohm'));

  // One label per state: skip rough borders hidden under detailed ones, and umbrellas named like a member.
  const detailed = active.filter(b => b.folder === 'ohm');
  const cover = detailed.filter(b => b.kind !== 'umbrella');
  const members = new Set(active.filter(b => b.kind !== 'umbrella').map(b => b.name));
  const detailedNames = new Set(detailed.map(b => b.name));
  const labeled = active.filter(b => b.folder === 'ohm'
    ? b.kind !== 'umbrella' || !members.has(b.name)
    : !detailedNames.has(b.name) && !(b.kind === 'umbrella' && members.has(b.name)) && !cover.some(d => covers(d, shapeOf(d), b.label)));
  map.getSource('names').setData(collection(labeled.map(b => ({
    type: 'Feature', geometry: { type: 'Point', coordinates: b.label }, properties: { name: b.name, area: b.area },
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
for (const y of [-3400, -2000, -1000, -500, 1, 500, 1000, 1500, 1700, 1800, 1900, 2024]) {
  const tick = document.createElement('span');
  tick.textContent = formatYear(y).replace(' CE', '');
  tick.style.left = `${scale.toFraction(y) * 100}%`;
  $('ticks').append(tick);
}

// ---- Layers panel, details and credits ----

const pair = id => [`${id}-50m`, `${id}-10m`];
const groups = {
  polities: ['polity-fill', 'polity-line', 'detail-fill', 'detail-line', 'territory-fill', 'territory-line', 'relief-over'],
  detail: [], // handled when the year is drawn, because labels and rough borders depend on it
  names: ['names'], cities: ['cities'], umbrellas: ['umbrella-fill', 'umbrella-line', 'detail-umbrella-line'],
  rivers: pair('rivers'), modernBorders: pair('modern-borders'), modernCities: ['modern-cities'],
};
const setGroup = (name, on) => {
  for (const id of groups[name]) map.setLayoutProperty(id, 'visibility', on ? 'visible' : 'none');
  if (name === 'detail' && year !== null) showYear(year);
};
const setOpacity = value => map.setPaintProperty('relief-over', 'raster-opacity', 1 - value);
for (const box of document.querySelectorAll('[data-group]')) box.onchange = () => setGroup(box.dataset.group, box.checked);
$('opacity').oninput = e => setOpacity(e.target.value / 100);

const element = (tag, text, props = {}) => Object.assign(document.createElement(tag), { textContent: text, ...props });
const link = (text, href) => element('a', text, { href, target: '_blank', rel: 'noopener' });

const sourceLine = p => {
  const line = element('small', `Source: ${sourceById.get(p.source).title}, ${p.sourceVersion}, ${p.license}`);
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
const describeBorder = b => {
  const parts = [element('h3', b.name)];
  if (b.localName && b.localName !== b.name) parts.push(element('p', b.localName));
  parts.push(element('p', `These borders: ${formatYear(b.from)} to ${formatYear(b.to)}`));
  // Detailed borders of coastal states include territorial waters, so their area is not the land area.
  if (b.folder === 'borders') parts.push(element('p', `${b.area.toLocaleString('en-US')} km²`));
  if (b.wikipedia) parts.push(link('Wikipedia', `https://en.wikipedia.org/wiki/${encodeURIComponent(b.wikipedia.replaceAll(' ', '_'))}`), element('p', ''));
  else if (/^Q\d+$/.test(b.wikidata)) parts.push(link('Wikidata', `https://www.wikidata.org/wiki/${b.wikidata}`), element('p', ''));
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
  const city = hits(['cities'])[0];
  // The first match is the one on top. Rough borders count only where no detailed one covers them.
  const found = [borders(['territory-fill', 'detail-fill']), borders(['polity-fill', 'umbrella-fill'])].find(list => list.length) ?? [];
  if (!city && !found.length) return;
  const content = document.createElement('div');
  content.append(...(city ? describeCity(city) : []), ...found.flatMap(describeBorder));
  popup?.remove();
  popup = new maplibregl.Popup({ maxWidth: '300px' }).setLngLat(e.lngLat).setDOMContent(content).addTo(map);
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
$('credits').onclick = () => $('about').showModal();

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
