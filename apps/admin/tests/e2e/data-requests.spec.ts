import { apiCalls, expect, signIn, test, USER } from './fixtures';

test('finds an account by email and sends a suspended member the link to their data', async ({ watched: page }) => {
  await signIn(page, '/users');
  const find = async (email: string) => {
    await page.getByLabel('Email address').fill(email);
    await page.getByRole('button', { name: 'Find by email' }).click();
  };
  await find('two@example.test, three@example.test');
  await expect(page.locator('main').getByRole('alert')).toContainText('Enter one email address');
  await find('nobody@example.test');
  await expect(page.locator('main').getByRole('alert')).toContainText('No such account');
  await find('Member@example.test');
  await expect(page).toHaveURL(new RegExp(`/users/${USER}$`)); // the address is in no page address
  await expect(page.locator('main').getByRole('status')).toContainText('Account found.');

  // Everybody else signs in to the app.
  await expect(page.getByRole('heading', { name: 'Data request' })).toHaveCount(0);
  await page.getByRole('link', { name: 'Suspend account' }).click();
  await page.getByLabel('Reason').selectOption('scam');
  await page.getByLabel(/I have checked the evidence/).check();
  await page.getByRole('button', { name: 'Suspend' }).click();
  await page.getByRole('button', { name: 'Send the link' }).click();
  await expect(page.locator('main').getByRole('status')).toContainText('The link was sent to the email address of the account. It works until 30 Dec 2026');
  await page.getByRole('button', { name: 'Send the link' }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('A link was sent a few minutes ago.');

  const calls = (await apiCalls(page)).filter((c) => c.method === 'POST');
  expect(calls.filter((c) => c.path === '/admin/v1/users/find').map((c) => c.body)).toEqual([{ email: 'nobody@example.test' }, { email: 'Member@example.test' }]);
  expect(calls.filter((c) => c.path === `/admin/v1/users/${USER}/data-link`)).toHaveLength(2);
});
