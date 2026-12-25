import { Facts } from '@/components/Facts';
import { type Dictionary, format } from '@/i18n/dictionary';
import type { ApiResult } from '@/lib/api';
import { localized } from '@/lib/format';
import type { Lang } from '@/lib/languages';
import { MAX_AMENITIES } from '@/lib/search-params';
import type { AmenityGroup } from '@/lib/types';

type Props = { lang: Lang; d: Dictionary; groups: ApiResult<AmenityGroup[]> };

/** The amenities of an ad, by group. What is not listed was not stated, which is never shown as "no". */
export function AmenityFacts({ lang, d, groups, ids }: Props & { ids: number[] }) {
  if (ids.length === 0) {
    return <p className="muted">{d.notStated}</p>;
  }

  if (!groups.ok) {
    return <p className="muted">{d.amenitiesLoadFailed}</p>;
  }

  const rows = groups.data
    .map((g): [string, string] => [
      localized(g.name, lang) ?? '',
      g.amenities
        .filter((a) => ids.includes(a.id))
        .map((a) => localized(a.name, lang) ?? `#${a.id}`)
        .join(', '),
    ])
    .filter(([, names]) => names !== '');
  return (
    <>
      <Facts notStated={d.notStated} rows={rows} />
      <p className="muted">{d.amenitiesDetailNote}</p>
    </>
  );
}

/**
 * The amenity filter: a room must state every ticked one. One that is no longer offered appears only while it is ticked,
 * so it can be removed. When the list cannot be loaded, the chosen ones survive a new search.
 */
export function AmenityFilter({ lang, d, groups, selected }: Props & { selected: number[] }) {
  if (!groups.ok) {
    return (
      <>
        {selected.map((id) => (
          <input key={id} type="hidden" name="amenity" value={id} />
        ))}
        <p className="muted">{d.amenitiesLoadFailed}</p>
      </>
    );
  }

  const offered = groups.data
    .map((g) => ({ ...g, amenities: g.amenities.filter((a) => a.active || selected.includes(a.id)) }))
    .filter((g) => g.amenities.length > 0);
  if (offered.length === 0) {
    return null;
  }

  return (
    <details className="amenities" open={selected.length > 0 ? true : undefined}>
      <summary>{d.wizardStepAmenities}</summary>
      <p className="muted">{d.amenitiesFilterHelp}</p>
      {selected.length >= MAX_AMENITIES && <p>{format(d.amenitiesMax, { count: MAX_AMENITIES })}</p>}
      {offered.map((g) => (
        <fieldset key={g.key} className="choices">
          <legend>{localized(g.name, lang)}</legend>
          {g.amenities.map((a) => {
            const name = localized(a.name, lang) ?? `#${a.id}`;
            return (
              <label key={a.id}>
                <input type="checkbox" name="amenity" value={a.id} defaultChecked={selected.includes(a.id)} />
                {a.active ? name : format(d.amenityRetired, { name })}
              </label>
            );
          })}
        </fieldset>
      ))}
    </details>
  );
}
