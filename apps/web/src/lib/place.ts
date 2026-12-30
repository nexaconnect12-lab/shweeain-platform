import type { Dictionary } from '@/i18n/dictionary';
import { areaLabel, stationLabel } from './choices';
import type { Lang } from './languages';
import type { RawParams, WebSearch } from './search-params';
import type { Area, Station } from './types';

// The one search bar: "MRT station, area or postal code". What is typed becomes the search URL's own parameters
// (station, area, postal), or search words when it is none of these.

const plain = (text: string) => text.normalize('NFC').trim().replace(/\s+/g, ' ').toLowerCase();

export interface Place {
  station: string[];
  area: string[];
  postal?: string;
  q?: string;
}

const LANGS = ['my', 'en'] as const;

/** `dictionaries`: both languages, because a shared link or a memory can be in the other one. */
export function resolvePlace(text: string, stations: readonly Station[], areas: readonly Area[], dictionaries: Record<Lang, Dictionary>): Place {
  const typed = plain(text);
  const none: Place = { station: [], area: [] };
  if (typed === '') return none;
  const digits = typed.replaceAll(' ', '');
  if (/^\d{6}$/.test(digits)) return { ...none, postal: digits };

  const find = (station: (s: Station) => (string | null | undefined)[], area: (a: Area) => (string | null | undefined)[], wanted: string): Place | null => {
    const fits = (names: (string | null | undefined)[]) => names.some((n) => n && plain(n) === wanted);
    const found = {
      station: stations.filter((s) => fits(station(s))).map((s) => String(s.stationId)),
      area: areas.filter((a) => fits(area(a))).map((a) => String(a.areaId)),
    };
    return found.station.length + found.area.length > 0 ? found : null;
  };

  const withoutKind = typed.replace(/ (mrt|lrt)( station)?$/, '');
  return (
    // One of the suggestions, or a station code such as NE12.
    find(
      (s) => [...LANGS.map((l) => stationLabel(s, l)), ...s.lines.map((l) => l.stationCode)],
      (a) => LANGS.map((l) => areaLabel(a, l, dictionaries[l])),
      typed,
    ) ??
    // Only the name: a station and a town of the same name are both meant.
    find((s) => [s.name.en, s.name.my], (a) => [a.name.en, a.name.my], typed) ??
    (withoutKind === typed ? null : find((s) => [s.name.en, s.name.my], () => [], withoutKind)) ?? { ...none, q: text }
  );
}

/** The parameters of the search with the typed place in place of `place`. */
export function withPlace(params: RawParams, place: Place): RawParams {
  const list = (key: string) => [params[key] ?? []].flat();
  const rest = { ...params };
  delete rest.place;
  delete rest.cursor;
  return {
    ...rest,
    station: [...list('station'), ...place.station],
    area: [...list('area'), ...place.area],
    ...(place.postal && { postal: place.postal }),
    ...(place.q && { q: place.q }),
  };
}

export interface ChosenPlace {
  label: string;
  /** The search without this place. */
  without: WebSearch;
}

export function chosenPlaces(search: WebSearch, stations: readonly Station[], areas: readonly Area[], lang: Lang, d: Dictionary): ChosenPlace[] {
  const station = (id: number) => stations.find((s) => s.stationId === id);
  const area = (id: number) => areas.find((a) => a.areaId === id);
  return [
    ...search.stations.map((id) => {
      const s = station(id);
      return { label: s ? stationLabel(s, lang) : `#${id}`, without: { ...search, stations: search.stations.filter((v) => v !== id) } };
    }),
    ...search.lines.map((code) => ({ label: code, without: { ...search, lines: search.lines.filter((v) => v !== code) } })),
    ...search.areas.map((id) => {
      const a = area(id);
      return { label: a ? areaLabel(a, lang, d) : `#${id}`, without: { ...search, areas: search.areas.filter((v) => v !== id) } };
    }),
    ...(search.postal ? [{ label: search.postal, without: { ...search, postal: null, within: null, sort: search.sort === 'nearest_point' ? ('best_match' as const) : search.sort } }] : []),
  ];
}

/** The place the bar can show and replace: the only one, when typing its label finds it again. */
export function placeInBar(search: WebSearch, places: readonly ChosenPlace[], stations: readonly Station[], areas: readonly Area[]): string | null {
  const known =
    search.postal !== null || stations.some((s) => s.stationId === search.stations[0]) || areas.some((a) => a.areaId === search.areas[0]);
  return places.length === 1 && search.lines.length === 0 && known ? places[0]!.label : null;
}
