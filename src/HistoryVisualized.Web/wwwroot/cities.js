// Works out which cities matter most in a year. Each place has dated city records, population figures and capital roles.

const censuses = ['us-census', 'canada-census'];
const recent = 1990;
const active = (list, year) => list.filter(x => x.from <= year && year <= x.to);

/**
 * Population in a year. Fills in between two figures up to 100 years apart, and holds a single figure for 25 years, or for
 * less than ten before a first one: a town missing from the census before was still small.
 * A last figure from 1990 or later holds until today, because Buringh's list ends in 2000. A figure of 0 means that the town was no longer separate.
 */
export function estimate(figures, year) {
  const after = figures.findIndex(f => f[0] >= year);
  const b = after < 0 ? undefined : figures[after], a = after < 0 ? figures.at(-1) : figures[after - 1];
  if (hasEnded(figures, year)) return null;
  if (b?.[1] === 0) return a ? { people: a[1], estimated: true, years: [a[0]], source: a[3], citation: a[4] } : null;
  if (b?.[0] === year) return { people: b[1], estimated: !!b[2], years: [b[0]], source: b[3], citation: b[4] };
  if (a && b && b[0] - a[0] <= 100) {
    const t = (year - a[0]) / (b[0] - a[0]); // cities grow by a rate, not by a fixed number
    return { people: Math.round(a[1] * (b[1] / a[1]) ** t), estimated: true, years: [a[0], b[0]], source: a[3], citation: a[4] };
  }
  const near = !b && a?.[0] >= recent ? a : [a, b].filter(f => f && Math.abs(f[0] - year) <= (f === b && !a && censuses.includes(f[3]) ? 9 : 25)).sort((x, y) => Math.abs(x[0] - year) - Math.abs(y[0] - year))[0];
  return near ? { people: near[1], estimated: true, years: [near[0]], source: near[3], citation: near[4] } : null;
}

/** True once a town has joined another, like Brooklyn and New York. */
const hasEnded = (figures, year) => figures.length > 0 && figures.at(-1)[1] === 0 && figures.at(-1)[0] <= year;

export function populationAt(place, year) {
  const city = active(place.cities, year).sort((a, b) => a.rank - b.rank || b.from - a.from)[0];
  const capitals = active(place.capitals, year).sort((a, b) => a.tier - b.tier || b.dated - a.dated);
  return { city, population: estimate(place.figures, year), capitals: capitals.filter((c, i) => capitals.findIndex(d => d.state === c.state) === i) };
}

const zoomSteps = [[30, 2], [100, 3], [300, 4], [900, 5], [2500, 6]];

/** Large cities show by this zoom even when many others are larger. What counts as large has grown with time. */
const largeZoom = (people, year) => people >= 1e6 ? 4 : people >= (year < 1900 ? 2e4 : 1e5) ? 5 : people >= 5e4 ? 6 : 7;
const capitalZoom = [7, 1, 3, 4]; // by tier

/** The dot sizes on the map, for the legend too. */
export const sizeLimits = [10000, 50000, 200000, 1000000];

/** Cities to draw in a year, most important first: capitals of large states, then by population. */
export function citiesFor(places, year) {
  const list = [];
  for (const place of places) {
    const { city, population, capitals } = populationAt(place, year);
    const tier = capitals[0]?.tier ?? 0; // 1 is the largest kind of state, 0 is not a capital
    // Without a dated city record, only a figure from a list or Wikidata says that the town existed.
    if (!city && !tier && !(population && place.source !== 'openhistoricalmap')) continue;
    if (!tier && hasEnded(place.figures, year)) continue;
    // Outside the areas and times that the lists cover, a missing figure does not mean that a city was small.
    const unknownCity = !population && city?.rank === 1 && !(year >= place.covered);
    const people = population?.people ?? (tier ? [0, 60000, 25000, 5000][tier] : unknownCity ? 4000 : 800);
    list.push({
      id: place.id, name: city?.name ?? place.name, label: city ? city.label : place.label, at: place.at, capital: tier > 0, tier, unknownCity, people,
      score: people * [1, 8, 3, 1.5][tier] + (tier === 1 ? 1e9 : 0),
      size: sizeLimits.filter(limit => people >= limit).length,
    });
  }
  list.sort((a, b) => b.score - a.score || a.id - b.id);
  let rank = 0; // capitals of the largest states always show, so they do not use up a rank
  return list.map((c, i) => {
    if (c.tier !== 1) rank++;
    const byRank = zoomSteps.find(([limit]) => rank <= limit)?.[1] ?? 7;
    return { ...c, order: i, top: c.tier === 1 || c.tier === 2 || rank <= 30, minZoom: Math.min(byRank, capitalZoom[c.tier], largeZoom(c.people, year), c.unknownCity ? 3 : 7) };
  });
}
