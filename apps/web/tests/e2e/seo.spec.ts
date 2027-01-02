import { expect, GONE_ID, INDEXABLE, listingId, test } from './fixtures';

test.describe('before go-live (no production address)', () => {
  test('everything says noindex and robots.txt disallows all', async ({ request }) => {
    const robots = await request.get('/robots.txt');
    expect(await robots.text()).toMatch(/\n\nUser-agent: \*\nDisallow: \/\n$/);
    for (const path of ['/en', `/en/listings/${listingId(1)}`, '/en/mrt/synthetic-harbourside', '/sitemap.xml']) {
      const response = await request.get(path);
      expect(response.headers()['x-robots-tag'], path).toBe('noindex, nofollow');
    }

    expect(await (await request.get('/en/mrt')).text()).toContain('<meta name="robots" content="noindex, nofollow"/>');
  });

  test('a shared page has a picture, the site name and a large card', async ({ request }) => {
    const listing = await (await request.get(`/en/listings/${listingId(3)}`)).text();
    const image = /<meta property="og:image" content="([^"]+)"/.exec(listing)?.[1] ?? '';
    expect(image).toMatch(new RegExp(`/previews/en/${listingId(3)}\\.jpg\\?v=803-per_room-`));
    expect(listing).toContain('<meta property="og:site_name" content="TohEain"/>');
    expect(listing).toContain('<meta name="twitter:card" content="summary_large_image"/>');
    expect(await (await request.get('/my/mrt')).text()).toMatch(/og:image" content="[^"]+\/previews\/my\/site\.jpg"/);

    const { pathname, search } = new URL(image);
    for (const path of [pathname + search, `/previews/my/${listingId(1)}.jpg`, '/previews/my/site.jpg']) {
      const picture = await request.get(path);
      expect(picture.status(), path).toBe(200);
      expect(picture.headers(), path).toMatchObject({ 'content-type': 'image/jpeg', 'cache-control': 'public, max-age=300' });
      expect((await picture.body()).length, path).toBeGreaterThan(5_000);
    }

    // No picture of an ad that is gone, has no price basis, or was never one.
    for (const path of [`/previews/en/${GONE_ID}.jpg`, '/previews/en/nothing.jpg', '/previews/xx/site.jpg', `/previews/en/${listingId(3)}.png`]) {
      const response = await request.get(path);
      expect(response.status(), path).toBe(404);
      expect(response.headers()['cache-control'], path).toContain('no-store');
    }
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

  test('the page of an ended ad offers other rooms in its area, and nothing of the ad', async ({ page }) => {
    await page.goto(`${INDEXABLE}/en/listings/00000000-0000-7000-8000-000000000900`);
    await expect(page).toHaveTitle(/This room is no longer available/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('This room is no longer available');
    await expect(page.getByRole('heading', { name: 'Other rooms in Harbour Town' })).toBeVisible();
    await expect(page.locator('.results .card').first()).toBeVisible();
    await expect(page.getByText('Available now')).toHaveCount(1);
    await page.getByRole('link', { name: 'All rooms in Harbour Town' }).click();
    await expect(page).toHaveURL(/\/en\/search\?area=3$/);
    // A visitor cannot name another page than the one they ask for.
    const hidden = await page.request.get(`${INDEXABLE}/my/listings/00000000-0000-7000-8000-000000000901`, { headers: { 'x-pathname': '/en/listings/00000000-0000-7000-8000-000000000900' } });
    expect(await hidden.text()).toContain('အခန်း မတွေ့ပါ');
  });

  test('sitemap index, pages and listings', async ({ request }) => {
    const index = await (await request.get(`${INDEXABLE}/sitemap.xml`)).text();
    expect(index).toContain('<loc>https://shweeain.example/sitemaps/pages.xml</loc>');
    expect(index).toContain('<loc>https://shweeain.example/sitemaps/listings-0.xml</loc>');
    expect(index).not.toContain('listings-1.xml');

    const pages = await (await request.get(`${INDEXABLE}/sitemaps/pages.xml`)).text();
    for (const loc of ['/my', '/en', '/en/mrt', '/en/account-deletion', '/en/help', '/en/feedback', '/en/privacy', '/en/terms', '/my/mrt/synthetic-harbourside', '/en/mrt/synthetic-garden-se2']) {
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
