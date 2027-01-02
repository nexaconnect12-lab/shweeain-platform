import { expect, listingId, openAll, test } from './fixtures';

const ALL_FILTERS =
  '/my/search?area=2&room=master&bathroom=attached&furnishing=full&bed=queen&people=2&couples=1&cooking=light&smoking=not_allowed&ownerStaying=no&advertiser=owner&photos=1';

// Runs on desktop and on a phone-sized screen.
for (const path of ['/my', '/my/search?station=101', '/my/search?amenity=1', '/my/search?postal=560123', ALL_FILTERS, `/my/listings/${listingId(4)}`, `/my/listings/${listingId(3)}`, '/my/mrt', '/my/account-deletion', 'http://localhost:3101/my', 'http://localhost:3101/my/help', 'http://localhost:3101/my/feedback?error=x', 'http://localhost:3101/my/privacy', 'http://localhost:3101/my/terms', '/en/mrt/synthetic-harbourside']) {
  test(`no sideways scrolling on ${path}`, async ({ watched: page }) => {
    await page.goto(path);
    await openAll(page);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow).toBeLessThanOrEqual(0);
  });
}

for (const path of ['/my', '/my/search?station=101', '/my/search?amenity=1', '/my/search?postal=560123', ALL_FILTERS, `/my/listings/${listingId(3)}`, '/my/mrt', '/my/account-deletion', 'http://localhost:3101/my', 'http://localhost:3101/my/help', 'http://localhost:3101/my/feedback?error=x', 'http://localhost:3101/my/privacy', 'http://localhost:3101/my/terms']) {
  test(`double text size on a 640 px window does not scroll sideways on ${path} (WCAG 1.4.4, 1.4.10)`, async ({ watched: page }) => {
    await page.setViewportSize({ width: 640, height: 800 });
    await page.goto(path);
    await openAll(page);
    const width = await page.evaluate(() => {
      document.documentElement.style.fontSize = '200%';
      return document.documentElement.scrollWidth;
    });
    expect(width).toBeLessThanOrEqual(640);
  });
}

for (const [path, band] of [['/my', '.hero'], ['/en/search', '.search-top']] as const) {
  test(`on a wide window the coloured top is as wide as the content on ${path}`, async ({ watched: page }) => {
    await page.setViewportSize({ width: 1600, height: 800 });
    await page.goto(path);
    const main = (await page.locator('main .container').first().boundingBox())!;
    expect(main.width).toBeLessThan(1100);
    for (const part of ['.site-header', band]) {
      const box = (await page.locator(part).boundingBox())!;
      expect([box.x, box.width]).toEqual([main.x, main.width]);
    }
  });
}

test('the share button copies the link where there is no share sheet', async ({ watched: page, context, browserName }) => {
  test.skip(browserName !== 'chromium');
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  await page.goto(`/en/listings/${listingId(4)}`);
  await page.evaluate(() => Object.defineProperty(navigator, 'share', { value: undefined }));
  await page.getByRole('button', { name: 'Share' }).click();
  await expect(page.getByRole('status')).toContainText('Link copied');
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(`http://localhost:3100/en/listings/${listingId(4)}`);
});

test('an English page loads the Myanmar font only when it shows Myanmar text', async ({ watched: page }) => {
  const fonts: string[] = [];
  page.on('request', (r) => {
    if (r.resourceType() === 'font') fonts.push(r.url());
  });
  await page.goto('/en');
  await page.waitForLoadState('networkidle');
  await expect(page.getByRole('link', { name: 'မြန်မာ' })).toBeVisible();
  expect(fonts).toEqual([]);
  await page.getByRole('link', { name: 'မြန်မာ' }).click();
  await expect(page).toHaveURL(/\/my$/);
  await expect.poll(() => fonts.length).toBeGreaterThan(0);
});
