import { expect, type Page, test as base } from '@playwright/test';

export const PORTAL = 'http://localhost:3201';
export const OIDC = 'http://127.0.0.1:5198';
export const API = 'http://127.0.0.1:5197';
export const NO_ACCESS = '00000000-0000-4000-8000-0000000000c3';
const id = (prefix: string, n: number) => `${prefix}-0000-7000-8000-${String(n).padStart(12, '0')}`;
export const LISTING = id('00000000', 1);
export const LISTING_2 = id('00000000', 2);
export const LISTING_OWN = id('00000000', 4);
export const LISTING_PAUSED = id('00000000', 5);
export const WANTED = id('00000001', 1);
export const CASE_LISTING = id('00000002', 1);
export const CASE_CONVERSATION = id('00000002', 2);
export const CASE_OWN = id('00000002', 4);
export const APPEAL = id('00000008', 1);
export const APPEAL_SAME_DECIDER = id('00000008', 2);
export const FEEDBACK = id('00000009', 1);
export const PHOTOS = [id('00000005', 1), id('00000005', 2)];
export const PHOTO_HIDDEN = id('00000005', 9);
export const USER = id('00000003', 1);
export const STAFF = id('00000003', 3);
export const USER_IDP_FAILS = id('00000003', 4);
export const VIEWER = '00000000-0000-4000-8000-0000000000b2';
export const SUSPENDED_ADMIN = '00000000-0000-4000-8000-0000000000a9';

export interface ApiCall {
  method: string;
  path: string;
  query: string;
  body: Record<string, unknown> | null;
  correlationId: string | null;
  authorized: boolean;
}

/** Fails the test on any CSP violation or page error; resets the mocks first. */
export const test = base.extend<{ watched: Page }>({
  watched: async ({ page, request }, provide) => {
    await request.post(`${API}/__reset`);
    await request.post(`${OIDC}/__reset`);
    const problems: string[] = [];
    page.on('console', (m) => {
      if (m.type() === 'error' && /Content Security Policy|Refused to/i.test(m.text())) problems.push(m.text());
    });
    page.on('pageerror', (e) => problems.push(e.message));
    await provide(page);
    expect(problems).toEqual([]);
  },
});

/** Signs in through the mock provider (which approves at once) and lands on the dashboard. */
export async function signIn(page: Page, path = '/') {
  await page.goto(path);
  await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
}

export async function apiCalls(page: Page): Promise<ApiCall[]> {
  return (await (await page.request.get(`${API}/__requests`)).json()) as ApiCall[];
}

export async function csrfToken(page: Page): Promise<string> {
  return (await page.locator('input[name="csrf"]').first().getAttribute('value')) ?? '';
}

export { expect };
