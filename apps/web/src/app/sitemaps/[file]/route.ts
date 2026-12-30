import { getSitemapPage, getStations } from '@/lib/api';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { type SitemapUrl, urlSet } from '@/lib/sitemap-xml';
import { stationSlugs } from '@/lib/slug';

export const dynamic = 'force-dynamic';

const XML = { 'Content-Type': 'application/xml; charset=utf-8', 'Cache-Control': 'public, max-age=300' };

function unavailable() {
  return new Response('Sitemap unavailable', { status: 503, headers: { 'Retry-After': '300' } });
}

/**
 * `pages.xml`: home, the MRT index and every station page. `listings-N.xml`: page N of the listings search shows
 * (indexed and not expired), so removed and private listings are never offered (FR-WEB-03).
 */
export async function GET(_request: Request, { params }: { params: Promise<{ file: string }> }) {
  const { file } = await params;
  const config = readConfig();
  if (file === 'pages.xml') {
    const stations = await getStations();
    if (!stations.ok) {
      return unavailable();
    }

    const urls: SitemapUrl[] = [{ path: '' }, { path: '/mrt' }, { path: '/account-deletion' }, ...(hasPrivacyNotice(config) ? [{ path: '/help' }, { path: '/feedback' }, { path: '/privacy' }, { path: '/terms' }] : []), ...[...stationSlugs(stations.data).keys()].sort().map((slug) => ({ path: `/mrt/${slug}` }))];
    return new Response(urlSet(config.siteUrl, urls), { headers: XML });
  }

  const match = /^listings-(\d{1,6})\.xml$/.exec(file);
  if (!match) {
    return new Response('Not found', { status: 404 });
  }

  // Page numbers past the end are refused from the (cached) first page, without another API call.
  const number = Number(match[1]);
  const first = await getSitemapPage(0);
  if (!first.ok) {
    return unavailable();
  }

  if (number >= first.data.pageCount) {
    return new Response('Not found', { status: 404 });
  }

  const page = number === 0 ? first : await getSitemapPage(number);
  if (!page.ok) {
    return page.error === 'invalid' ? new Response('Not found', { status: 404 }) : unavailable();
  }

  const urls = page.data.items
    .filter((i) => /^[0-9a-f-]{36}$/i.test(i.listingId))
    .map((i) => {
      const updated = new Date(i.updatedAt);
      return { path: `/listings/${i.listingId.toLowerCase()}`, lastModified: Number.isNaN(updated.getTime()) ? undefined : updated.toISOString() };
    });
  return new Response(urlSet(config.siteUrl, urls), { headers: XML });
}
