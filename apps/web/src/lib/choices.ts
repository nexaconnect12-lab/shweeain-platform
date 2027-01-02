import { type Dictionary, format } from '@/i18n/dictionary';
import { localized } from './format';
import type { Lang } from './languages';
import type { Area, Station } from './types';

// What the search bar suggests (all stations, all areas), as ready markup. It is the same for every visitor, so each list
// is made once per language and API answer; as React elements they were most of a page's work and were sent twice
// (K-184). Every name goes through `escape`.

const escape = (text: string) => text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);

/** Remembers what `make` returns for a list for as long as the list itself is kept (lib/api.ts). */
function perList<T extends object>(label: (item: T, lang: Lang, d: Dictionary) => string) {
  const made = new WeakMap<readonly T[], Partial<Record<Lang, string>>>();
  return (list: readonly T[], lang: Lang, d: Dictionary): string => {
    let texts = made.get(list);
    if (!texts) {
      made.set(list, (texts = {}));
    }

    return (texts[lang] ??= list
      .map((item) => label(item, lang, d))
      .sort((a, b) => a.localeCompare(b, lang))
      .map((text) => `<option value="${escape(text)}"></option>`)
      .join(''));
  };
}

export function stationLabel(station: Station, lang: Lang): string {
  const name = localized(station.name, lang) ?? `#${station.stationId}`;
  const codes = station.lines.map((l) => l.stationCode).join(' / ');
  return codes ? `${name} (${codes})` : name;
}

export function areaLabel(area: Area, lang: Lang, d: Dictionary): string {
  const name = localized(area.name, lang) ?? `#${area.areaId}`;
  return area.parentId === null ? format(d.formAreaWhole, { region: name }) : format(d.formAreaTown, { area: name });
}

const allStations = perList<Station>(stationLabel);
const allAreas = perList<Area>(areaLabel);

/** Markup for the inside of the suggestion list. */
export const placeOptions = (stations: readonly Station[], areas: readonly Area[], lang: Lang, d: Dictionary) =>
  allStations(stations, lang, d) + allAreas(areas, lang, d);
