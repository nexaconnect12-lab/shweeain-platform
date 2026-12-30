import { expect, INDEXABLE, test } from './fixtures';

for (const path of ['/en', '/en/search', '/en/search?sort=latest']) {
  test(`our banner invites to post a room on ${path}, after the rooms`, async ({ watched: page }) => {
    await page.goto(INDEXABLE + path);
    const banner = page.locator('.post-banner');
    await expect(banner).toHaveCount(1);
    await expect(banner).toContainText('Have a room to rent? Post it free in the TohEain app.');
    const last = await page.getByRole('article').last().boundingBox();
    expect((await banner.boundingBox())!.y).toBeGreaterThanOrEqual(last!.y + last!.height);
    await banner.getByRole('link', { name: 'How to post' }).click();
    await expect(page).toHaveURL(/\/en\/help#post$/);
    await expect(page.getByRole('main').getByRole('heading', { name: 'Post a room' })).toBeInViewport();
  });
}

test('no banner without a help page', async ({ request }) => {
  expect(await (await request.get('/en')).text()).not.toContain('post-banner');
});
