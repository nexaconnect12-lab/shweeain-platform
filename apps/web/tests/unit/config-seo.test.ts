import { describe, expect, it } from 'vitest';
import { androidAssetLinks, appleAppSiteAssociation } from '@/lib/app-links';
import { privacyTexts } from '@/i18n/privacy';
import { feedbackTexts } from '@/i18n/feedback';
import { helpTexts } from '@/i18n/help';
import { termsTexts } from '@/i18n/terms';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { contentSecurityPolicy } from '@/lib/csp';
import { alternates, robots } from '@/lib/seo';
import { escapeXml, robotsTxt, sitemapIndex, urlSet } from '@/lib/sitemap-xml';

describe('readConfig', () => {
  it('is not indexable by default or on a local or plain-http address', () => {
    expect(readConfig({}).indexable).toBe(false);
    expect(readConfig({ SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_SITE_URL: 'http://shweeain.example' }).indexable).toBe(false);
    expect(readConfig({ SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_SITE_URL: 'https://localhost' }).indexable).toBe(false);
    expect(readConfig({ SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_SITE_URL: 'https://site.test' }).indexable).toBe(false);
    expect(readConfig({ SHWEEAIN_SITE_INDEXING: 'yes', SHWEEAIN_SITE_URL: 'https://shweeain.example' }).indexable).toBe(false);
    expect(readConfig({ SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_SITE_URL: 'https://shweeain.example/path' })).toMatchObject({
      indexable: true,
      siteUrl: 'https://shweeain.example',
    });
  });

  it('ignores invalid values', () => {
    const c = readConfig({ SHWEEAIN_API_URL: 'javascript:alert(1)', SHWEEAIN_SITE_URL: 'ftp://x', SHWEEAIN_COUNTRY: 'sg', SHWEEAIN_CACHE_SECONDS: '-5', SHWEEAIN_STATION_PAGE_DISTANCE_M: '700' });
    expect(c).toMatchObject({ apiUrl: null, siteUrl: 'http://localhost:3000', country: 'SG', cacheSeconds: 60, stationPageDistanceM: 1000 });
    expect(readConfig({ SHWEEAIN_API_URL: 'http://gw:5110/' }).apiUrl).toBe('http://gw:5110');
  });

  it('reads the deletion page settings', () => {
    expect(readConfig({})).toMatchObject({ privacyContact: null, deletionGraceDays: 14, deletionMaxDays: 30 });
    expect(readConfig({ SHWEEAIN_PRIVACY_CONTACT: ' privacy@shweeain.example ', SHWEEAIN_DELETION_GRACE_DAYS: '20', SHWEEAIN_DELETION_MAX_DAYS: '7' })).toMatchObject({
      privacyContact: 'privacy@shweeain.example',
      deletionGraceDays: 20,
      deletionMaxDays: 20,
    });
    for (const bad of ['x', 'a@b', 'a@b.example?subject=x', 'a b@c.example', 'a@b.example,c@d.example']) {
      expect(readConfig({ SHWEEAIN_PRIVACY_CONTACT: bad }).privacyContact).toBeNull();
    }
  });
});

describe('privacy notice', () => {
  it('needs a name and an address', () => {
    const both = { SHWEEAIN_PRIVACY_CONTACT: 'privacy@shweeain.example', SHWEEAIN_OPERATOR_NAME: ' Daw Synthetic ဒေါ် ' };
    expect(readConfig(both).operatorName).toBe('Daw Synthetic ဒေါ်');
    expect(hasPrivacyNotice(readConfig(both))).toBe(true);
    expect(hasPrivacyNotice(readConfig({ ...both, SHWEEAIN_PRIVACY_CONTACT: '' }))).toBe(false);
    for (const bad of [undefined, '', ' ', 'x', 'CHANGE_ME', 'a\nb', '<b>x</b>', 'x'.repeat(121)]) {
      expect(hasPrivacyNotice(readConfig({ ...both, SHWEEAIN_OPERATOR_NAME: bad })), String(bad)).toBe(false);
    }
  });

  it.each([
    ['privacy notice', privacyTexts],
    ['terms of use', termsTexts],
    ['help page', helpTexts],
    ['feedback form', feedbackTexts],
  ])('%s: the same placeholders in both languages', (_, texts) => {
    const [en, my]: [Record<string, string>, Record<string, string>] = [texts('en'), texts('my')];
    const marks = (s: string) => (s.match(/\{\w+\}/g) ?? []).sort();
    for (const key of Object.keys(en)) {
      expect(marks(my[key] ?? ''), key).toEqual(marks(en[key] ?? ''));
      expect(my[key], key).toMatch(/[\u1000-\u109F]/);
    }
  });
});

describe('robots and alternates', () => {
  const on = readConfig({ SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_SITE_URL: 'https://shweeain.example' });
  const off = readConfig({});
  it('never indexes before go-live, never indexes search results, hides missing pages', () => {
    expect(robots(off, 'page')).toEqual({ index: false, follow: false });
    expect(robots(on, 'page')).toEqual({ index: true, follow: true });
    expect(robots(on, 'search')).toEqual({ index: false, follow: true });
    expect(robots(on, 'hidden')).toEqual({ index: false, follow: false });
    const closed = robotsTxt('https://shweeain.example', false);
    // Social media may read a shared page; every other robot stays out.
    expect(closed).toMatch(/^User-agent: facebookexternalhit\n(User-agent: \w+\n)+Allow: \/\n\nUser-agent: \*\nDisallow: \/\n$/);
    expect(closed).not.toMatch(/google|bing/i);
    expect(robotsTxt('https://shweeain.example', true)).toContain('Sitemap: https://shweeain.example/sitemap.xml');
  });

  it('links both languages with x-default', () => {
    expect(alternates('en', '/mrt/bishan')).toEqual({
      canonical: '/en/mrt/bishan',
      languages: { my: '/my/mrt/bishan', en: '/en/mrt/bishan', 'x-default': '/my/mrt/bishan' },
    });
    expect(alternates('my', '').languages).toMatchObject({ 'x-default': '/' });
  });
});

describe('sitemap XML', () => {
  it('escapes and lists each language with alternates', () => {
    expect(escapeXml(`a&b<"'>`)).toBe('a&amp;b&lt;&quot;&apos;&gt;');
    const xml = urlSet('https://s.example', [{ path: '/listings/1', lastModified: '2026-12-01T00:00:00.000Z' }]);
    expect(xml.match(/<url>/g)).toHaveLength(2);
    expect(xml).toContain('<loc>https://s.example/my/listings/1</loc><lastmod>2026-12-01T00:00:00.000Z</lastmod>');
    expect(xml).toContain('hreflang="x-default" href="https://s.example/my/listings/1"');
    expect(sitemapIndex('https://s.example', ['pages.xml'])).toContain('<loc>https://s.example/sitemaps/pages.xml</loc>');
  });
});

describe('CSP', () => {
  it('uses the nonce, forbids framing and plugins, and allows eval only in development', () => {
    const prod = contentSecurityPolicy('abc', { dev: false, https: true });
    expect(prod).toContain("script-src 'self' 'nonce-abc' 'strict-dynamic'");
    expect(prod).toContain("frame-ancestors 'none'");
    expect(prod).toContain("object-src 'none'");
    expect(prod).toContain('upgrade-insecure-requests');
    expect(prod).not.toContain('unsafe');
    expect(contentSecurityPolicy('abc', { dev: true, https: false })).toContain("'unsafe-eval'");
  });
});

describe('app links', () => {
  const print = Array.from({ length: 32 }, () => 'AB').join(':');
  it('are served only when fully and validly configured', () => {
    expect(androidAssetLinks({})).toBeNull();
    expect(androidAssetLinks({ SHWEEAIN_ANDROID_PACKAGE: 'com.toheain.app', SHWEEAIN_ANDROID_CERT_SHA256: 'nope' })).toBeNull();
    expect(androidAssetLinks({ SHWEEAIN_ANDROID_PACKAGE: 'com.toheain.app', SHWEEAIN_ANDROID_CERT_SHA256: print.toLowerCase() })).toEqual([
      expect.objectContaining({ target: { namespace: 'android_app', package_name: 'com.toheain.app', sha256_cert_fingerprints: [print] } }),
    ]);
    expect(appleAppSiteAssociation({ SHWEEAIN_APPLE_APP_ID: 'bad' })).toBeNull();
    expect(appleAppSiteAssociation({ SHWEEAIN_APPLE_APP_ID: '' })).toBeNull();
    expect(appleAppSiteAssociation({ SHWEEAIN_APPLE_APP_ID: 'ABCDE12345.com.toheain.app' })).toEqual({
      applinks: { details: [{ appIDs: ['ABCDE12345.com.toheain.app'], components: [{ '/': '/my/listings/*' }, { '/': '/en/listings/*' }] }] },
    });
  });
});
