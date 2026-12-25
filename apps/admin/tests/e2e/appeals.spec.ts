import { apiCalls, APPEAL, APPEAL_SAME_DECIDER, csrfToken, expect, PORTAL, signIn, test, USER } from './fixtures';

test('answers an appeal about a removed ad', async ({ watched: page }) => {
  await signIn(page);
  await expect(page.getByText('Overdue appeals')).toBeVisible();
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Appeals' }).click();
  await expect(page.getByRole('cell', { name: 'Removed listing' })).toBeVisible();
  await page.getByRole('link', { name: 'Next page' }).click();
  await expect(page.getByRole('cell', { name: 'Removed Room Wanted ad' })).toBeVisible();
  await page.getByRole('link', { name: 'First page' }).click();
  await page.locator(`a[href="/appeals/${APPEAL}"]`).click();
  await expect(page.getByText('Synthetic appeal: this is my own flat.')).toBeVisible();
  await expect(page.getByText('In the app')).toBeVisible();
  await page.locator('#accept-note').fill('Synthetic check');
  await page.getByRole('button', { name: 'Accept the appeal' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Appeal accepted.');
  await expect(page.getByRole('button', { name: 'Accept the appeal' })).toHaveCount(0);
  await expect(page.getByText('Synthetic check')).toBeVisible();
  expect((await apiCalls(page)).filter((c) => c.method === 'POST').map((c) => [c.path, c.body])).toEqual([[`/admin/v1/appeals/${APPEAL}/accept`, { note: 'Synthetic check' }]]);

  await page.goto('/appeals?status=accepted');
  await expect(page.locator(`a[href="/appeals/${APPEAL}"]`)).toBeVisible();
  await page.goto('/appeals?status=declined');
  await expect(page.getByText('No appeals here.')).toBeVisible();
});

test('the person who removed the ad cannot answer the appeal', async ({ watched: page }) => {
  await signIn(page, `/appeals/${APPEAL_SAME_DECIDER}`);
  await expect(page.getByText('Somebody else has to answer it.')).toBeVisible();
  await expect(page.getByRole('button', { name: /the appeal$/ })).toHaveCount(0);

  // A form sent anyway is refused by the API; one without the token never reaches it.
  const send = (form: Record<string, string>) => page.request.post(`/appeals/${APPEAL_SAME_DECIDER}/decide`, { form, headers: { Origin: PORTAL }, maxRedirects: 0 });
  expect((await send({ decision: 'accept' })).status()).toBe(403);
  const csrf = await csrfToken(page);
  expect((await send({ decision: 'delete', csrf })).status()).toBe(303);
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);
  expect((await send({ decision: 'accept', csrf })).status()).toBe(303);
  await page.reload();
  await expect(page.locator('main').getByRole('alert')).toContainText('You made the decision this appeal is about.');
});

test('records an appeal a suspended member sent by email', async ({ watched: page }) => {
  await signIn(page, `/users/${USER}`);
  await expect(page.getByRole('heading', { name: 'Record an appeal sent by email' })).toHaveCount(0);
  await page.goto(`/users/${USER}/suspend`);
  await page.getByLabel('Reason').selectOption('scam');
  await page.getByLabel(/I have checked the evidence/).check();
  await page.getByRole('button', { name: 'Suspend' }).click();

  await page.getByLabel('Email received on').fill('2025-01-01');
  await page.getByLabel('What the member wrote').fill('Synthetic: my account was hacked.\nPlease look again.');
  await page.getByRole('button', { name: 'Record the appeal' }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('on or after the day of the suspension');
  await page.getByLabel('Email received on').fill('2026-12-25');
  await page.getByLabel('What the member wrote').fill('Synthetic: my account was hacked.\nPlease look again.');
  await page.getByRole('button', { name: 'Record the appeal' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Appeal recorded.');
  await expect(page.getByText('By email')).toBeVisible();
  await expect(page.getByText('Somebody else has to answer it.')).toBeVisible(); // the same person suspended the account
  const sent = (await apiCalls(page)).filter((c) => c.path === `/admin/v1/users/${USER}/appeals`).at(-1);
  expect(sent?.body).toEqual({ explanation: 'Synthetic: my account was hacked.\nPlease look again.', receivedOn: '2026-12-25' });

  // One appeal for each suspension.
  await page.goto(`/users/${USER}`);
  await expect(page.getByRole('cell', { name: 'Suspended account' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Record an appeal sent by email' })).toHaveCount(0);
});
