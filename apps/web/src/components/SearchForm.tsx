import { AmenityFilter } from '@/components/Amenities';
import type { Dictionary } from '@/i18n/dictionary';
import type { ApiResult } from '@/lib/api';
import { DISTANCES } from '@/lib/config';
import { localized } from '@/lib/format';
import * as L from '@/lib/labels';
import type { Lang } from '@/lib/languages';
import { ARRANGEMENTS, DEFAULT_DISTANCE, PRICE_BASES, PROPERTY_TYPES, SORTS, type WebSearch } from '@/lib/search-params';
import type { AmenityGroup, Station } from '@/lib/types';

export function stationLabel(station: Station, lang: Lang): string {
  const name = localized(station.name, lang) ?? `#${station.stationId}`;
  const codes = station.lines.map((l) => l.stationCode).join(' / ');
  return codes ? `${name} (${codes})` : name;
}

/**
 * The search form: a plain GET form to /{lang}/search, so it works without JavaScript and every search has a URL.
 * Extra stations and lines from the URL are kept as hidden fields.
 */
export function SearchForm({ lang, d, stations, search, amenities }: { lang: Lang; d: Dictionary; stations: Station[]; search?: WebSearch; amenities?: ApiResult<AmenityGroup[]> }) {
  const sorted = [...stations].sort((a, b) => stationLabel(a, lang).localeCompare(stationLabel(b, lang), lang));
  const [firstStation, ...otherStations] = search?.stations ?? [];
  return (
    <form action={`/${lang}/search`} method="get" className="search-form">
      <div className="field">
        <label htmlFor="station">{d.formStation}</label>
        <select id="station" name="station" defaultValue={firstStation ? String(firstStation) : ''}>
          <option value="">{d.formStationAny}</option>
          {sorted.map((s) => (
            <option key={s.stationId} value={s.stationId}>
              {stationLabel(s, lang)}
            </option>
          ))}
        </select>
      </div>
      {otherStations.map((s) => (
        <input key={s} type="hidden" name="station" value={s} />
      ))}
      {search?.lines.map((l) => (
        <input key={l} type="hidden" name="line" value={l} />
      ))}
      {/* Filters the form has no field for, or extra values of single-choice fields, survive a new search. */}
      {search?.arrangements.slice(1).map((v) => (
        <input key={`a-${v}`} type="hidden" name="arrangement" value={v} />
      ))}
      {search?.propertyTypes.slice(1).map((v) => (
        <input key={`t-${v}`} type="hidden" name="type" value={v} />
      ))}
      {search?.roomTypes.map((v) => (
        <input key={`r-${v}`} type="hidden" name="room" value={v} />
      ))}
      {search?.cooking.map((v) => (
        <input key={`c-${v}`} type="hidden" name="cooking" value={v} />
      ))}
      {search?.moveIn && <input type="hidden" name="moveIn" value={search.moveIn} />}
      <div className="field">
        <label htmlFor="distance">{d.formDistance}</label>
        <select id="distance" name="distance" defaultValue={String(search?.distance ?? DEFAULT_DISTANCE)} aria-describedby="distance-note">
          {DISTANCES.map((m) => (
            <option key={m} value={m}>
              {L.distanceChoice(d, m)}
            </option>
          ))}
        </select>
        <small id="distance-note">{d.searchDistanceNote}</small>
      </div>
      <fieldset className="field-group">
        <legend>{d.filterPrice}</legend>
        <div className="field">
          <label htmlFor="basis">{d.formBasis}</label>
          <select id="basis" name="basis" defaultValue={search?.basis ?? ''} aria-describedby="basis-note">
            <option value="">{d.filterPriceAny}</option>
            {PRICE_BASES.map((b) => (
              <option key={b} value={b}>
                {L.basis(d, b)}
              </option>
            ))}
          </select>
          <small id="basis-note">{d.formPriceNeedsBasis}</small>
        </div>
        <div className="field-row">
          <div className="field">
            <label htmlFor="min">{d.formMinPrice}</label>
            <input id="min" name="min" type="number" inputMode="numeric" min={0} max={100000} step={1} defaultValue={search?.min ?? undefined} />
          </div>
          <div className="field">
            <label htmlFor="max">{d.formMaxPrice}</label>
            <input id="max" name="max" type="number" inputMode="numeric" min={0} max={100000} step={1} defaultValue={search?.max ?? undefined} />
          </div>
        </div>
      </fieldset>
      <div className="field-row">
        <div className="field">
          <label htmlFor="arrangement">{d.filterArrangement}</label>
          <select id="arrangement" name="arrangement" defaultValue={search?.arrangements[0] ?? ''}>
            <option value="">{d.formAny}</option>
            {ARRANGEMENTS.map((a) => (
              <option key={a} value={a}>
                {L.arrangement(d, a)}
              </option>
            ))}
          </select>
        </div>
        <div className="field">
          <label htmlFor="type">{d.filterPropertyType}</label>
          <select id="type" name="type" defaultValue={search?.propertyTypes[0] ?? ''}>
            <option value="">{d.formAny}</option>
            {PROPERTY_TYPES.map((p) => (
              <option key={p} value={p}>
                {L.propertyType(d, p)}
              </option>
            ))}
          </select>
        </div>
      </div>
      <div className="field-row">
        <div className="field">
          <label htmlFor="sort">{d.searchSort}</label>
          <select id="sort" name="sort" defaultValue={search?.sort ?? 'best_match'}>
            {SORTS.map((s) => (
              <option key={s} value={s}>
                {L.sort(d, s)}
              </option>
            ))}
          </select>
        </div>
        <div className="field checkbox">
          <input id="noAgentFee" name="noAgentFee" type="checkbox" value="1" defaultChecked={search?.noAgentFee ?? false} />
          <label htmlFor="noAgentFee">{d.filterNoAgentFee}</label>
        </div>
      </div>
      {amenities && <AmenityFilter lang={lang} d={d} groups={amenities} selected={search?.amenities ?? []} />}
      <button type="submit" className="button">
        {d.formSearch}
      </button>
    </form>
  );
}
