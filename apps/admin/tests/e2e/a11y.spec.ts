import AxeBuilder from '@axe-core/playwright';
import { APPEAL, CASE_CONVERSATION, expect, FEEDBACK, LISTING, PHOTOS, signIn, test, USER, WANTED } from './fixtures';

const pages = ['/', '/ads', '/ads?kind=wanted&state=pending_review', '/listings', `/listings/reject?id=${LISTING}`, `/listings/${LISTING}`, `/listings/${LISTING}/photos/${PHOTOS[0]}`, '/wanted', `/wanted/reject?id=${WANTED}`, `/wanted/${WANTED}`, '/reports', `/reports/${CASE_CONVERSATION}`, '/appeals', `/appeals/${APPEAL}`, '/feedback', `/feedback/${FEEDBACK}`, '/app-errors', '/users', `/users/${USER}`, `/users/${USER}/suspend`, '/audit', '/master-data/stations', '/master-data/stations/1', '/master-data/lines/new', '/master-data/areas/2', '/master-data/amenities', '/master-data/amenities/1', '/settings', '/statistics'];

test.describe('accessibility (axe, WCAG 2.2 AA)', () => {
  for (const path of pages) {
    test(`${path} has no violations`, async ({ watched: page }) => {
      await signIn(page, path);
      const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
      expect(results.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`)).toEqual([]);
    });
  }

  for (const path of ['/signed-out', '/signed-out?idp=unreachable']) {
    test(`${path} has no violations`, async ({ watched: page }) => {
      await page.goto(path);
      const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
      expect(results.violations).toEqual([]);
    });
  }

  test('the skip link moves focus to the main content', async ({ watched: page }) => {
    await signIn(page);
    await page.keyboard.press('Tab');
    await expect(page.getByRole('link', { name: 'Skip to main content' })).toBeFocused();
  });
});

test.describe('narrow or zoomed screens (WCAG 1.4.10)', () => {
  for (const path of pages) {
    test(`${path} does not scroll sideways at 320 px`, async ({ watched: page }) => {
      await page.setViewportSize({ width: 320, height: 800 });
      await signIn(page, path);
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
      // Fonts differ in width between systems: also with the wider letters and words of WCAG 1.4.12.
      // Set per element, because the content security policy refuses an added style sheet.
      await page.evaluate(() => {
        for (const element of document.querySelectorAll<HTMLElement>('body *')) {
          element.style.letterSpacing = '0.12em';
          element.style.wordSpacing = '0.16em';
        }
      });
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
    });
  }
});
