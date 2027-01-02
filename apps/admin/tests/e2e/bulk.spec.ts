import { apiCalls, csrfToken, expect, LISTING, LISTING_2, LISTING_OWN, LISTING_PAUSED, PORTAL, signIn, test, WANTED } from './fixtures';

test('rejects ticked listings together after a confirmation', async ({ watched: page }) => {
  await signIn(page, '/listings');
  await expect(page.getByText('tick up to 20')).toBeVisible();
  for (const id of [LISTING, LISTING_2]) await page.locator(`input[value="${id}"]`).check();
  await page.getByRole('button', { name: 'Reject ticked ads…' }).click();
  await expect(page.getByRole('heading', { name: '2 ads will be rejected' })).toBeVisible();
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);

  await page.getByLabel(/^Reason/).selectOption('duplicate');
  await page.getByLabel(/^Internal note/).fill('Synthetic note');
  await page.getByLabel(/I have checked these ads/).check();
  await page.getByRole('button', { name: 'Reject 2 ads' }).click();
  await expect(page).toHaveURL(`${PORTAL}/listings`);
  await expect(page.locator('main').getByRole('status')).toHaveText('2 ads rejected.');
  await expect(page.locator(`input[value="${LISTING}"]`)).toHaveCount(0);
  const posts = (await apiCalls(page)).filter((c) => c.method === 'POST');
  expect(posts.map((c) => [c.path, c.body])).toEqual([['/admin/v1/listings/reject', { ids: [LISTING, LISTING_2], reason: 'duplicate', note: 'Synthetic note' }]]);
});

test('an ad that cannot be rejected is reported and the others are done', async ({ watched: page }) => {
  await signIn(page, `/listings/reject?id=${LISTING}&id=${LISTING_OWN}&id=${LISTING_PAUSED}`);
  await expect(page.getByRole('heading', { name: '2 ads will be rejected' })).toBeVisible();
  await expect(page.getByText('1 ticked ad is no longer waiting for review and is left out.')).toBeVisible();
  await page.getByLabel(/^Reason/).selectOption('other');
  await page.getByLabel(/I have checked these ads/).check();
  await page.getByRole('button', { name: 'Reject 2 ads' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('1 ad rejected. 1 not rejected: You cannot moderate your own listing.');
  await expect(page.locator(`input[value="${LISTING_OWN}"]`)).toBeVisible();
});

test('rejects ticked Room Wanted ads', async ({ watched: page }) => {
  await signIn(page, '/wanted');
  await page.getByLabel(/^Choose Synthetic seeker/).check();
  await page.getByRole('button', { name: 'Reject ticked ads…' }).click();
  await page.getByLabel(/^Reason/).selectOption('scam');
  await page.getByLabel(/I have checked these ads/).check();
  await page.getByRole('button', { name: 'Reject 1 ad' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('1 ad rejected.');
  expect((await apiCalls(page)).filter((c) => c.method === 'POST').map((c) => c.body)).toEqual([{ ids: [WANTED], reason: 'scam', note: null }]);
});

test('nothing ticked, too many, and forms without the confirmation or token change nothing', async ({ watched: page }) => {
  await signIn(page, '/listings');
  await page.getByRole('button', { name: 'Reject ticked ads…' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('No ads were ticked.');
  const many = Array.from({ length: 21 }, (_, i) => `id=00000000-0000-7000-8000-${String(i + 1).padStart(12, '0')}`).join('&');
  await page.goto(`/listings/reject?${many}`);
  await expect(page.locator('main').getByRole('alert')).toHaveText('Tick at most 20 ads at a time.');
  await page.goto(`/listings/reject?id=${LISTING_PAUSED}`);
  await expect(page.locator('main').getByRole('alert')).toHaveText('The ticked ads are no longer waiting for review.');

  const send = (form: Record<string, string>, origin = PORTAL) => page.request.post('/listings/reject/submit', { form: { id: LISTING, reason: 'scam', ...form }, headers: { Origin: origin }, maxRedirects: 0 });
  expect((await send({ confirm: 'yes' })).status()).toBe(403);
  await page.goto(`/listings/reject?id=${LISTING}`);
  const csrf = await csrfToken(page);
  expect((await send({ confirm: 'yes', csrf }, 'https://evil.example')).status()).toBe(403);
  const back = await send({ csrf });
  expect([back.status(), back.headers().location]).toEqual([303, `${PORTAL}/listings/reject?id=${LISTING}`]);
  await page.reload();
  await expect(page.locator('main').getByRole('alert')).toHaveText('Confirm that you have checked the ads.');
  await expect(page.getByLabel(/^Reason/)).toHaveValue('scam'); // what was chosen stays, the confirmation does not
  await expect(page.getByLabel(/I have checked these ads/)).not.toBeChecked();
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);
});

test('a Room Wanted ad shows the areas and the amenities the person would like', async ({ watched: page }) => {
  await signIn(page, `/wanted/${WANTED}`);
  await expect(page.locator('dl.facts div').filter({ hasText: 'Would like' }).locator('dd')).toHaveText('Air conditioning, #99');
  await expect(page.locator('dl.facts div').filter({ hasText: 'Areas' }).locator('dd')).toHaveText('Synthetic Westgate');
});
