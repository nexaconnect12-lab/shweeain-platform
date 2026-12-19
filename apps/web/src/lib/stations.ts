import type { Station, TransitLine } from './types';

/** "MRT", or "LRT" when every line at the station is a light-rail line. */
export function stationKind(station: Station, lines: readonly TransitLine[]): 'MRT' | 'LRT' {
  const types = station.lines.map((l) => lines.find((t) => t.code === l.lineCode)?.transportType);
  return types.length > 0 && types.every((t) => t === 'lrt') ? 'LRT' : 'MRT';
}

/** Natural order of station codes on one line: NS1, NS2, …, NS10. */
export function compareCodes(a: string, b: string): number {
  return a.localeCompare(b, 'en', { numeric: true });
}

/** Stations grouped by line in the lines' order; each station appears under every line it is on. */
export function stationsByLine(stations: readonly Station[], lines: readonly TransitLine[]): { line: TransitLine | null; stations: Station[] }[] {
  const groups = lines.map((line) => ({
    line,
    stations: stations
      .filter((s) => s.lines.some((l) => l.lineCode === line.code))
      .sort((a, b) =>
        compareCodes(a.lines.find((l) => l.lineCode === line.code)!.stationCode, b.lines.find((l) => l.lineCode === line.code)!.stationCode),
      ),
  }));
  const known = new Set(lines.map((l) => l.code));
  const others = stations.filter((s) => !s.lines.some((l) => known.has(l.lineCode)));
  return [...groups.filter((g) => g.stations.length > 0), ...(others.length > 0 ? [{ line: null, stations: others }] : [])];
}
