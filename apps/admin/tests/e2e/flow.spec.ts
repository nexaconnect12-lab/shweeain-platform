import { apiCalls, CASE_CONVERSATION, CASE_LISTING, expect, LISTING, LISTING_OWN, signIn, test, USER } from './fixtures';

test('moderates, handles a report, suspends and unsuspends, and verifies the audit chain', async ({ watched: page }) => {
  await signIn(page);

  // Dashboard: pending counts stop at the limit ("200+").
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible();
  await expect(page.getByText('200+')).toBeVisible();

  // Reject a listing with a reason.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Listing review' }).click();
  await expect(page.getByRole('heading', { name: 'Listing review queue' })).toBeVisible();
  await page.getByRole('link', { name: 'Synthetic room 1' }).click();
  await expect(page).toHaveURL(new RegExp(`/listings/${LISTING}$`));
  await expect(page.getByText('<script>window.__xss = 1</script>', { exact: false })).toBeVisible();
  await expect(page.getByText('For gender')).toBeVisible();
  await expect(page.getByText('Female', { exact: true })).toBeVisible();
  for (const answer of ['Welcome', 'Certain hours only', 'High']) await expect(page.getByText(answer, { exact: true })).toBeVisible();
  expect(await page.evaluate(() => (window as unknown as { __xss?: number }).__xss)).toBeUndefined();
  await page.getByLabel('Reason').first().selectOption('scam');
  await page.locator('#reject-note').fill('Synthetic moderation note');
  await page.getByRole('button', { name: 'Reject' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Rejected.');
  await expect(page).toHaveURL(/\/listings$/);
  const reject = (await apiCalls(page)).find((c) => c.path === `/admin/v1/listings/${LISTING}/reject`);
  expect(reject?.body).toEqual({ reason: 'scam', note: 'Synthetic moderation note' });
  expect(reject?.correlationId).toBeTruthy();

  // The API refuses moderating one's own listing: shown as a readable message.
  await page.goto(`/listings/${LISTING_OWN}`);
  await page.getByRole('button', { name: 'Approve' }).click();
  await expect(page.locator('main').getByRole('alert')).toHaveText('You cannot moderate your own listing.');

  // Resolve a report case.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Reports' }).click();
  await expect(page.getByText('Urgent').first()).toBeVisible();
  await page.goto(`/reports/${CASE_LISTING}`);
  await page.getByLabel('Outcome').selectOption('content_removed');
  await page.locator('#resolve-note').fill('Removed the listing');
  await page.getByRole('button', { name: 'Resolve' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Case resolved.');
  await expect(page.getByText('Content removed')).toBeVisible();

  // Filters and conversation evidence.
  await page.goto('/reports');
  await page.getByLabel('Subject').selectOption('conversation');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page).toHaveURL(/kind=conversation/);
  await expect(page.getByText('Overdue').first()).toBeVisible();
  await page.goto(`/reports/${CASE_CONVERSATION}`);
  await expect(page.getByText('Synthetic reported message text')).toBeVisible();

  // Suspend (with the confirmation step) and unsuspend a user.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Users' }).click();
  await page.getByLabel('Account ID').fill('not-an-id');
  await page.getByRole('button', { name: 'Find', exact: true }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('valid account ID');
  await page.getByLabel('Account ID').fill(USER);
  await page.getByRole('button', { name: 'Find', exact: true }).click();
  await expect(page).toHaveURL(new RegExp(`/users/${USER}$`));
  await expect(page.getByRole('heading', { name: 'User: Synthetic Advertiser' })).toBeVisible();
  await page.getByRole('link', { name: 'Suspend account' }).click();
  await page.getByLabel('Reason').selectOption('fake_listings');
  await page.locator('#suspend-note').fill('Synthetic suspension');
  await page.getByLabel(/I have checked the evidence/).check();
  await page.getByRole('button', { name: 'Suspend' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Account suspended.');
  await expect(page).toHaveURL(new RegExp(`/users/${USER}$`));
  await page.locator('#unsuspend-note').fill('Appeal accepted');
  await page.getByRole('button', { name: 'Lift suspension' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Suspension lifted.');
  await expect(page.getByRole('link', { name: 'Suspend account' })).toBeVisible();
  const calls = (await apiCalls(page)).filter((c) => c.method === 'POST').map((c) => [c.path, c.body]);
  expect(calls).toContainEqual([`/admin/v1/users/${USER}/suspend`, { reason: 'fake_listings', note: 'Synthetic suspension' }]);
  expect(calls).toContainEqual([`/admin/v1/users/${USER}/unsuspend`, { note: 'Appeal accepted' }]);

  // Audit log: entries, a filter, and the chain check.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Audit log' }).click();
  await expect(page.getByRole('cell', { name: 'account.suspended' })).toBeVisible();
  await page.getByLabel('Target ID').fill(USER);
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page.getByRole('cell', { name: 'listing.rejected' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Verify chain' }).click();
  await expect(page.locator('main').getByRole('status')).toContainText('The audit chain is intact');
});

test('the reject form needs a reason (browser and server)', async ({ watched: page }) => {
  await signIn(page, `/listings/${LISTING}`);
  const token = await page.locator('input[name="csrf"]').first().getAttribute('value');
  const response = await page.request.post(`/listings/${LISTING}/decide`, {
    form: { decision: 'reject', csrf: token ?? '' },
    headers: { Origin: 'http://localhost:3201' },
    maxRedirects: 0,
  });
  expect(response.status()).toBe(303);
  await page.reload();
  await expect(page.locator('main').getByRole('alert')).toHaveText('Choose a reason.');
  expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);
});
