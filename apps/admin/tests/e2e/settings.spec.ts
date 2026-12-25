import { apiCalls, csrfToken, expect, OIDC, PORTAL, signIn, test, VIEWER } from './fixtures';

test('an administrator changes the ad rules', async ({ watched: page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Settings' }).click();
  await expect(page.getByText('Nobody has changed these rules yet.')).toBeVisible();
  const room = page.getByRole('group', { name: 'Room ads' });
  await expect(room.getByLabel('Days online')).toHaveValue('30');
  await expect(room.getByLabel('Ads a moderator checks').getByRole('option')).toHaveText(['Only ads that the automatic check flags', 'Every ad']);

  await room.getByLabel('Days online').fill('45');
  await room.getByLabel('Ads a moderator checks').selectOption('all');
  await page.getByRole('group', { name: 'Room Wanted ads' }).getByLabel('Open ads per person').fill('2');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Saved. The new rules apply within a minute.');
  await expect(room.getByLabel('Days online')).toHaveValue('45');
  await expect(page.getByText(/^Last changed/)).toBeVisible();
  const sent = (await apiCalls(page)).find((c) => c.method === 'POST');
  expect(sent?.body).toEqual({
    revision: 0,
    listing: { validityDays: 45, repostHours: 24, reminderDays: 3, maxDrafts: 10, maxPhotos: 12, review: 'all', reviewFirstAd: true },
    wanted: { validityDays: 30, repostHours: 24, maxOpenAds: 2, review: 'flagged' },
  });
});

test('values outside the limits, refusals and conflicts are explained', async ({ watched: page }) => {
  await signIn(page, '/settings');
  const days = page.getByRole('group', { name: 'Room ads' }).getByLabel('Days online');
  await days.fill('91');
  await page.getByRole('button', { name: 'Save' }).click();
  expect(await days.evaluate((e: HTMLInputElement) => e.validity.rangeOverflow)).toBe(true);
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);

  await days.fill('10');
  await page.getByLabel('Reminder before the end').fill('10');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('Choose fewer reminder days than days online.');

  // Someone else saves while this page is open.
  await page.request.post(`${PORTAL}/settings/save`, {
    headers: { Origin: PORTAL },
    form: {
      csrf: await csrfToken(page), revision: '0', listingValidityDays: '60', listingRepostHours: '24', listingReminderDays: '3', listingMaxDrafts: '10', listingMaxPhotos: '12', listingReview: 'flagged',
      wantedValidityDays: '30', wantedRepostHours: '24', wantedMaxOpenAds: '3', wantedReview: 'flagged',
    },
  });
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('Someone else changed the rules in the meantime.');
  await expect(days).toHaveValue('60');
});

test('staff without the right do not see the settings', async ({ watched: page }) => {
  await page.request.post(`${OIDC}/__next`, { data: { sub: VIEWER } });
  await signIn(page);
  await expect(page.getByRole('link', { name: 'Settings' })).toHaveCount(0);
  await page.goto('/settings');
  await expect(page.locator('main').getByRole('alert')).toHaveText('You do not have permission to see this page.');
});
