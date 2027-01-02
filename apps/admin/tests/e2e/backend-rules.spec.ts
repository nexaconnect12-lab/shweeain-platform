import { API, apiCalls, CASE_LISTING, CASE_OWN, csrfToken, expect, LISTING, LISTING_PAUSED, OIDC, PHOTO_HIDDEN, PHOTOS, PORTAL, signIn, STAFF, SUSPENDED_ADMIN, test, USER, USER_IDP_FAILS } from './fixtures';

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

test('a moderator sees the photos before deciding, whole and in order, and can open one larger', async ({ watched: page }) => {
  await signIn(page, `/listings/${LISTING}`);
  const photos = page.locator('.photos img');
  await expect(photos).toHaveCount(2);
  for (let i = 0; i < 2; i += 1) {
    await expect(photos.nth(i)).toHaveAttribute('src', `/photos/${PHOTOS[i]}/medium`);
    // Really decoded, not only present.
    await expect.poll(() => photos.nth(i).evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth)).toBeGreaterThan(0);
  }

  const headings = await page.getByRole('heading', { level: 2 }).allTextContents();
  expect(headings.indexOf('Photos (2)')).toBeGreaterThanOrEqual(0);
  expect(headings.indexOf('Photos (2)')).toBeLessThan(headings.indexOf('Decision'));
  expect((await apiCalls(page)).filter((c) => c.path.startsWith('/media/')).every((c) => c.authorized)).toBe(true);

  const large = await page.request.get(`/photos/${PHOTOS[0]}/large`);
  expect(large.status()).toBe(200);
  expect(large.headers()).toMatchObject({ 'content-type': 'image/jpeg', 'cache-control': 'no-store', 'x-content-type-options': 'nosniff' });
});

test('a moderator removes one photo with a reason; the ad and its other photo stay', async ({ watched: page }) => {
  await signIn(page, `/listings/${LISTING}`);
  await page.getByRole('link', { name: 'Remove photo 1 of 2' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Remove a photo');
  await expect(page.getByRole('img', { name: 'Photo 1 of 2' })).toHaveAttribute('src', `/photos/${PHOTOS[0]}/medium`);
  await page.getByLabel('Reason').selectOption('prohibited');
  await page.getByRole('button', { name: 'Remove photo' }).click();

  await expect(page).toHaveURL(new RegExp(`/listings/${LISTING}$`));
  await expect(page.locator('main').getByRole('status')).toHaveText('Photo removed.');
  await expect(page.locator('.photos img')).toHaveCount(1);
  await expect(page.locator('.photos img')).toHaveAttribute('src', `/photos/${PHOTOS[1]}/medium`);

  // The page of a photo that is gone (a second tab, the back button) does not exist any more.
  expect((await page.request.get(`/listings/${LISTING}/photos/${PHOTOS[0]}`)).status()).toBe(404);
});

test('photos need a session, and an ad that is not live says why it shows none', async ({ watched: page }) => {
  expect((await page.request.get(`/photos/${PHOTOS[0]}/medium`)).status()).toBe(401);
  expect((await page.request.get(`/_next/image?url=${encodeURIComponent('/icon.svg')}&w=640&q=75`)).status()).toBe(404);
  expect((await apiCalls(page)).filter((c) => c.path.startsWith('/media/'))).toEqual([]);

  await signIn(page, `/listings/${LISTING_PAUSED}`);
  await expect(page.getByText('The photos can be shown only while the ad is live or waiting for review.')).toBeVisible();
  await expect(page.locator('.photos img')).toHaveCount(0);
  expect((await page.request.get(`/photos/${PHOTO_HIDDEN}/medium`)).status()).toBe(404);
});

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
  await expect(page.locator('#dismiss-note')).toHaveValue('Synthetic\u0007note');
  await expect(page.locator('#resolve-note')).toHaveValue(''); // only the form that was sent
  await page.reload();
  await expect(page.locator('#dismiss-note')).toHaveValue('');
});

test('a refused suspension comes back with its reason and note, without the confirmation', async ({ watched: page }) => {
  await signIn(page, `/users/${USER}/suspend`);
  await page.locator('form.decision').evaluate((f: HTMLFormElement) => (f.noValidate = true));
  await page.getByLabel(/^Reason/).selectOption('fake_listings');
  await page.locator('#suspend-note').fill('Synthetic note');
  await page.locator('form.decision').getByRole('button').click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('Tick the confirmation box to suspend the account.');
  await expect(page).toHaveURL(`${PORTAL}/users/${USER}/suspend`);
  await expect(page.getByLabel(/^Reason/)).toHaveValue('fake_listings');
  await expect(page.locator('#suspend-note')).toHaveValue('Synthetic note');
  await expect(page.locator('#confirm')).not.toBeChecked();
});
