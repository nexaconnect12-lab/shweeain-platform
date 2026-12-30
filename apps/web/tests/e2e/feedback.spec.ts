import type { APIRequestContext } from '@playwright/test';
import { expect, INDEXABLE, test } from './fixtures';

const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');

type Sent = { topic: string; text: string; email: string; language: string; screenshot: string | null; website: boolean };
const received = async (request: APIRequestContext, text: string) =>
  ((await (await request.get('http://127.0.0.1:5199/__feedback')).json()) as Sent[]).filter((f) => f.text === text);

test('sends feedback with a screenshot and keeps the text after an error', async ({ watched: page, request }) => {
  await page.goto(`${INDEXABLE}/en`);
  await expect(page.getByRole('contentinfo').getByRole('link', { name: 'Feedback' })).toHaveAttribute('href', '/en/feedback');
  await page.goto(`${INDEXABLE}/en/feedback`);
  await page.getByRole('radio', { name: 'A problem' }).check();
  await page.getByLabel('Your message').fill('fail');
  await page.getByRole('button', { name: 'Send' }).click();
  const alert = page.getByRole('main').getByRole('alert');
  await expect(alert).toHaveText('Too many messages. Please try again tomorrow.');
  await expect(alert).toBeFocused();
  await expect(page.getByLabel('Your message')).toHaveValue('fail');
  await expect(page.getByRole('radio', { name: 'A problem' })).toBeChecked();

  await page.getByLabel('Your message').fill('Synthetic: with script');
  await page.getByLabel('Screenshot (optional)').setInputFiles({ name: 'big.png', mimeType: 'image/png', buffer: Buffer.alloc(8 * 1024 * 1024 + 1) });
  await page.getByRole('button', { name: 'Send' }).click();
  await expect(alert).toHaveText('The picture is too large or too small. At most 8 MB.');
  await page.getByLabel('Screenshot (optional)').setInputFiles({ name: 'my private name.png', mimeType: 'image/png', buffer: PNG });
  await page.getByLabel('Your email address (optional)').fill('someone@example.test');
  await page.getByRole('button', { name: 'Send' }).click();
  await expect(page.getByRole('heading', { name: 'Thank you!' })).toBeVisible();
  expect(await received(request, 'Synthetic: with script')).toEqual([
    { topic: 'problem', text: 'Synthetic: with script', email: 'someone@example.test', language: 'en', screenshot: 'screenshot', website: false },
  ]);
  await page.getByRole('link', { name: 'Write another one' }).click();
  await expect(page.getByLabel('Your message')).toHaveValue('');
});

test.describe('without JavaScript', () => {
  test.use({ javaScriptEnabled: false });
  test('the form works and says what is wrong', async ({ page, request }) => {
    await page.goto(`${INDEXABLE}/my/feedback`);
    await page.getByRole('radio', { name: 'အကြံပြုချက်' }).check();
    await page.getByLabel('သင့်စာ').fill('fail');
    await page.getByRole('button', { name: 'ပို့ရန်' }).click();
    await expect(page.getByRole('main').getByRole('alert')).toHaveText('စာများ များလွန်းနေသည်။ မနက်ဖြန် ထပ်စမ်းကြည့်ပါ။');
    await page.getByRole('radio', { name: 'အကြံပြုချက်' }).check();
    await page.getByLabel('သင့်စာ').fill('Synthetic: without script');
    await page.getByRole('button', { name: 'ပို့ရန်' }).click();
    await expect(page).toHaveURL(/\/my\/feedback\?sent=1$/);
    await expect(page.getByRole('heading', { name: 'ကျေးဇူးတင်ပါသည်။' })).toBeVisible();
    expect(await received(request, 'Synthetic: without script')).toMatchObject([{ topic: 'idea', language: 'my', screenshot: null }]);
  });
});

test('refuses other websites and unusable forms, ignores robots, and does not exist without a privacy notice', async ({ request }) => {
  const send = (multipart: Record<string, string>, headers: Record<string, string> = {}) =>
    request.post(`${INDEXABLE}/feedback/send`, { multipart, headers: { Accept: 'application/json', ...headers } });
  const good = { topic: 'other', text: 'Synthetic: must not arrive', language: 'en' };
  expect((await send(good, { 'Sec-Fetch-Site': 'cross-site' })).status()).toBe(403);
  expect((await send({ ...good, website: 'https://spam.example' })).status()).toBe(201); // looks sent
  expect((await send({ ...good, topic: 'praise' })).status()).toBe(422);
  expect((await send({ ...good, text: '  ' })).status()).toBe(422);
  expect((await request.post(`${INDEXABLE}/feedback/send`, { data: 'x', headers: { Accept: 'application/json' } })).status()).toBe(400);
  expect(await received(request, good.text)).toEqual([]);

  expect((await request.get('/en/feedback')).status()).toBe(404);
  expect(await (await request.get('/en')).text()).not.toContain('/en/feedback');
});
