import { readConfig } from '@/lib/config';
import { robotsTxt } from '@/lib/sitemap-xml';

export const dynamic = 'force-dynamic';

/** Disallows everything until the site is indexable (D-02); then allows all and names the sitemap. */
export function GET() {
  const config = readConfig();
  return new Response(robotsTxt(config.siteUrl, config.indexable), {
    headers: { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'public, max-age=300' },
  });
}
