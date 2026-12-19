import type { Station } from './types';

/** `Bishan` → `bishan`, `Harbourfront` → `harbourfront`, `Dhoby Ghaut` → `dhoby-ghaut`. */
export function slugify(name: string): string {
  return name
    .normalize('NFKD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/&/g, ' and ')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '');
}

/**
 * A URL slug for every station, from its English name. Names shared by several stations get the first station code
 * (`-ns1`), and the station ID if that is not enough, so every slug is unique and the same whatever the input order.
 */
export function stationSlugs(stations: readonly Station[]): Map<string, Station> {
  const base = new Map<number, string>();
  const groups = new Map<string, Station[]>();
  for (const station of stations) {
    const slug = slugify(station.name.en ?? '') || `station-${station.stationId}`;
    base.set(station.stationId, slug);
    groups.set(slug, [...(groups.get(slug) ?? []), station]);
  }

  const result = new Map<string, Station>();
  const sorted = [...stations].sort((a, b) => a.stationId - b.stationId);
  for (const station of sorted) {
    const slug = base.get(station.stationId)!;
    if ((groups.get(slug)?.length ?? 0) === 1) {
      result.set(slug, station);
    }
  }

  for (const station of sorted) {
    const slug = base.get(station.stationId)!;
    if ((groups.get(slug)?.length ?? 0) === 1) {
      continue;
    }

    const code = station.lines[0]?.stationCode;
    let candidate = code ? `${slug}-${slugify(code)}` : `${slug}-${station.stationId}`;
    for (let n = 0; result.has(candidate); n++) {
      candidate = n === 0 ? `${slug}-${station.stationId}` : `${slug}-${station.stationId}-${n}`;
    }

    result.set(candidate, station);
  }

  return result;
}

export function slugFor(slugs: Map<string, Station>, stationId: number): string | undefined {
  for (const [slug, station] of slugs) {
    if (station.stationId === stationId) {
      return slug;
    }
  }

  return undefined;
}
