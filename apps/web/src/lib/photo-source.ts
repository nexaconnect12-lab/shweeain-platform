import { readConfig } from './config';
import { isPhotoVariant, photoPath } from './photos';
import { visitorHeaders } from './visitor';

const TIMEOUT_MS = 15_000;

/**
 * A photo of a live ad, read from the API without any credentials, so the API answers as it does to the public: only
 * photos an active, unexpired ad shows. A number is the status to answer with instead.
 */
export async function readPhoto(id: string, variant: string, signal: AbortSignal): Promise<Response | number> {
  const path = isPhotoVariant(variant) ? photoPath(id, variant) : null;
  if (!path) {
    return 404;
  }

  const { apiUrl } = readConfig();
  if (!apiUrl) {
    return 503;
  }

  const visitor = await visitorHeaders();
  let response: Response;
  try {
    response = await fetch(`${apiUrl}/media/v1${path}`, {
      headers: { Accept: 'image/jpeg', ...visitor },
      redirect: 'error',
      cache: 'no-store',
      signal: AbortSignal.any([signal, AbortSignal.timeout(TIMEOUT_MS)]),
    });
  } catch {
    return 502;
  }

  // The API stores nothing but JPEG; never serve another type from this origin.
  if (!response.ok || !response.body || !/^image\/jpeg\s*(;|$)/i.test(response.headers.get('content-type') ?? '')) {
    await response.body?.cancel();
    return response.status === 404 || response.status === 410 ? 404 : response.status === 429 ? 429 : 502;
  }

  return response;
}
