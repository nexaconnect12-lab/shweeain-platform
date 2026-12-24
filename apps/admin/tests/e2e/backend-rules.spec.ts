import { API, apiCalls, CASE_LISTING, CASE_OWN, csrfToken, expect, LISTING_PAUSED, OIDC, PORTAL, signIn, STAFF, SUSPENDED_ADMIN, test, USER_IDP_FAILS } from './fixtures';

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

// K-149: refusals and paths the fake API now models.

test('a paused listing can be removed', async ({ watched: page }) => {
  await signIn(page, `/listings/${LISTING_PAUSED}`);
  await page.locator('#remove-reason').selectOption('already_rented');
  await page.getByRole('button', { name: 'Remove' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Removed.');
  const remove = (await apiCalls(page)).find((c) => c.path === `/admin/v1/listings/${LISTING_PAUSED}/remove`);
  expect(remove?.body).toEqual({ reason: 'already_rented', note: null });
});

test('the audit log pages back with nextBefore', async ({ watched: page }) => {
  await page.request.post(`${API}/__seed-audit`, { data: { count: 30 } });
  await signIn(page, '/audit');
  await expect(page.locator('tbody tr')).toHaveCount(20);
  await expect(page.getByRole('cell', { name: '30', exact: true })).toBeVisible();
  await page.getByRole('link', { name: 'Older entries' }).click();
  await expect(page).toHaveURL(`${PORTAL}/audit?before=11`);
  await expect(page.locator('tbody tr')).toHaveCount(10);
  await expect(page.getByRole('cell', { name: '10', exact: true })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Older entries' })).toHaveCount(0);
  await page.getByRole('link', { name: 'First page' }).click();
  await expect(page.locator('tbody tr')).toHaveCount(20);
});

test('a case about one’s own account explains admin.own_case', async ({ watched: page }) => {
  await signIn(page, `/reports/${CASE_OWN}`);
  await page.getByRole('button', { name: 'Dismiss' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('You cannot handle this case: it is about your own account or content, or you filed one of its reports.');
});

test('a suspension the identity provider did not apply shows the API message and offers to apply it again', async ({ watched: page }) => {
  await signIn(page, `/users/${USER_IDP_FAILS}/suspend`);
  await page.getByLabel('Reason').selectOption('spam');
  await page.getByLabel(/I have checked the evidence/).check();
  await page.getByRole('button', { name: 'Suspend' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('The suspension was recorded, but the identity provider did not respond. Apply the suspension again.');
  await expect(page.getByRole('button', { name: 'Apply the suspension again' })).toBeVisible();
});

test('a stale page link (admin.invalid_cursor) says to start from the first page', async ({ watched: page }) => {
  await signIn(page, '/reports?status=open&cursor=stale-cursor');
  await expect(page.locator('main').getByRole('alert')).toHaveText('The page link is no longer valid. Start from the first page.');
  await expect(page.getByRole('link', { name: 'First page' })).toBeVisible();
});

test('a note the API refuses (admin.note_invalid_characters) is explained', async ({ watched: page }) => {
  await signIn(page, `/reports/${CASE_LISTING}`);
  const response = await page.request.post(`/reports/${CASE_LISTING}/decide`, {
    form: { decision: 'dismiss', note: 'Synthetic\u0007note', csrf: await csrfToken(page) },
    headers: { Origin: PORTAL },
    maxRedirects: 0,
  });
  expect(response.status()).toBe(303);
  await page.reload();
  await expect(page.locator('main').getByRole('alert')).toHaveText('The note contains unsupported characters.');
});
