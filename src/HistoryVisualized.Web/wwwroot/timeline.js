// Years are negative for BCE and positive for CE. There is no year 0.
export const formatYear = y => y < 0 ? `${-y} BCE` : `${y} CE`;

/** Moves by a number of years, skipping the missing year 0. */
export function addYears(year, delta) {
  const position = (year > 0 ? year - 1 : year) + delta;
  return position >= 0 ? position + 1 : position;
}

/** Understands "1492", "-44", "44 BC", "44 BCE", "AD 800". Returns null if it is not a year. */
export function parseYear(text) {
  const m = /^\s*(?:ad|ce)?\s*(-?\d{1,5})\s*(bce|bc|ce|ad)?\s*$/i.exec(text);
  if (!m) return null;
  const n = Number(m[1]);
  const year = /^b/i.test(m[2] ?? '') ? -Math.abs(n) : n;
  return year === 0 ? null : year;
}

/** Slider scale: recent centuries get more room, because the borders change more often there. */
export function makeScale(first, last) {
  const stops = [[0, first], [0.12, -1000], [0.34, 1], [0.58, 1000], [0.80, 1700], [1, last]];
  const interpolate = (v, from, to) => {
    let i = 1;
    while (i < stops.length - 1 && v > stops[i][from]) i++;
    const a = stops[i - 1], b = stops[i];
    return a[to] + (v - a[from]) / (b[from] - a[from]) * (b[to] - a[to]);
  };
  return {
    toYear: f => Math.min(last, Math.max(first, Math.round(interpolate(f, 0, 1)) || 1)),
    toFraction: y => interpolate(y, 1, 0),
  };
}
