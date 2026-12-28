import type { Dictionary } from '@/i18n/dictionary';

/** Stands where the photos of an ad would be when it has none. */
export function NoPhoto({ d }: { d: Dictionary }) {
  return (
    <p className="no-photo">
      <svg aria-hidden="true" viewBox="0 0 24 24" width="40" height="40" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
        <path d="M8 6l1.5-2h5L16 6h3a2 2 0 0 1 2 2v9M18 19H5a2 2 0 0 1-2-2V8a2 2 0 0 1 1.5-1.9M9.2 10.2a4 4 0 0 0 5.6 5.6M3 3l18 18" />
      </svg>
      {d.noPhoto}
    </p>
  );
}
