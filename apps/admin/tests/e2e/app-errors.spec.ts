import { expect, signIn, test } from './fixtures';

test('lists where the app failed, with the trace for the developer', async ({ watched: page }) => {
  await signIn(page);
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'App errors' }).click();
  const row = page.getByRole('row').filter({ hasText: 'Android 30' });
  await expect(row).toContainText('/search/listing/:id');
  await expect(row.getByRole('cell', { name: '7', exact: true })).toBeVisible();
  await expect(row.locator('pre')).toBeHidden();
  await row.getByText('For the developer').click();
  await expect(row.locator('pre')).toContainText('_kDartIsolateSnapshotInstructions+0x1e2b10');
  await expect(page.getByRole('row').filter({ hasText: 'iPhone 6' })).toContainText('Answer of the server not understood');
});
