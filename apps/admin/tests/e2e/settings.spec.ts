import { apiCalls, csrfToken, expect, OIDC, PORTAL, signIn, test, VIEWER } from './fixtures';

test('an administrator changes the ad rules', async ({ watched: page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Settings' }).click();
  await expect(page.getByText('Nobody has changed these rules yet.')).toBeVisible();
  const room = page.getByRole('group', { name: 'Room ads' });
  await expect(room.getByLabel(/^Days online/)).toHaveValue('30');
  await expect(room.getByLabel('Ads a moderator checks').getByRole('option')).toHaveText(['Only ads that the automatic check flags', 'Every ad']);

  await room.getByLabel(/^Days online/).fill('45');
  await room.getByLabel('Most days online').fill('120');
  await room.getByLabel('Days to answer').fill('5');
  await room.getByLabel('Ads a moderator checks').selectOption('all');
  await page.getByRole('group', { name: 'Room Wanted ads' }).getByLabel('Open ads per person').fill('2');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Saved. The new rules apply within a minute.');
  await expect(room.getByLabel(/^Days online/)).toHaveValue('45');
  await expect(room.getByLabel('Most days online')).toHaveValue('120');
  await expect(page.getByText(/^Last changed/)).toBeVisible();
  const sent = (await apiCalls(page)).find((c) => c.method === 'POST');
  expect(sent?.body).toEqual({
    revision: 0,
    listing: { validityDays: 45, repostHours: 24, reminderDays: 3, maxDrafts: 10, maxPhotos: 12, daysAfterMoveIn: 7, maxDays: 120, checkDays: 14, answerDays: 5, review: 'all', reviewFirstAd: true },
    wanted: { validityDays: 30, repostHours: 24, maxOpenAds: 2, daysAfterMoveIn: 7, maxDays: 90, review: 'flagged' },
  });
});

test('values outside the limits, refusals and conflicts are explained', async ({ watched: page }) => {
  await signIn(page, '/settings');
  const days = page.getByRole('group', { name: 'Room ads' }).getByLabel(/^Days online/);
  await days.fill('91');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  expect(await days.evaluate((e: HTMLInputElement) => e.validity.rangeOverflow)).toBe(true);
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);

  await days.fill('10');
  await page.getByLabel('Reminder before the end').fill('10');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('Choose fewer reminder days than days online.');
  await expect(days).toHaveValue('10'); // what was typed stays in the form
  await expect(page.getByLabel('Reminder before the end')).toHaveValue('10');

  await days.fill('60');
  await page.getByRole('group', { name: 'Room ads' }).getByLabel('Most days online').fill('30');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('“Most days online” cannot be fewer than “Days online”.');
  await expect(days).toHaveValue('60');

  // Someone else saves while this page is open.
  await days.fill('50');
  await page.getByRole('group', { name: 'Room ads' }).getByLabel('Most days online').fill('100');
  await page.getByRole('group', { name: 'Room ads' }).getByLabel('Ads a moderator checks').selectOption('all');
  await page.request.post(`${PORTAL}/settings/save`, {
    headers: { Origin: PORTAL },
    form: {
      csrf: await csrfToken(page), revision: '0', listingValidityDays: '60', listingRepostHours: '24', listingReminderDays: '3', listingMaxDrafts: '10', listingMaxPhotos: '12', listingDaysAfterMoveIn: '7', listingMaxDays: '90', listingCheckDays: '14', listingAnswerDays: '7', listingReview: 'flagged',
      wantedValidityDays: '30', wantedRepostHours: '24', wantedMaxOpenAds: '3', wantedDaysAfterMoveIn: '7', wantedMaxDays: '90', wantedReview: 'flagged',
    },
  });
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('Someone else changed the settings in the meantime.');
  // The other person's values, and below those that differ what this form said.
  await expect(days).toHaveValue('60');
  await expect(days).toHaveAccessibleDescription(/Your form said: 50$/);
  await expect(page.getByText('Your form said: 100')).toBeVisible();
  await expect(page.getByText('Your form said: Every ad')).toBeVisible();
  await expect(page.getByText('Your form said: ticked')).toBeVisible();
  await expect(page.getByText(/^Your form said/)).toHaveCount(5);
  await page.reload();
  await expect(page.getByText(/^Your form said/)).toHaveCount(0);
});

test('a save in between is noticed after a refusal too', async ({ watched: page }) => {
  await signIn(page, '/settings');
  const save = page.getByRole('button', { name: 'Save AI settings' });
  const budget = page.getByLabel('Budget per month in US$');
  await page.evaluate(() => document.querySelectorAll('form').forEach((f) => (f.noValidate = true)));
  await budget.fill('');
  await page.getByLabel('Offer AI help in the app').uncheck();
  await save.click();
  await expect(page.locator('main').getByRole('alert')).toBeVisible();
  await expect(budget).toHaveValue('');
  await expect(page.getByLabel('Offer AI help in the app')).not.toBeChecked();
  await page.request.post(`${PORTAL}/settings/ai`, { headers: { Origin: PORTAL }, form: { csrf: await csrfToken(page), revision: '0', aiEnabled: 'yes', aiMonthlyBudgetUsd: '9', aiRequestsPerDay: '5' } });
  await budget.fill('7');
  await save.click();
  await expect(page.locator('main').getByRole('alert')).toContainText('Someone else changed the settings in the meantime.');
  await expect(budget).toHaveValue('9');
  await expect(page.getByText('Your form said: 7')).toBeVisible();
  await expect(page.getByText('Your form said: not ticked')).toBeVisible();
});

test('an administrator changes the AI help settings', async ({ watched: page }) => {
  await signIn(page, '/settings');
  const ai = page.getByRole('group', { name: 'AI help with room ads' });
  await expect(ai.getByText('This month: 12 requests, US$0.86 of US$5.')).toBeVisible();
  await expect(ai.getByText('Model: claude-opus-5-6.')).toBeVisible();
  await ai.getByLabel('Budget per month in US$').fill('8');
  await ai.getByLabel('Offer AI help in the app').uncheck();
  await page.getByRole('button', { name: 'Save AI settings' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Saved. The new settings apply now.');
  await expect(ai.getByLabel('Budget per month in US$')).toHaveValue('8');
  await expect(ai.getByLabel('Offer AI help in the app')).not.toBeChecked();
  const sent = (await apiCalls(page)).find((c) => c.method === 'POST');
  expect(sent?.path).toBe('/admin/v1/settings/ai');
  expect(sent?.body).toEqual({ revision: 0, enabled: false, monthlyBudgetUsd: 8, requestsPerDay: 5 });
});

test('staff without the right do not see the settings', async ({ watched: page }) => {
  await page.request.post(`${OIDC}/__next`, { data: { sub: VIEWER } });
  await signIn(page);
  await expect(page.getByRole('link', { name: 'Settings' })).toHaveCount(0);
  await page.goto('/settings');
  await expect(page.locator('main').getByRole('alert')).toHaveText('You do not have permission to see this page.');
});
