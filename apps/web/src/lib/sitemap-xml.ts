import { LANGUAGES } from './languages';

// Sitemap XML (sitemaps.org protocol with xhtml:link hreflang alternates). Every URL is built from configuration and
// API IDs only, and is escaped.

export function escapeXml(value: string): string {
  return value.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&apos;');
}

export interface SitemapUrl {
  /** The part after the language, e.g. `/mrt/bishan`, or empty for the home page. */
  path: string;
  lastModified?: string;
}

/** One <url> per language, each listing both languages and x-default as alternates. */
export function urlSet(siteUrl: string, urls: readonly SitemapUrl[]): string {
  const entries = urls.flatMap(({ path, lastModified }) => {
    const links = [
      ...LANGUAGES.map((l) => `<xhtml:link rel="alternate" hreflang="${l}" href="${escapeXml(`${siteUrl}/${l}${path}`)}"/>`),
      `<xhtml:link rel="alternate" hreflang="x-default" href="${escapeXml(path === '' ? `${siteUrl}/` : `${siteUrl}/my${path}`)}"/>`,
    ].join('');
    return LANGUAGES.map(
      (l) => `<url><loc>${escapeXml(`${siteUrl}/${l}${path}`)}</loc>${lastModified ? `<lastmod>${escapeXml(lastModified)}</lastmod>` : ''}${links}</url>`,
    );
  });
  return `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">\n${entries.join('\n')}\n</urlset>\n`;
}

export function sitemapIndex(siteUrl: string, files: readonly string[]): string {
  const entries = files.map((f) => `<sitemap><loc>${escapeXml(`${siteUrl}/sitemaps/${f}`)}</loc></sitemap>`);
  return `<?xml version="1.0" encoding="UTF-8"?>\n<sitemapindex xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n${entries.join('\n')}\n</sitemapindex>\n`;
}

/** They read a page because somebody shared it, to show title and picture; none of them builds a search index. */
const PREVIEW_READERS = ['facebookexternalhit', 'Twitterbot', 'LinkedInBot', 'TelegramBot', 'WhatsApp', 'Viber', 'Discordbot', 'Slackbot'];

export function robotsTxt(siteUrl: string, indexable: boolean): string {
  // Result pages are noindex anyway; keeping crawlers out of every filter and cursor combination saves the shared
  // API rate limit (K-85). MRT pages are the indexable searches.
  return indexable
    ? `User-agent: *\nAllow: /\nDisallow: /my/search\nDisallow: /en/search\n\nSitemap: ${siteUrl}/sitemap.xml\n`
    : `${PREVIEW_READERS.map((name) => `User-agent: ${name}\n`).join('')}Allow: /\n\nUser-agent: *\nDisallow: /\n`;
}
