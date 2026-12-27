import { expect, type Page, test as base } from '@playwright/test';

export const listingId = (n: number) => `00000000-0000-7000-8000-${String(n).padStart(12, '0')}`;
export const photoId = (n: number) => `00000000-0000-7000-8000-0000000ff${String(n).padStart(3, '0')}`;
export const GONE_ID = listingId(900);
export const INDEXABLE = 'http://localhost:3101';

/** Fails the test on any CSP violation or page error. */
export const test = base.extend<{ watched: Page }>({
  watched: async ({ page }, provide) => {
    const problems: string[] = [];
    page.on('console', (m) => {
      if (m.type() === 'error' && /Content Security Policy|Refused to/i.test(m.text())) problems.push(m.text());
    });
    page.on('pageerror', (e) => problems.push(e.message));
    await provide(page);
    expect(problems).toEqual([]);
  },
});

/** Opens every group that opens and closes, so a check sees what is inside. */
export const openAll = (page: Page) => page.evaluate(() => document.querySelectorAll('details').forEach((d) => (d.open = true)));

export { expect };
