import { type Dictionary, format } from '@/i18n/dictionary';
import { localized } from './format';
import type { Lang } from './languages';
import type { Area, Station } from './types';

// The choices of the two long lists in the search form (all stations, all areas), as ready markup. They are the same for
// every visitor, so each is made once per language and API answer; as React elements they were most of a page's work and
// were sent twice (K-184). Every name goes through `escape`.

const escape = (text: string) => text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
const option = (value: number, text: string) => `<option value="${Number(value)}">${escape(text)}</option>`;

/** Remembers what `make` returns for a list for as long as the list itself is kept (lib/api.ts). */
function perList<T extends object>(make: (list: readonly T[], lang: Lang, d: Dictionary) => string) {
  const made = new WeakMap<readonly T[], Partial<Record<Lang, string>>>();
  return (list: readonly T[], lang: Lang, d: Dictionary): string => {
    let texts = made.get(list);
    if (!texts) {
      made.set(list, (texts = {}));
    }

    return (texts[lang] ??= make(list, lang, d));
  };
}

export function stationLabel(station: Station, lang: Lang): string {
  const name = localized(station.name, lang) ?? `#${station.stationId}`;
  const codes = station.lines.map((l) => l.stationCode).join(' / ');
  return codes ? `${name} (${codes})` : name;
}

const allStations = perList<Station>((stations, lang) =>
  stations
    .map((s) => ({ id: s.stationId, label: stationLabel(s, lang) }))
    .sort((a, b) => a.label.localeCompare(b.label, lang))
    .map((s) => option(s.id, s.label))
    .join(''),
);

/** The towns under their region. */
const allAreas = perList<Area>((areas, lang, d) => {
  const named = areas.map((a) => ({ ...a, label: localized(a.name, lang) ?? `#${a.areaId}` })).sort((a, b) => a.label.localeCompare(b.label, lang));
  return named
    .filter((a) => a.parentId === null)
    .map((region) => {
      const towns = named.filter((a) => a.parentId === region.areaId).map((t) => option(t.areaId, t.label));
      return `<optgroup label="${escape(region.label)}">${option(region.areaId, format(d.formAreaWhole, { region: region.label }))}${towns.join('')}</optgroup>`;
    })
    .join('');
});

function withChosen(options: string, chosen: number | undefined, any: string): string {
  const list = `<option value="">${escape(any)}</option>${options}`;
  return chosen === undefined ? list : list.replace(`<option value="${Number(chosen)}">`, `<option value="${Number(chosen)}" selected>`);
}

/** Markup for the inside of the station list. */
export const stationOptions = (stations: readonly Station[], lang: Lang, d: Dictionary, chosen?: number) =>
  withChosen(allStations(stations, lang, d), chosen, d.formStationAny);

/** Markup for the inside of the area list. A chosen area that the list lacks is kept. */
export function areaOptions(areas: readonly Area[], lang: Lang, d: Dictionary, chosen?: number): string {
  const unknown = chosen !== undefined && !areas.some((a) => a.areaId === chosen) ? option(chosen, `#${chosen}`) : '';
  return withChosen(unknown + allAreas(areas, lang, d), chosen, d.formAny);
}
