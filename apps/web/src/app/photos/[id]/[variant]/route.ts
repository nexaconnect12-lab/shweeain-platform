import { cardPhoto } from '@/lib/card-photo';
import { readPhoto } from '@/lib/photo-source';
import { CARD_VARIANT, photoCacheControl } from '@/lib/photos';

export const dynamic = 'force-dynamic';

/** A photo of a live ad; `medium.jpg` is `medium` for phone notifications (Apple wants the ending). The API address stays on the server and the CSP keeps `img-src 'self'`. */
export async function GET(request: Request, { params }: { params: Promise<{ id: string; variant: string }> }) {
  const { id, variant: asked } = await params;
  const variant = asked === 'medium.jpg' ? 'medium' : asked;
  const card = variant === CARD_VARIANT;
  const photo = await readPhoto(id, card ? 'medium' : variant, request.signal);
  if (typeof photo === 'number') {
    // No body: the browser shows the image's text alternative.
    return new Response(null, { status: photo, headers: { 'Cache-Control': 'no-store' } });
  }

  let body: BodyInit | null = photo.body;
  let type = 'image/jpeg';
  if (card && /\bimage\/webp\b/i.test(request.headers.get('accept') ?? '')) {
    const jpeg = await photo.arrayBuffer().then(Buffer.from, () => null);
    if (!jpeg) {
      return new Response(null, { status: 502, headers: { 'Cache-Control': 'no-store' } });
    }

    const webp = await cardPhoto(id.toLowerCase(), jpeg);
    body = new Uint8Array(webp ?? jpeg);
    type = webp ? 'image/webp' : type;
  }

  return new Response(body, {
    headers: {
      'Content-Type': type,
      'Content-Disposition': 'inline',
      'Cache-Control': photoCacheControl(photo.headers.get('cache-control')),
      'X-Content-Type-Options': 'nosniff',
      ...(card && { Vary: 'Accept' }),
    },
  });
}
