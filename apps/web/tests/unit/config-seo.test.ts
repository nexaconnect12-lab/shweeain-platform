import { describe, expect, it } from 'vitest';
import { androidAssetLinks, appleAppSiteAssociation } from '@/lib/app-links';
import { readConfig } from '@/lib/config';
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
});

describe('robots and alternates', () => {
  const on = readConfig({ SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_SITE_URL: 'https://shweeain.example' });
  const off = readConfig({});
  it('never indexes before go-live, never indexes search results, hides missing pages', () => {
    expect(robots(off, 'page')).toEqual({ index: false, follow: false });
    expect(robots(on, 'page')).toEqual({ index: true, follow: true });
    expect(robots(on, 'search')).toEqual({ index: false, follow: true });
    expect(robots(on, 'hidden')).toEqual({ index: false, follow: false });
    expect(robotsTxt('https://shweeain.example', false)).toBe('User-agent: *\nDisallow: /\n');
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
    expect(androidAssetLinks({ SHWEEAIN_ANDROID_PACKAGE: 'com.shweeain.app', SHWEEAIN_ANDROID_CERT_SHA256: 'nope' })).toBeNull();
    expect(androidAssetLinks({ SHWEEAIN_ANDROID_PACKAGE: 'com.shweeain.app', SHWEEAIN_ANDROID_CERT_SHA256: print.toLowerCase() })).toEqual([
      expect.objectContaining({ target: { namespace: 'android_app', package_name: 'com.shweeain.app', sha256_cert_fingerprints: [print] } }),
    ]);
    expect(appleAppSiteAssociation({ SHWEEAIN_APPLE_APP_ID: 'bad' })).toBeNull();
    expect(JSON.stringify(appleAppSiteAssociation({ SHWEEAIN_APPLE_APP_ID: 'ABCDE12345.com.shweeain.app' }))).toContain('/en/listings/*');
  });
});
