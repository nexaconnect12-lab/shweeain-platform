import { apiCalls, expect, OIDC, signIn, test, VIEWER } from './fixtures';

test('an administrator reads the statistics and picks a month', async ({ watched: page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Statistics' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Statistics');
  const tile = (name: string) => page.getByRole('main').getByRole('listitem').filter({ hasText: name });
  await expect(tile('Searches that found nothing')).toContainText('fewer than 10');
  await expect(tile('New room ads')).toContainText('4');

  // A small day is never shown as a number, or as 0.
  const row = (day: string) => page.getByRole('table', { name: 'Per day' }).getByRole('row').filter({ hasText: day });
  await expect(row('24 Dec 2026').getByRole('cell')).toHaveText(['1,204', '4', '1', '1', '2']);
  await expect(row('23 Dec 2026').getByRole('cell').first()).toHaveText('fewer than 10');
  // Before counting began there is no number, not a small one.
  await expect(row('22 Dec 2026').getByRole('cell').first()).toHaveText('not counted yet');
  await expect(page.getByText('Searches are counted from 23 Dec 2026.')).toBeVisible();

  await expect(page.getByRole('table', { name: 'MRT stations' }).getByRole('row').nth(1)).toHaveText(/Alder\s*820/);
  await expect(page.getByText('No place had 10 or more searches.')).toHaveCount(2);
  await expect(page.getByRole('table', { name: 'Reports by reason' }).getByRole('row').nth(1)).toHaveText(/Scam.*2/);

  await page.getByLabel('Period').selectOption({ label: 'November 2026' });
  await page.getByRole('button', { name: 'Show' }).click();
  await expect(page).toHaveURL(/\/statistics\?period=2026-11$/);
  await expect(page.getByLabel('Period')).toHaveValue('2026-11');
  await expect(tile('Searches that found nothing')).toContainText('not counted yet');
  await expect(page.getByRole('table', { name: 'Per day' }).getByRole('row').nth(1).getByRole('cell').first()).toHaveText('not counted yet');
  expect((await apiCalls(page)).filter((c) => c.path === '/admin/v1/statistics').map((c) => c.query)).toEqual(['?period=30d', '?period=2026-11']);
});

test('without the search service the other numbers are still shown', async ({ watched: page }) => {
  await signIn(page, '/statistics?period=2026-10');
  await expect(page.locator('main').getByRole('alert')).toHaveText('The search counts are not available right now. The other numbers are complete.');
  await expect(page.getByRole('main').getByRole('listitem').filter({ hasText: 'New room ads' })).toContainText('4');
});

test('staff without the right do not see the statistics', async ({ watched: page }) => {
  await page.request.post(`${OIDC}/__next`, { data: { sub: VIEWER } });
  await signIn(page);
  await expect(page.getByRole('link', { name: 'Statistics' })).toHaveCount(0);
  await page.goto('/statistics');
  await expect(page.locator('main').getByRole('alert')).toHaveText('You do not have permission to see this page.');
});
