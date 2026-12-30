import { apiCalls, expect, FEEDBACK, PORTAL, signIn, test } from './fixtures';

test('reads feedback from the website and marks it as done', async ({ watched: page }) => {
  await signIn(page);
  await expect(page.getByText('New feedback', { exact: true })).toBeVisible();
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Feedback' }).click();
  await page.getByRole('link', { name: 'Next page' }).click();
  await expect(page.getByRole('link', { name: 'Synthetic: show the lift.' })).toBeVisible();
  await page.getByRole('link', { name: 'First page' }).click();
  await page.locator(`a[href="/feedback/${FEEDBACK}"]`).click();
  await expect(page.getByRole('blockquote')).toHaveText(/<b>မြေပုံ မပေါ်ပါ။<\/b>/); // shown as text, never as HTML
  await expect(page.getByRole('link', { name: 'someone@example.test' })).toBeVisible();
  const picture = page.getByRole('img', { name: 'Screenshot sent with this feedback' });
  expect(await picture.evaluate((img: HTMLImageElement) => img.decode().then(() => img.naturalWidth))).toBeGreaterThan(0);
  await page.getByRole('button', { name: 'Mark as done' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Feedback marked as done.');
  await expect(page.locator(`a[href="/feedback/${FEEDBACK}"]`)).toHaveCount(0);
  expect((await apiCalls(page)).filter((c) => c.method === 'POST').map((c) => c.path)).toEqual([`/admin/v1/feedback/${FEEDBACK}/done`]);
  await page.goto('/feedback?status=done');
  await page.locator(`a[href="/feedback/${FEEDBACK}"]`).click();
  await expect(page.getByText('Done by')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Mark as done' })).toHaveCount(0);
});

test('a screenshot is not shown without signing in, and a form without the token changes nothing', async ({ watched: page, playwright }) => {
  const stranger = await playwright.request.newContext();
  expect((await stranger.get(`${PORTAL}/feedback-screenshots/${FEEDBACK}`, { maxRedirects: 0 })).status()).not.toBe(200);
  await stranger.dispose();
  await signIn(page, `/feedback/${FEEDBACK}`);
  expect((await page.request.post(`/feedback/${FEEDBACK}/done`, { form: {}, headers: { Origin: PORTAL }, maxRedirects: 0 })).status()).toBe(403);
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);
});
