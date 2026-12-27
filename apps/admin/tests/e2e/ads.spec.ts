import { apiCalls, expect, LISTING, LISTING_PAUSED, signIn, test, USER, WANTED } from './fixtures';

// K-202: from a published ad to the page where it is removed, without knowing its ID.

test('a published ad is found, opened and removed', async ({ watched: page }) => {
  await signIn(page);
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Find ads' }).click();
  await expect(page.getByRole('heading', { name: 'Find ads' })).toBeVisible();
  // Newest first, and only published ones: not those waiting for review.
  await expect(page.locator('tbody tr')).toHaveCount(2);
  await expect(page.locator('tbody .state')).toHaveText(['Paused', 'Active']);

  await page.locator('tbody tr').first().getByRole('link').first().click();
  await expect(page).toHaveURL(new RegExp(`/listings/${LISTING_PAUSED}$`));
  await page.locator('#remove-reason').selectOption('misleading');
  await page.getByRole('button', { name: 'Remove' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Removed.');

  await page.goto('/ads');
  await expect(page.locator('tbody tr')).toHaveCount(1);
});

test('search takes words, a pasted link and an account; pages keep the filters', async ({ watched: page }) => {
  await signIn(page, '/ads');
  await page.getByLabel('Search', { exact: true }).fill(`https://example.test/en/listings/${LISTING}`);
  await page.getByRole('button', { name: 'Search' }).click();
  await expect(page.locator('tbody .state')).toHaveText(['Waiting for review']);

  await page.getByLabel('Search', { exact: true }).fill(USER);
  await page.getByLabel('State').selectOption('pending_review');
  await page.getByRole('button', { name: 'Search' }).click();
  await expect(page.locator('tbody tr')).toHaveCount(2);

  await page.getByLabel('Search', { exact: true }).fill('');
  await page.getByRole('button', { name: 'Search' }).click();
  await page.getByRole('link', { name: 'Next page' }).click();
  await expect(page.locator('tbody tr')).toHaveCount(1);
  await expect(page).toHaveURL(/state=pending_review/);
  await page.getByRole('link', { name: 'First page' }).click();
  await expect(page.locator('tbody tr')).toHaveCount(2);

  await page.getByLabel('Search', { exact: true }).fill('no such words');
  await page.getByRole('button', { name: 'Search' }).click();
  await expect(page.getByText('No ads match.')).toBeVisible();
  await page.getByRole('link', { name: 'Clear filters' }).click();
  await expect(page.locator('tbody .state')).toHaveText(['Paused', 'Active']);
});

test('Room Wanted ads are found too, and a state that does not fit is ignored', async ({ watched: page }) => {
  await signIn(page, '/ads?kind=wanted&state=pending_review&q=seeker');
  await page.locator('tbody').getByRole('link').first().click();
  await expect(page).toHaveURL(new RegExp(`/wanted/${WANTED}$`));

  await page.goto('/ads?kind=wanted&state=rented&cursor=bad');
  await expect(page.getByRole('heading', { name: 'Find ads' })).toBeVisible();
  const last = (await apiCalls(page)).filter((c) => c.path === '/admin/v1/wanted').at(-1);
  expect(last?.query ?? '').not.toMatch(/state|cursor/);
});
