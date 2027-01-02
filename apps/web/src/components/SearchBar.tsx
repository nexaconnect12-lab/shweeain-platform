import type { Dictionary } from '@/i18n/dictionary';
import { placeOptions } from '@/lib/choices';
import type { Lang } from '@/lib/languages';
import type { Area, Station } from '@/lib/types';

/** The app's one search bar, for inside a form. The search page finds out what was typed (lib/place.ts). */
export function SearchBar({ lang, d, stations, areas, adds }: { lang: Lang; d: Dictionary; stations: Station[]; areas: Area[]; /** What is typed joins places chosen before. */ adds?: boolean }) {
  const hint = adds ? d.placeAddLabel : d.placeSearchLabel;
  return (
    <div className="search-bar">
      <Magnifier />
      <input
        name="place"
        type="search"
        list="places"
        maxLength={100}
        autoComplete="off"
        enterKeyHint="search"
        aria-label={hint}
        placeholder={hint}
      />
      <datalist id="places" dangerouslySetInnerHTML={{ __html: placeOptions(stations, areas, lang, d) }} />
      <button type="submit" className="button">
        {/* On a phone the button shows the magnifier only, so that the hint in the bar fits. */}
        <Magnifier />
        <span>{d.formSearch}</span>
      </button>
    </div>
  );
}

const Magnifier = () => (
  <svg viewBox="0 0 24 24" width="24" height="24" aria-hidden="true">
    <path d="m20 20-5.2-5.2M10 16.5a6.5 6.5 0 1 1 0-13 6.5 6.5 0 0 1 0 13Z" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" />
  </svg>
);
