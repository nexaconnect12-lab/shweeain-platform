import Link from 'next/link';
import { AmenityFilter } from '@/components/Amenities';
import { MoreFilters } from '@/components/MoreFilters';
import { SearchBar } from '@/components/SearchBar';
import { type Dictionary, format } from '@/i18n/dictionary';
import type { ApiResult } from '@/lib/api';
import { DISTANCES, POSTAL_DISTANCES } from '@/lib/config';
import * as L from '@/lib/labels';
import type { Lang } from '@/lib/languages';
import { chosenPlaces, placeInBar } from '@/lib/place';
import { ARRANGEMENTS, DEFAULT_DISTANCE, DEFAULT_POSTAL_DISTANCE, defaultSort, filtersUsed, MAX_KEYWORD_LENGTH, placesOnly, PRICE_BASES, PROPERTY_TYPES, SORTS, toQuery, type WebSearch } from '@/lib/search-params';
import type { AmenityGroup, Area, Station } from '@/lib/types';

/**
 * The search page's form: the search bar, and every filter behind a button. A plain GET form to /{lang}/search, so it
 * works without JavaScript and every search has a URL. One chosen place stands in the bar and is replaced there; several
 * are shown below it, each with a link that takes it away, and the bar adds to them.
 */
export function SearchForm({ lang, d, stations, areas, search, amenities }: {
  lang: Lang;
  d: Dictionary;
  stations: Station[];
  areas: Area[];
  search: WebSearch;
  amenities: ApiResult<AmenityGroup[]>;
}) {
  const places = chosenPlaces(search, stations, areas, lang, d);
  const inBar = placeInBar(search, places, stations, areas);
  const kept = inBar === null;
  const usualSort = defaultSort({ postal: search.postal });
  const used = filtersUsed(search);
  const nearPostalOnly = search.postal !== null && places.length === 1;
  return (
    <form action={`/${lang}/search`} method="get" className="search-form">
      <SearchBar key={inBar ?? ''} lang={lang} d={d} stations={stations} areas={areas} value={inBar} />
      {kept && places.length > 0 && (
        <ul className="tags places">
          {places.map((p) => (
            <li key={p.label}>
              <Link className="tag words" href={`/${lang}/search${toQuery(p.without)}`} aria-label={format(d.searchRemoveLocation, { name: p.label })}>
                {p.label} <span aria-hidden="true">✕</span>
              </Link>
            </li>
          ))}
        </ul>
      )}
      {kept && (
        <>
          {search.stations.map((v) => (
            <input key={`s-${v}`} type="hidden" name="station" value={v} />
          ))}
          {search.lines.map((v) => (
            <input key={`l-${v}`} type="hidden" name="line" value={v} />
          ))}
          {search.areas.map((v) => (
            <input key={`r-${v}`} type="hidden" name="area" value={v} />
          ))}
          {search.postal && <input type="hidden" name="postal" value={search.postal} />}
        </>
      )}
      {/* Extra values of single-choice fields survive a new search. */}
      {search.arrangements.slice(1).map((v) => (
        <input key={`a-${v}`} type="hidden" name="arrangement" value={v} />
      ))}
      {search.propertyTypes.slice(1).map((v) => (
        <input key={`t-${v}`} type="hidden" name="type" value={v} />
      ))}
      <details className="filters">
        <summary className="button secondary">
          <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
            <path d="M4 7h9m6 0h1M4 17h1m6 0h9M16 4.5v5M8 14.5v5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" />
          </svg>
          <span>{d.searchFilters}</span>
          {used > 0 && <span className="count">{used}</span>}
        </summary>
        <div className="filter-fields">
          <div className="field-row">
            {!nearPostalOnly && (
              <div className="field">
                <label htmlFor="distance">{d.formDistance}</label>
                <select id="distance" name="distance" defaultValue={String(search.distance ?? DEFAULT_DISTANCE)} aria-describedby="distance-note">
                  {DISTANCES.map((m) => (
                    <option key={m} value={m}>
                      {L.distanceChoice(d, m)}
                    </option>
                  ))}
                </select>
                <small id="distance-note">{d.searchDistanceNote}</small>
              </div>
            )}
            {search.postal && (
              <div className="field">
                <label htmlFor="within">{d.formPostalDistance}</label>
                <select id="within" name="within" defaultValue={String(search.within ?? DEFAULT_POSTAL_DISTANCE)}>
                  {POSTAL_DISTANCES.map((m) => (
                    <option key={m} value={m}>
                      {format(d.searchDistanceKilometres, { km: m / 1000 })}
                    </option>
                  ))}
                </select>
              </div>
            )}
            <div className="field">
              <label htmlFor="q">{d.filterWords}</label>
              <input id="q" name="q" type="text" maxLength={MAX_KEYWORD_LENGTH} autoComplete="off" defaultValue={search.keywords ?? undefined} aria-describedby="q-note" />
              <small id="q-note">{d.filterWordsHint}</small>
            </div>
          </div>
          <fieldset className="field-group">
            <legend>{d.filterPrice}</legend>
            <div className="field">
              <label htmlFor="basis">{d.formBasis}</label>
              <select id="basis" name="basis" defaultValue={search.basis ?? ''} aria-describedby="basis-note">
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
                <input id="min" name="min" type="number" inputMode="numeric" min={0} max={100000} step={1} defaultValue={search.min ?? undefined} />
              </div>
              <div className="field">
                <label htmlFor="max">{d.formMaxPrice}</label>
                <input id="max" name="max" type="number" inputMode="numeric" min={0} max={100000} step={1} defaultValue={search.max ?? undefined} />
              </div>
            </div>
          </fieldset>
          <div className="field-row">
            <div className="field">
              <label htmlFor="arrangement">{d.filterArrangement}</label>
              <select id="arrangement" name="arrangement" defaultValue={search.arrangements[0] ?? ''}>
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
              <select id="type" name="type" defaultValue={search.propertyTypes[0] ?? ''}>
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
              <select id="sort" name="sort" defaultValue={search.sort !== usualSort ? search.sort : ''}>
                {SORTS.filter((s) => s !== 'nearest_point' || search.postal).map((s) => (
                  <option key={s} value={s === usualSort ? '' : s}>
                    {L.sort(d, s)}
                  </option>
                ))}
              </select>
            </div>
            <div className="field checkbox">
              <input id="noAgentFee" name="noAgentFee" type="checkbox" value="1" defaultChecked={search.noAgentFee} />
              <label htmlFor="noAgentFee">{d.filterNoAgentFee}</label>
            </div>
          </div>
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
          <MoreFilters d={d} search={search} />
          <AmenityFilter lang={lang} d={d} groups={amenities} selected={search.amenities} />
          <div className="filter-actions">
            <button type="submit" className="button">
              {d.filtersShow}
            </button>
            {used > 0 && <Link href={`/${lang}/search${toQuery(placesOnly(search))}`}>{d.searchClearFilters}</Link>}
          </div>
        </div>
      </details>
    </form>
  );
}
