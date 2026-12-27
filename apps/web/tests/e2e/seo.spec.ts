import { expect, INDEXABLE, listingId, test } from './fixtures';

test.describe('before go-live (no production address)', () => {
  test('everything says noindex and robots.txt disallows all', async ({ request }) => {
    const robots = await request.get('/robots.txt');
    expect(await robots.text()).toBe('User-agent: *\nDisallow: /\n');
    for (const path of ['/en', `/en/listings/${listingId(1)}`, '/en/mrt/synthetic-harbourside', '/sitemap.xml']) {
      const response = await request.get(path);
      expect(response.headers()['x-robots-tag'], path).toBe('noindex, nofollow');
    }

    expect(await (await request.get('/en/mrt')).text()).toContain('<meta name="robots" content="noindex, nofollow"/>');
  });

  test('security headers are sent', async ({ request }) => {
    const response = await request.get('/en');
    const h = response.headers();
    expect(h['content-security-policy']).toMatch(/script-src 'self' 'nonce-[A-Za-z0-9+/=]+' 'strict-dynamic'/);
    expect(h['content-security-policy']).toContain("frame-ancestors 'none'");
    expect(h['x-content-type-options']).toBe('nosniff');
    expect(h['x-frame-options']).toBe('DENY');
    expect(h['referrer-policy']).toBe('strict-origin-when-cross-origin');
    expect(h['x-powered-by']).toBeUndefined();
    expect(h['strict-transport-security']).toBeUndefined();
    const again = await request.get('/en');
    expect(again.headers()['content-security-policy']).not.toBe(h['content-security-policy']);
  });

  test('app-link files are absent until configured', async ({ request }) => {
    expect((await request.get('/.well-known/assetlinks.json')).status()).toBe(404);
    expect((await request.get('/.well-known/apple-app-site-association')).status()).toBe(404);
  });
});

test.describe('indexable production configuration', () => {
  test('robots.txt allows crawling and names the sitemap', async ({ request }) => {
    const text = await (await request.get(`${INDEXABLE}/robots.txt`)).text();
    expect(text).toBe('User-agent: *\nAllow: /\nDisallow: /my/search\nDisallow: /en/search\n\nSitemap: https://shweeain.example/sitemap.xml\n');
  });

  test('listing and MRT pages are indexable, search results are not', async ({ request }) => {
    const listing = await request.get(`${INDEXABLE}/en/listings/${listingId(1)}`);
    expect(listing.headers()['x-robots-tag']).toBeUndefined();
    expect(listing.headers()['strict-transport-security']).toBe('max-age=31536000');
    const html = await listing.text();
    expect(html).toContain('<meta name="robots" content="index, follow"/>');
    expect(html).toContain(`<link rel="canonical" href="https://shweeain.example/en/listings/${listingId(1)}"/>`);
    expect(await (await request.get(`${INDEXABLE}/en/search?station=101`)).text()).toContain('<meta name="robots" content="noindex, follow"/>');
    expect(await (await request.get(`${INDEXABLE}/my/mrt/synthetic-garden-sn2`)).text()).toContain('<meta name="robots" content="index, follow"/>');
  });

  test('a listing removed after it was cached disappears once the cache time has passed (FR-WEB-03)', async ({ request }) => {
    const url = `${INDEXABLE}/en/listings/${listingId(7)}`;
    expect((await request.get(url)).status()).toBe(200);
    await request.post(`http://127.0.0.1:5199/__remove/${listingId(7)}`);
    // Cached for SHWEEAIN_CACHE_SECONDS (2 s on this server); never served stale after that.
    await new Promise((r) => setTimeout(r, 2500));
    for (let i = 0; i < 2; i++) {
      const response = await request.get(url);
      expect(response.status()).toBe(404);
      expect(await response.text()).toContain('<meta name="robots" content="noindex');
    }
  });

  test('a removed listing is still 404 with noindex', async ({ request }) => {
    const gone = await request.get(`${INDEXABLE}/en/listings/00000000-0000-7000-8000-000000000900`);
    expect(gone.status()).toBe(404);
    expect(await gone.text()).toContain('<meta name="robots" content="noindex');
  });

  test('sitemap index, pages and listings', async ({ request }) => {
    const index = await (await request.get(`${INDEXABLE}/sitemap.xml`)).text();
    expect(index).toContain('<loc>https://shweeain.example/sitemaps/pages.xml</loc>');
    expect(index).toContain('<loc>https://shweeain.example/sitemaps/listings-0.xml</loc>');
    expect(index).not.toContain('listings-1.xml');

    const pages = await (await request.get(`${INDEXABLE}/sitemaps/pages.xml`)).text();
    for (const loc of ['/my', '/en', '/en/mrt', '/en/account-deletion', '/en/privacy', '/en/terms', '/my/mrt/synthetic-harbourside', '/en/mrt/synthetic-garden-se2']) {
      expect(pages).toContain(`<loc>https://shweeain.example${loc}</loc>`);
    }
    expect(pages).toContain('hreflang="x-default" href="https://shweeain.example/"');

    const listings = await request.get(`${INDEXABLE}/sitemaps/listings-0.xml`);
    expect(listings.headers()['content-type']).toContain('application/xml');
    const xml = await listings.text();
    expect(xml.match(/<url>/g)).toHaveLength(50);
    expect(xml).toContain(`<loc>https://shweeain.example/en/listings/${listingId(25)}</loc><lastmod>2026-12-01T00:00:00.000Z</lastmod>`);
    expect(xml).not.toContain('000000000900');
    expect((await request.get(`${INDEXABLE}/sitemaps/listings-3.xml`)).status()).toBe(404);
    expect((await request.get(`${INDEXABLE}/sitemaps/listings-999999.xml`)).status()).toBe(404);
    expect((await request.get(`${INDEXABLE}/sitemaps/other.xml`)).status()).toBe(404);
  });
});
