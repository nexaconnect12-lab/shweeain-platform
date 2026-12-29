import { AmenityFilter } from '@/components/Amenities';
import { MoreFilters } from '@/components/MoreFilters';
import { type Dictionary, format } from '@/i18n/dictionary';
import type { ApiResult } from '@/lib/api';
import { DISTANCES, POSTAL_DISTANCES } from '@/lib/config';
import { localized } from '@/lib/format';
import * as L from '@/lib/labels';
import type { Lang } from '@/lib/languages';
import { ARRANGEMENTS, DEFAULT_DISTANCE, DEFAULT_POSTAL_DISTANCE, defaultSort, MAX_KEYWORD_LENGTH, PRICE_BASES, PROPERTY_TYPES, SORTS, type WebSearch } from '@/lib/search-params';
import type { AmenityGroup, Area, Station } from '@/lib/types';

export function stationLabel(station: Station, lang: Lang): string {
  const name = localized(station.name, lang) ?? `#${station.stationId}`;
  const codes = station.lines.map((l) => l.stationCode).join(' / ');
  return codes ? `${name} (${codes})` : name;
}

/**
 * The search form: a plain GET form to /{lang}/search, so it works without JavaScript and every search has a URL.
 * Extra stations, lines and areas from the URL are kept as hidden fields. The home page gives no `search`: there the
 * form is short.
 */
export function SearchForm({ lang, d, stations, areas, search, amenities }: {
  lang: Lang;
  d: Dictionary;
  stations: Station[];
  areas: Area[];
  search?: WebSearch;
  amenities?: ApiResult<AmenityGroup[]>;
}) {
  const sorted = [...stations].sort((a, b) => stationLabel(a, lang).localeCompare(stationLabel(b, lang), lang));
  const [firstStation, ...otherStations] = search?.stations ?? [];
  const [firstArea, ...otherAreas] = search?.areas ?? [];
  const usualSort = defaultSort({ postal: search?.postal ?? null });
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
      <AreaField lang={lang} d={d} areas={areas} selected={firstArea} />
      {otherAreas.map((a) => (
        <input key={a} type="hidden" name="area" value={a} />
      ))}
      <div className="field-row">
        <div className="field">
          <label htmlFor="postal">{d.postalCodeLabel}</label>
          <input
            id="postal"
            name="postal"
            type="text"
            inputMode="numeric"
            pattern="[0-9]{6}"
            maxLength={6}
            autoComplete="off"
            defaultValue={search?.postal ?? undefined}
            aria-describedby="postal-note"
          />
          <small id="postal-note">{d.postalSearchHint}</small>
        </div>
        <div className="field">
          <label htmlFor="within">{d.formPostalDistance}</label>
          <select id="within" name="within" defaultValue={String(search?.within ?? DEFAULT_POSTAL_DISTANCE)}>
            {POSTAL_DISTANCES.map((m) => (
              <option key={m} value={m}>
                {format(d.searchDistanceKilometres, { km: m / 1000 })}
              </option>
            ))}
          </select>
        </div>
      </div>
      <div className="field">
        <label htmlFor="q">{d.filterWords}</label>
        <input id="q" name="q" type="text" maxLength={MAX_KEYWORD_LENGTH} autoComplete="off" defaultValue={search?.keywords ?? undefined} aria-describedby="q-note" />
        <small id="q-note">{d.filterWordsHint}</small>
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
          {/* The usual order has no value, so that a postal code typed into this form puts the nearest rooms first. */}
          <select id="sort" name="sort" defaultValue={search && search.sort !== usualSort ? search.sort : ''}>
            {SORTS.filter((s) => s !== 'nearest_point' || search?.postal).map((s) => (
              <option key={s} value={s === usualSort ? '' : s}>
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
      {search && (
        <div className="field-row">
          <div className="field">
            <label htmlFor="maxDeposit">{d.filterMaxDeposit} (S$)</label>
            <input id="maxDeposit" name="maxDeposit" type="number" inputMode="numeric" min={0} max={100000} step={1} defaultValue={search.maxDeposit ?? undefined} />
          </div>
          <div className="field">
            <label htmlFor="moveIn">{d.filterMoveIn}</label>
            <input id="moveIn" name="moveIn" type="date" defaultValue={search.moveIn ?? undefined} />
          </div>
        </div>
      )}
      {search && <MoreFilters d={d} search={search} />}
      {amenities && <AmenityFilter lang={lang} d={d} groups={amenities} selected={search?.amenities ?? []} />}
      <button type="submit" className="button">
        {d.formSearch}
      </button>
    </form>
  );
}

/** One region or town, the towns under their region. Without a list, or for an area it lacks, the chosen one is kept. */
function AreaField({ lang, d, areas, selected }: { lang: Lang; d: Dictionary; areas: Area[]; selected: number | undefined }) {
  if (areas.length === 0) {
    return selected ? <input type="hidden" name="area" value={selected} /> : null;
  }

  const name = (a: Area) => localized(a.name, lang) ?? `#${a.areaId}`;
  const byName = (a: Area, b: Area) => name(a).localeCompare(name(b), lang);
  return (
    <div className="field">
      <label htmlFor="area">{d.areaPickerTitle}</label>
      <select id="area" name="area" defaultValue={selected ? String(selected) : ''} aria-describedby="area-note">
        <option value="">{d.formAny}</option>
        {selected && !areas.some((a) => a.areaId === selected) && <option value={selected}>#{selected}</option>}
        {areas
          .filter((a) => a.parentId === null)
          .sort(byName)
          .map((region) => (
            <optgroup key={region.areaId} label={name(region)}>
              <option value={region.areaId}>{format(d.formAreaWhole, { region: name(region) })}</option>
              {areas
                .filter((a) => a.parentId === region.areaId)
                .sort(byName)
                .map((town) => (
                  <option key={town.areaId} value={town.areaId}>
                    {name(town)}
                  </option>
                ))}
            </optgroup>
          ))}
      </select>
      <small id="area-note">{d.placeAnyNote}</small>
    </div>
  );
}
