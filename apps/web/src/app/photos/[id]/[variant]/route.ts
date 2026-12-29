import { readPhoto } from '@/lib/photo-source';
import { photoCacheControl } from '@/lib/photos';

export const dynamic = 'force-dynamic';

/** A photo of a live ad. The API address stays on the server and the CSP keeps `img-src 'self'`. */
export async function GET(request: Request, { params }: { params: Promise<{ id: string; variant: string }> }) {
  const { id, variant } = await params;
  const photo = await readPhoto(id, variant, request.signal);
  if (typeof photo === 'number') {
    // No body: the browser shows the image's text alternative.
    return new Response(null, { status: photo, headers: { 'Cache-Control': 'no-store' } });
  }

  return new Response(photo.body, {
    headers: {
      'Content-Type': 'image/jpeg',
      'Content-Disposition': 'inline',
      'Cache-Control': photoCacheControl(photo.headers.get('cache-control')),
      'X-Content-Type-Options': 'nosniff',
    },
  });
}
