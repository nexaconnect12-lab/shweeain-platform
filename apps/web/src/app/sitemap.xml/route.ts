import { getSitemapPage } from '@/lib/api';
import { readConfig } from '@/lib/config';
import { sitemapIndex } from '@/lib/sitemap-xml';

export const dynamic = 'force-dynamic';

/** The sitemap index: the fixed pages, then one file per page of public listings (Search:SitemapPageSize each). */
export async function GET() {
  const config = readConfig();
  const first = await getSitemapPage(0);
  if (!first.ok) {
    return new Response('Sitemap unavailable', { status: 503, headers: { 'Retry-After': '300' } });
  }

  const files = ['pages.xml', ...Array.from({ length: first.data.pageCount }, (_, i) => `listings-${i}.xml`)];
  return new Response(sitemapIndex(config.siteUrl, files), {
    headers: { 'Content-Type': 'application/xml; charset=utf-8', 'Cache-Control': 'public, max-age=300' },
  });
}
