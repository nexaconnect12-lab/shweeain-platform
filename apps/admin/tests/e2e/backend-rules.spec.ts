import { expect, OIDC, PORTAL, signIn, STAFF, SUSPENDED_ADMIN, test } from './fixtures';

test('a suspended administrator sees why every admin call is refused', async ({ watched: page }) => {
  await page.request.post(`${OIDC}/__next`, { data: { sub: SUSPENDED_ADMIN } });
  await page.goto('/');
  await expect(page).toHaveURL(`${PORTAL}/no-access?reason=suspended`);
  await expect(page.getByRole('heading', { name: 'Your account is suspended' })).toBeVisible();
});

test('suspending a staff account explains that a super admin is needed', async ({ watched: page }) => {
  await signIn(page, `/users/${STAFF}/suspend`);
  await page.getByLabel('Reason').selectOption('other');
  await page.getByLabel(/I have checked the evidence/).check();
  await page.getByRole('button', { name: 'Suspend' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('This account belongs to staff. Only a super administrator can do this.');
});

test('verifying the audit chain a third time in a minute shows the limit', async ({ watched: page }) => {
  await signIn(page, '/audit');
  for (let i = 0; i < 2; i += 1) {
    await page.getByRole('button', { name: 'Verify chain' }).click();
    await expect(page.locator('main').getByRole('status')).toContainText('The audit chain is intact');
  }

  await page.getByRole('button', { name: 'Verify chain' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('The chain can be verified twice a minute. Wait a minute and try again.');
});
