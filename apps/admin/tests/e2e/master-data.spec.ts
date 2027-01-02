import { API, apiCalls, csrfToken, expect, OIDC, PORTAL, signIn, test, VIEWER } from './fixtures';

test('an administrator closes a station and adds a line to it', async ({ watched: page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'MRT and amenities' }).click();
  await expect(page.getByRole('heading', { name: 'Stations' })).toBeVisible();
  const row = (name: string) => page.getByRole('row', { name: new RegExp(name) });
  await expect(row('Alder')).toContainText('RDL RD2');
  await expect(row('Birch')).toContainText('Not open yet');
  await expect(row('Cedar')).toContainText('Closed');

  await page.getByRole('link', { name: 'Edit Alder' }).click();
  await expect(page.getByLabel('Myanmar name')).toHaveValue('အယ်ဒါ');
  await page.getByLabel('Closing date').fill('2020-06-30');
  await page.getByLabel('Line 2', { exact: true }).selectOption('GRL');
  await page.getByLabel('Station code on line 2').fill('GR7');
  await page.getByLabel('Position on line 2').fill('7');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Saved.');
  await expect(row('Alder')).toContainText('RDL RD2, GRL GR7');
  await expect(row('Alder')).toContainText('Closed');
  const sent = (await apiCalls(page)).find((c) => c.method === 'POST');
  expect(sent?.path).toBe('/admin/v1/master-data/stations/1');
  expect(sent?.body).toEqual({
    revision: 700, nameEn: 'Alder', nameMy: 'အယ်ဒါ', latitude: 1.3, longitude: 103.72, openedOn: '1990-03-01', closedOn: '2020-06-30',
    lines: [{ lineCode: 'RDL', stationCode: 'RD2', sequence: 2 }, { lineCode: 'GRL', stationCode: 'GR7', sequence: 7 }],
  });
});

test('a line, an area and an amenity are added; the amenity is hidden', async ({ watched: page }) => {
  await signIn(page, '/master-data/lines');
  await page.getByRole('link', { name: 'Add a line' }).click();
  await page.getByLabel('Line code').fill('BLL');
  await page.getByLabel('English name').fill('Synthetic Blue Line');
  await page.getByLabel('Type').selectOption('lrt');
  await page.getByLabel('Colour').fill('#0055AA');
  await page.getByLabel('Order in lists').fill('3');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('row', { name: /Synthetic Blue Line/ })).toContainText('LRT');

  await page.goto('/master-data/areas/new');
  await page.getByLabel('Key').fill('SYN-NEW');
  await page.getByLabel('English name').fill('Synthetic New Town');
  await page.getByLabel('Type').selectOption('planning_area');
  await page.getByLabel('Inside').selectOption('SYN-WEST');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('row', { name: /Synthetic New Town/ })).toContainText('Synthetic West Region');

  await page.goto('/master-data/amenities');
  await page.getByRole('link', { name: 'Edit Air conditioning' }).click();
  await page.getByLabel('Can be chosen in new ads').uncheck();
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('row', { name: /Air conditioning/ })).toContainText('No');
});

test('a refused, a conflicting and an unchanged save are explained', async ({ watched: page }) => {
  await signIn(page, '/master-data/stations/1');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('status')).toHaveText('Nothing was changed.');

  await page.goto('/master-data/stations/1');
  await page.getByLabel('Latitude').fill('103.72');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('more than 10 km from every other station');
  await expect(page.getByLabel('Latitude')).toHaveValue('103.72'); // what was typed stays in the form
  await page.getByLabel('Latitude').fill('1.3');

  // Someone else saves while this page is open.
  await page.getByLabel('English name').fill('Alder North');
  await page.request.post(`${PORTAL}/master-data/stations/1/save`, {
    headers: { Origin: PORTAL },
    form: { csrf: await csrfToken(page), revision: '700', nameEn: 'Alder East', latitude: '1.3', longitude: '103.72', openedOn: '1990-03-01', lineRows: '1', line0: 'RDL', code0: 'RD2', sequence0: '2' },
  });
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.locator('main').getByRole('alert')).toContainText('Someone else changed this record in the meantime.');
  await expect(page.getByLabel('English name')).toHaveValue('Alder East');
  await expect(page.getByText('Your form said: Alder North')).toBeVisible();
});

test('staff without the right can look but not change', async ({ watched: page }) => {
  await page.request.post(`${OIDC}/__next`, { data: { sub: VIEWER } });
  await signIn(page, '/master-data/stations');
  await expect(page.getByText('Only administrators can change it.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Edit Alder' })).toHaveCount(0);
  await page.goto('/master-data/stations/1');
  await expect(page.locator('main').getByRole('alert')).toHaveText('You do not have permission to see this page.');
  expect((await (await page.request.get(`${API}/__requests`)).json()).filter((c: { method: string }) => c.method === 'POST')).toEqual([]);
});
