import { safeEqual } from '@/lib/crypto';

/** The hidden form field that carries the session's CSRF token. */
export const CSRF_FIELD = 'csrf';

/**
 * The request comes from the portal's own pages: `Origin` equals the portal origin. Because the portal sends
 * `Referrer-Policy: no-referrer`, browsers send `Origin: null` on its own form POSTs; a missing or `null` Origin is
 * therefore accepted only with `Sec-Fetch-Site: same-origin` (set by the browser, not by pages). Anything else is refused.
 */
export function sameOrigin(headers: Headers, publicUrl: string): boolean {
  const origin = headers.get('origin');
  if (origin !== null && origin !== 'null') {
    return origin === publicUrl;
  }

  return headers.get('sec-fetch-site') === 'same-origin';
}

/** The submitted token matches the one stored in the session (synchronizer token, compared in constant time). */
export function csrfMatches(sessionToken: string | null | undefined, submitted: FormDataEntryValue | null | undefined): boolean {
  return typeof submitted === 'string' && safeEqual(sessionToken, submitted);
}
