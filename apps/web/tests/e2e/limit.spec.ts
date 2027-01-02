import type { APIRequestContext } from '@playwright/test';
import { expect, INDEXABLE, photoId, test } from './fixtures';

// As in playwright.config.ts.
const PAGES = 200;
const BACKGROUND = 300;
const from = (address: string, extra: Record<string, string> = {}) => ({ headers: { 'X-Forwarded-For': address, ...extra }, maxRedirects: 0 });

/** Asks until refused; more than twice the limit is enough even when a new minute starts on the way. */
async function exhaust(request: APIRequestContext, url: string, options: ReturnType<typeof from>, limit: number) {
  for (let asked = 0; asked <= 2 * limit + 25; asked += 25) {
    const answers = await Promise.all(Array.from({ length: 25 }, () => request.get(url, options)));
    const refused = answers.find((a) => a.status() === 429);
    if (refused) return refused;
  }
  throw new Error('never refused');
}

test.describe('limit in front of the site', () => {
  test('a visitor over the limit gets a page to wait on, others and photos are not affected', async ({ request, browser }) => {
    const refused = await exhaust(request, `${INDEXABLE}/`, from('203.0.113.31'), PAGES);
    expect(Number(refused.headers()['retry-after'])).toBeGreaterThan(0);
    expect(refused.headers()['cache-control']).toBe('no-store');
    expect(refused.headers()['x-content-type-options']).toBe('nosniff');
    expect(refused.headers()['strict-transport-security']).toBeTruthy();

    // The same visitor's next page, whichever minute it is.
    const page = await exhaust(request, `${INDEXABLE}/my/search`, from('203.0.113.31'), PAGES);
    const html = await page.text();
    expect(html).toContain('ခဏစောင့်ပေးပါ');
    expect((await request.get(`${INDEXABLE}/en`, from('203.0.113.32'))).status()).toBe(200);
    expect((await request.get(`${INDEXABLE}/robots.txt`, from('203.0.113.31'))).status()).toBe(200);
    expect((await request.get(`${INDEXABLE}/photos/${photoId(1)}/thumb`, from('203.0.113.31'))).status()).toBe(200);

    // Shown as sent, with its policy (without https here): the styles must be allowed.
    const shown = await browser.newPage();
    const policy = (page.headers()['content-security-policy'] ?? '').replace('; upgrade-insecure-requests', '');
    const problems: string[] = [];
    shown.on('console', (m) => m.type() === 'error' && /Content Security Policy|Refused to/i.test(m.text()) && problems.push(m.text()));
    await shown.route('**/*', (route) => route.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', headers: { 'Content-Security-Policy': policy }, body: html }));
    await shown.goto('http://localhost:3100/my/search');
    await expect(shown.getByRole('link')).toHaveCSS('min-height', '44px');
    expect(problems).toEqual([]);
    await shown.close();
  });

  test('background requests have a limit of their own and get no page', async ({ request }) => {
    const refused = await exhaust(request, `${INDEXABLE}/`, from('203.0.113.33', { 'Sec-Fetch-Dest': 'empty' }), BACKGROUND);
    expect(await refused.text()).toBe('');
    expect((await request.get(`${INDEXABLE}/en`, from('203.0.113.33'))).status()).toBe(200);
  });

  test('long lists of links load nothing ahead, and links still work when loading ahead is refused', async ({ page }) => {
    const ahead: string[] = [];
    // What the site answers over the limit.
    await page.route((url) => url.searchParams.has('_rsc'), (route) => {
      ahead.push(new URL(route.request().url()).pathname);
      return route.fulfill({ status: 429, headers: { 'Retry-After': '30' }, body: '' });
    });
    await page.goto('/en/mrt');
    await expect.poll(() => ahead.length).toBeGreaterThan(0);
    expect(ahead.filter((p) => p.startsWith('/en/mrt/'))).toEqual([]);
    await page.locator('.station-grid a').first().click();
    await expect(page).toHaveURL(/\/en\/mrt\/synthetic-/);
    await page.locator('.site-nav a[href="/en/search"]').click();
    await expect(page).toHaveURL(/\/en\/search/);
    expect(ahead.filter((p) => p.includes('/listings/'))).toEqual([]);
    await expect(page.locator('.results')).toBeVisible();
  });
});
