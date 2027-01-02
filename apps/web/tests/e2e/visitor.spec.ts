import { expect, type APIRequestContext } from '@playwright/test';
import { INDEXABLE, test } from './fixtures';

const API = 'http://127.0.0.1:5199';
const LIMITED = '203.0.113.99';
const from = (address: string) => ({ headers: { 'X-Forwarded-For': address } });

async function visitorsOf(request: APIRequestContext, path: string): Promise<(string | null)[]> {
  const calls = (await (await request.get(`${API}/__visitors`)).json()) as [string, string | null][];
  return calls.filter(([key]) => key.endsWith(path)).map(([, visitor]) => visitor);
}

const id = (n: number) => `00000000-0000-7000-8000-${String(n).padStart(12, '0')}`;

test.describe('limits per visitor', () => {
  test('the API is told the address the proxy added, not the one the visitor wrote', async ({ request }) => {
    // A price no other test searches for, so the answer cannot come from the cache.
    await request.get(`${INDEXABLE}/en/search?basis=per_room&min=521`, from('198.51.100.1, 203.0.113.21'));
    const visitors = await visitorsOf(request, '/search/v1/listings');
    expect(visitors.filter((v) => v === '203.0.113.21')).toHaveLength(1);
    expect(visitors.filter((v) => v?.includes('198.51.100.1'))).toEqual([]);
  });

  test('photos and the data link name the visitor too', async ({ request }) => {
    const photo = `00000000-0000-7000-9000-${'24'.padStart(12, '0')}`;
    await request.get(`${INDEXABLE}/photos/${photo}/thumb`, from('203.0.113.24'));
    expect((await visitorsOf(request, '/thumb')).filter((v) => v === '203.0.113.24')).toHaveLength(1);
    await request.post(`${INDEXABLE}/my-data/check`, { ...from('203.0.113.25'), data: { token: 'a'.repeat(43) } });
    expect((await visitorsOf(request, '/data-link/check')).filter((v) => v === '203.0.113.25')).toHaveLength(1);
  });

  test('without a trusted proxy no address is passed on', async ({ request }) => {
    await request.get(`/en/listings/${id(22)}`, from('203.0.113.22'));
    const visitors = await visitorsOf(request, `/listings/${id(22)}`);
    expect(visitors.length).toBeGreaterThan(0);
    expect(new Set(visitors)).toEqual(new Set([null]));
  });

  test('a visitor over the limit does not block another one asking for the same page at the same moment', async ({ request }) => {
    const url = `${INDEXABLE}/en/search?basis=per_room&min=523`;
    const limited = request.get(url, from(LIMITED));
    await expect.poll(() => visitorsOf(request, '/search/v1/listings'), { intervals: [50] }).toContain(LIMITED);
    const other = await request.get(url, from('203.0.113.23'));
    expect(await other.text()).toContain('Synthetic room');
    await limited;
    // The other one shared the limited visitor's call and then asked in their own name.
    expect(await visitorsOf(request, '/search/v1/listings')).toContain('203.0.113.23');
  });
});
