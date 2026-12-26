// Finds countries and cities by name, also when the name is spelled slightly wrong. Runs in the browser, like everything else here.

const special = { ł: 'l', ø: 'o', đ: 'd', ð: 'd', þ: 'th', ß: 'ss', æ: 'ae', œ: 'oe', ı: 'i' };

/** "São Tomé" becomes "sao tome", so accents, capitals and punctuation do not matter. */
export const simplify = text => text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
  .replace(/[łøđðþßæœı]/g, c => special[c]).replace(/['’ʻʼ`.]/g, '').replace(/[^\p{L}\p{N}]+/gu, ' ').trim();

// Words that say little about which state is meant. They may be left out of a search, and are not needed for a match.
const minor = new Set(['of', 'the', 'and', 'de', 'kingdom', 'republic', 'empire', 'state', 'duchy', 'county', 'principality', 'sultanate', 'democratic', 'peoples', 'federal']);

// Everyday names for states whose own name says something else. Names from Wikipedia are searched as well, so "Turkey" needs no line here.
const everyday = [
  [/^(West Francia|Kingdom of France|Bourbon Kingdom of France|Vichy France|French (First|Second|Third|Fourth|Fifth) Republic|French (Republic|Republic \(Empire\)|Empire|State|Directory|Consulate))$/, 'France'],
  [/^(Kingdom of Greece|(First|Second|Third) Hellenic Republic|Greek junta)$/, 'Greece'],
  [/^(Tang|Sui|Han|Ming|Qing|Yuan) Dynasty$|^Northern Song$|^Empire of China$/, 'China'],
  [/^(Achaemenid|Sasanian|Parthian) Empire$|^(Safavid|Qajar|Zand|Pahlavi) Dynasty$|^Afsharid Iran$|^Islamic Republic of Iran$/, 'Persia', 'Iran'],
  [/^(Tsardom of Russia|Russian Empire|Russian Republic|Union of Soviet Socialist Republics)$/, 'Russia'],
  [/^Union of Soviet Socialist Republics$/, 'USSR', 'Soviet Union'],
  [/^(Kamakura|Ashikaga|Tokugawa) Shogunate$|^Empire of Japan$/, 'Japan'],
  [/^(Dutch Republic|Netherlands)$/, 'Holland', 'Netherlands'],
  [/^(Éire|Irish Free State)$/, 'Ireland'],
  [/^United Kingdom$/, 'UK', 'Great Britain', 'England'],
  [/^United States of America$/, 'USA', 'US'],
  [/^(German Empire|Weimar Republic|Nazi Germany)$/, 'Germany'],
  [/^Eastern Roman Empire$/, 'Byzantium'],
  [/^Rattanakosin Kingdom$/, 'Siam', 'Thailand'],
  [/^Union of Myanmar$/, 'Burma'],
  [/^Czech Republic$/, 'Czechia'],
  [/^(Early Dynastic Period|(Old|Middle|New) Kingdom|[A-Z][a-z-]+ Dynasty|Khedivate|Kingdom|Republic) of Egypt$/, 'Egypt'],
];
export const everydayNames = name => everyday.filter(([test]) => test.test(name)).flatMap(([, ...names]) => names);

/** Edits (a wrong, missing, extra or swapped letter) that turn a into b, or limit + 1 if there are more. */
export function distance(a, b, limit) {
  if (Math.abs(a.length - b.length) > limit) return limit + 1;
  let before = [], last = Array.from({ length: b.length + 1 }, (_, j) => j);
  for (let i = 1; i <= a.length; i++) {
    const row = [i];
    for (let j = 1; j <= b.length; j++) {
      row[j] = Math.min(last[j] + 1, row[j - 1] + 1, last[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
      if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) row[j] = Math.min(row[j], before[j - 2] + 1);
    }
    if (Math.min(...row) > limit) return limit + 1;
    [before, last] = [last, row];
  }
  return last[b.length];
}

/** How badly a typed word fits a word of a name. 0 is the same word, below 1 the start of the word, from 1 a misspelling. */
function misfit(typed, word) {
  if (typed === word) return 0;
  if (word.startsWith(typed)) return 0.3 + 0.3 * (1 - typed.length / word.length);
  const limit = typed.length < 4 ? 0 : typed.length < 8 ? 1 : 2;
  if (!limit) return Infinity;
  const otherStart = typed[0] === word[0] ? 0 : 0.4; // people rarely get the first letter wrong
  const edits = distance(typed, word, limit);
  if (edits <= limit) return edits + otherStart;
  if (typed.length < 5 || word.length <= typed.length) return Infinity;
  const start = distance(typed, word.slice(0, typed.length), limit); // a misspelled word that is not finished yet
  return start <= limit ? start + 0.5 + otherStart : Infinity;
}

/**
 * Prepares a list for searching. Each entry has 'names' and a 'weight' from 0 (minor) to 1 (major). States also have 'borders' and 'from'.
 * The result finds the best entries for a text. isShown says whether an entry is on the map now; those come first among equals.
 */
export function makeSearch(entries) {
  const words = new Map(); // each different word once, with the names that use it
  const names = [];
  for (const entry of entries) for (const [text, label] of new Map(entry.names.map(n => [simplify(n), n]))) {
    const parts = [...new Set(text.split(' '))].filter(Boolean);
    if (!parts.length) continue;
    const name = { entry, text, label, extra: parts.filter(p => !minor.has(p)).length };
    names.push(name);
    for (const part of parts) words.has(part) ? words.get(part).push(name) : words.set(part, [name]);
  }

  return (text, isShown = () => false, limit = 8) => {
    const query = simplify(text);
    let typed = [...new Set(query.split(' '))].filter(Boolean);
    if (typed.some(t => !minor.has(t))) typed = typed.filter((t, i) => !minor.has(t) || i === typed.length - 1);
    if (!typed.length) return [];

    let found = null; // name -> total misfit, for names that fit every typed word
    for (const [i, t] of typed.entries()) {
      const fits = new Map();
      for (const [word, users] of words) {
        const m = misfit(t, word);
        if (m < Infinity) for (const name of users) if (!(fits.get(name) <= m)) fits.set(name, m);
      }
      // A last word such as "of" may be the start of another word, so it helps but is not required.
      const optional = minor.has(t) && typed.length > 1;
      found = found === null ? fits : new Map([...found].filter(([name]) => optional || fits.has(name)).map(([name, m]) => [name, m + (fits.get(name) ?? 0.2)]));
    }

    const best = new Map();
    for (const [name, m] of found) {
      const missing = Math.max(0, name.extra - typed.filter(t => !minor.has(t)).length);
      const fit = m + 0.12 * missing - (name.text !== query ? 0 : name.entry.borders ? 0.6 : 0.3); // "Monaco" is first the country, then the city
      if (!(best.get(name.entry)?.fit <= fit)) best.set(name.entry, { fit, exact: m < 1, name: name.text, label: name.label });
    }
    let results = [...best].map(([entry, b]) => ({ entry, ...b, score: b.fit - 0.5 * entry.weight }));
    if (results.filter(r => r.exact).length >= 3) results = results.filter(r => r.exact);
    results.sort((a, b) => a.score - b.score);
    // Checking what is shown takes longer, so only the likely ones are checked.
    results = results.slice(0, 60).map(r => ({ ...r, shown: isShown(r.entry) }));
    results = results.map(r => ({ ...r, score: r.score - (r.shown ? 0.35 : 0) })).sort((a, b) => a.score - b.score);
    // A country such as Egypt is several states over time. If none of them is on the map now, the earliest one comes first.
    const same = results.flatMap((r, i) => r.entry.borders && r.name === results[0].name ? [i] : []);
    if (!same.some(i => results[i].shown)) {
      const byAge = same.map(i => results[i]).sort((a, b) => a.entry.from - b.entry.from);
      same.forEach((i, k) => results[i] = byAge[k]);
    }
    return results.slice(0, limit);
  };
}

const toVector = ([lng, lat]) => {
  const x = lng * Math.PI / 180, y = lat * Math.PI / 180;
  return [Math.cos(y) * Math.cos(x), Math.cos(y) * Math.sin(x), Math.sin(y)];
};
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

/**
 * The view of the globe that shows all points as large as possible within a width and height around the middle of the screen.
 * Works across the date line and near the poles. What spans more than one side of the globe is centered on 'fallback'.
 */
export function viewOf(points, { width, height, screenHeight, fallback, maxZoom }) {
  const vectors = points.map(toVector);
  // Middle of the smallest circle around the points: keep moving toward the farthest one, in ever smaller steps.
  let c = vectors[0];
  for (let i = 1; i <= 200; i++) {
    let far = c, least = 2;
    for (const v of vectors) { const d = dot(c, v); if (d < least) [least, far] = [d, v]; }
    c = c.map((x, k) => x + (far[k] - x) / (i + 1));
    const length = Math.hypot(...c) || 1;
    c = c.map(x => x / length);
  }
  const wide = vectors.some(v => dot(c, v) < Math.cos(75 * Math.PI / 180));
  if (wide) c = toVector(fallback);
  const lat = Math.asin(c[2]), lng = Math.atan2(c[1], c[0]);
  const east = [-Math.sin(lng), Math.cos(lng), 0], north = [-Math.sin(lat) * Math.cos(lng), -Math.sin(lat) * Math.sin(lng), Math.cos(lat)];
  const distance = 1.5 * screenHeight; // MapLibre's camera, with its standard field of view
  const radius = zoom => 512 * 2 ** zoom / (2 * Math.PI) / Math.cos(lat);
  const fits = zoom => {
    const r = radius(zoom);
    if (wide) return distance * r / Math.sqrt((distance + r) ** 2 - r * r) <= Math.min(width, height) / 2; // the whole globe
    return vectors.every(v => {
      const up = dot(c, v), scale = distance * r / (distance + r * (1 - up));
      return up > r / (r + distance) && Math.abs(dot(east, v)) * scale <= width / 2 && Math.abs(dot(north, v)) * scale <= height / 2;
    });
  };
  let low = 0.5, high = maxZoom;
  if (fits(high)) low = high;
  for (let i = 0; i < 20 && low < high; i++) { const mid = (low + high) / 2; fits(mid) ? low = mid : high = mid; }
  return { center: [lng * 180 / Math.PI, lat * 180 / Math.PI], zoom: low };
}
