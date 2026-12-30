/** The sizes the API serves (ADR-0013): longest side 320, 800 and 1600 pixels. */
export const PHOTO_VARIANTS = ['thumb', 'medium', 'large'] as const;
export type PhotoVariant = (typeof PHOTO_VARIANTS)[number];

/** Only on this site: `medium` in fewer bytes, for result cards (card-photo.ts). */
export const CARD_VARIANT = 'card';

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Longest time a browser may keep a photo, whatever the API allows: a removed ad's photos must go soon (FR-WEB-03). */
const MAX_AGE_SECONDS = 300;

/** The photo's address on this site, or null when the ID is not one (then no photo is shown). */
export function photoPath(id: string | null | undefined, variant: PhotoVariant | typeof CARD_VARIANT): string | null {
  return id && UUID.test(id) ? `/photos/${id.toLowerCase()}/${variant}` : null;
}

/** The photos to swipe through on a result card, cover first; only the cover when the list is not there. */
export function cardPhotos(item: { coverPhotoId: string | null; photoIds?: string[] }): string[] {
  const ids = item.photoIds?.length ? item.photoIds : [item.coverPhotoId];
  return [...new Set(ids.flatMap((id) => photoPath(id, 'card') ?? []))];
}

export function isPhotoVariant(value: string): value is PhotoVariant {
  return (PHOTO_VARIANTS as readonly string[]).includes(value);
}

/** The API's caching rule for a public photo, shortened to our limit; anything not clearly public is not cached. */
export function photoCacheControl(upstream: string | null): string {
  const directives = (upstream ?? '').toLowerCase().split(',').map((d) => d.trim());
  const maxAge = directives.map((d) => /^max-age=(\d{1,9})$/.exec(d)?.[1]).find((v) => v !== undefined);
  return directives.includes('public') && !directives.includes('no-store') && maxAge !== undefined
    ? `public, max-age=${Math.min(Number(maxAge), MAX_AGE_SECONDS)}`
    : 'no-store';
}
