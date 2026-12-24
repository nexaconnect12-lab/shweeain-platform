import { expect, listingId, test } from './fixtures';

// Runs on desktop and on a phone-sized screen.
for (const path of ['/my', '/my/search?station=101', `/my/listings/${listingId(4)}`, `/my/listings/${listingId(3)}`, '/my/mrt', '/my/account-deletion', '/en/mrt/synthetic-harbourside']) {
  test(`no sideways scrolling on ${path}`, async ({ watched: page }) => {
    await page.goto(path);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow).toBeLessThanOrEqual(0);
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
