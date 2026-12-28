import { readConfig } from '@/lib/config';
import { isPhotoVariant, photoCacheControl, photoPath } from '@/lib/photos';
import { visitorHeaders } from '@/lib/visitor';

export const dynamic = 'force-dynamic';

const TIMEOUT_MS = 15_000;

/** No body: the browser shows the image's text alternative. */
const refuse = (status: number) => new Response(null, { status, headers: { 'Cache-Control': 'no-store' } });

/**
 * A photo of a live ad, read from the API without any credentials, so the API answers as it does to the public: only
 * photos an active, unexpired ad shows. The API address stays on the server and the CSP keeps `img-src 'self'`.
 */
export async function GET(request: Request, { params }: { params: Promise<{ id: string; variant: string }> }) {
  const { id, variant } = await params;
  const path = isPhotoVariant(variant) ? photoPath(id, variant) : null;
  if (!path) {
    return refuse(404);
  }

  const { apiUrl } = readConfig();
  if (!apiUrl) {
    return refuse(503);
  }

  const visitor = await visitorHeaders();
  let response: Response;
  try {
    response = await fetch(`${apiUrl}/media/v1${path}`, {
      headers: { Accept: 'image/jpeg', ...visitor },
      redirect: 'error',
      cache: 'no-store',
      signal: AbortSignal.any([request.signal, AbortSignal.timeout(TIMEOUT_MS)]),
    });
  } catch {
    return refuse(502);
  }

  // The API stores nothing but JPEG; never serve another type from this origin.
  if (!response.ok || !response.body || !/^image\/jpeg\s*(;|$)/i.test(response.headers.get('content-type') ?? '')) {
    await response.body?.cancel();
    return refuse(response.status === 404 || response.status === 410 ? 404 : response.status === 429 ? 429 : 502);
  }

  return new Response(response.body, {
    headers: {
      'Content-Type': 'image/jpeg',
      'Content-Disposition': 'inline',
      'Cache-Control': photoCacheControl(response.headers.get('cache-control')),
      'X-Content-Type-Options': 'nosniff',
    },
  });
}
