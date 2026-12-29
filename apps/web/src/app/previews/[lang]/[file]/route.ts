import { dictionary, format } from '@/i18n/dictionary';
import { getListing, getResultCard } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { money } from '@/lib/format';
import * as L from '@/lib/labels';
import { isLang } from '@/lib/languages';
import { readPhoto } from '@/lib/photo-source';
import { drawPreview, type PreviewCard } from '@/lib/preview';
import { showablePrice } from '@/lib/price';

export const dynamic = 'force-dynamic';

const refuse = (status: number) => new Response(null, { status, headers: { 'Cache-Control': 'no-store' } });

async function picture(card: PreviewCard) {
  return new Response(new Uint8Array(await drawPreview(card)), {
    headers: { 'Content-Type': 'image/jpeg', 'Cache-Control': 'public, max-age=300', 'X-Content-Type-Options': 'nosniff' },
  });
}

/** The picture social media shows for a shared page: `site.jpg` for the site, `{listing ID}.jpg` for a live ad. */
export async function GET(request: Request, { params }: { params: Promise<{ lang: string; file: string }> }) {
  const { lang, file } = await params;
  const id = /^([0-9a-z-]{1,36})\.jpg$/.exec(file)?.[1];
  if (!isLang(lang) || !id) {
    return refuse(404);
  }

  const d = dictionary(lang);
  if (id === 'site') {
    return picture({ brand: d.appTitle, headline: d.previewTagline, line: new URL(readConfig().siteUrl).host });
  }

  const result = await getListing(id);
  if (!result.ok) {
    return refuse(result.error === 'not_found' || result.error === 'gone' ? 404 : result.error === 'rate_limited' ? 429 : 503);
  }

  const l = result.data;
  if (l.countryCode !== readConfig().country || !showablePrice(l.price)) {
    return refuse(404);
  }

  const cover = l.photos?.[0]?.id;
  const [card, photo] = await Promise.all([getResultCard(l.id), cover ? readPhoto(cover, 'large', request.signal) : null]);
  if (typeof photo === 'number' && photo !== 404) {
    // Social media keep what they get for days: better no answer now than a picture without the photo.
    return refuse(photo);
  }

  const station = card.ok ? (card.data.nearestStation?.name.en ?? card.data.nearestStation?.name.my) : null;
  return picture({
    brand: d.appTitle,
    headline: format(d.pricePerMonth, { price: money(l.price.amount, l.price.currency) }),
    detail: L.basis(d, l.price.basis) ?? d.notStated,
    line: station ? format(d.nearestStation, { station }) : [L.arrangement(d, l.arrangement), L.propertyType(d, l.propertyType)].filter(Boolean).join(' · '),
    photo: photo instanceof Response ? Buffer.from(await photo.arrayBuffer()) : null,
  });
}
