import { describe, expect, it, vi } from 'vitest';
import { readConfig } from '../../src/lib/config';
import { overLimit, visitorKey, waitPage, WindowCounter } from '../../src/lib/limit';

vi.mock('next/headers', () => ({ headers: vi.fn() }));

const limits = { trustedProxyHops: 1, pagesPerMinute: 2, backgroundPerMinute: 3 };
const from = (address: string, extra: Record<string, string> = {}) => new Headers({ 'x-forwarded-for': address, ...extra });
// Each test has a minute of its own: the counter belongs to the module.
let minute = 0;
const nextMinute = () => (minute += 60_000);

describe('the counter', () => {
  it('lets the limit through, then says how long to wait, and forgets after a minute', () => {
    const counter = new WindowCounter();
    expect([1, 2, 3].map(() => counter.hit('a', 3, 1_000))).toEqual([0, 0, 0]);
    expect(counter.hit('a', 3, 31_000)).toBe(30);
    expect(counter.hit('b', 3, 31_000)).toBe(0);
    expect(counter.hit('a', 3, 60_999)).toBe(1);
    expect(counter.hit('a', 3, 61_000)).toBe(0);
  });

  it('keeps no more keys than allowed and still counts the known ones', () => {
    const counter = new WindowCounter(2);
    counter.hit('a', 1, 0);
    counter.hit('b', 1, 0);
    expect([counter.hit('c', 1, 0), counter.hit('c', 1, 0)]).toEqual([0, 0]);
    expect(counter.hit('a', 1, 0)).toBe(60);
  });

  it('starts again when the clock is set back', () => {
    const counter = new WindowCounter();
    counter.hit('a', 1, 1_000_000);
    expect(counter.hit('a', 1, 5_000)).toBe(0);
  });
});

describe('who counts as one visitor', () => {
  it('is an IPv4 address or an IPv6 network', () => {
    expect(visitorKey('203.0.113.7')).toBe('203.0.113.7');
    expect(visitorKey('2001:db8:1:2:3:4:5:6')).toBe('2001:db8:1:2::/64');
    expect(visitorKey('2001:0DB8:1:2::9')).toBe('2001:db8:1:2::/64');
    expect(visitorKey('2001:db8::7')).toBe('2001:db8:0:0::/64');
    expect(visitorKey('::1')).toBe('0:0:0:0::/64');
    expect(visitorKey('64:ff9b::203.0.113.7')).toBe('64:ff9b:0:0::/64');
    expect(visitorKey('fe80::1%eth0')).toBe('fe80:0:0:0::/64');
  });
});

describe('the limit per visitor', () => {
  it('counts pages and background requests apart, each visitor alone', () => {
    const now = nextMinute();
    const page = (address: string) => overLimit('/en', from(address), limits, now);
    const background = () => overLimit('/en/search', from('203.0.113.1', { 'sec-fetch-dest': 'empty' }), limits, now);
    expect([page('203.0.113.1'), page('203.0.113.1')]).toEqual([null, null]);
    expect(page('203.0.113.1')).toEqual({ wait: 60, page: true });
    expect(page('203.0.113.2')).toBeNull();
    expect(overLimit('/photos/x/thumb', from('203.0.113.1'), limits, now)).toBeNull();
    expect([background(), background()]).toEqual([null, null]);
    expect(background()).toEqual({ wait: 60, page: false });
  });

  it('counts preview pictures like pages, also when they claim to be background', () => {
    const now = nextMinute();
    const preview = () => overLimit('/previews/en/site.jpg', from('203.0.113.1', { 'sec-fetch-dest': 'empty' }), limits, now);
    expect([preview(), preview()]).toEqual([null, null]);
    expect(preview()).toEqual({ wait: 60, page: true });
  });

  it('cannot be escaped by writing an address or by another address of the same IPv6 network', () => {
    const now = nextMinute();
    const forged = ['1.1.1.1', '2.2.2.2', '3.3.3.3'].map((v) => overLimit('/en', from(`${v}, 203.0.113.1`), limits, now));
    expect(forged[2]).not.toBeNull();
    const network = [1, 2, 3].map((n) => overLimit('/en', from(`2001:db8::${n}`), limits, now));
    expect(network[2]).not.toBeNull();
  });

  it('counts visitors without an address together', () => {
    const now = nextMinute();
    const unknown = [1, 2, 3].map(() => overLimit('/en', new Headers(), limits, now));
    expect(unknown[2]).not.toBeNull();
  });

  it('never stops robots.txt and the app links', () => {
    const now = nextMinute();
    for (const path of ['/robots.txt', '/.well-known/assetlinks.json']) {
      expect([1, 2, 3, 4].map(() => overLimit(path, from('203.0.113.1'), limits, now))).toEqual([null, null, null, null]);
    }
  });

  it('is off without a trusted proxy and with 0', () => {
    const now = nextMinute();
    for (const off of [{ ...limits, trustedProxyHops: 0 }, { ...limits, pagesPerMinute: 0 }]) {
      expect([1, 2, 3].map(() => overLimit('/en', from('203.0.113.1'), off, now))).toEqual([null, null, null]);
    }
  });

  it('is read from the settings', () => {
    expect(readConfig({})).toMatchObject({ pagesPerMinute: 120, backgroundPerMinute: 600 });
    expect(readConfig({ SHWEEAIN_PAGES_PER_MINUTE: '50', SHWEEAIN_BACKGROUND_PER_MINUTE: '0' })).toMatchObject({ pagesPerMinute: 50, backgroundPerMinute: 0 });
    expect(readConfig({ SHWEEAIN_PAGES_PER_MINUTE: '' }).pagesPerMinute).toBe(120);
  });
});

describe('the page to wait on', () => {
  it('speaks the language of the address, else of the browser, and repeats nothing from the address', () => {
    expect(waitPage('/en/search', 'my', 'n')).toContain('<html lang="en">');
    expect(waitPage('/my', 'en', 'n')).toContain('<html lang="my">');
    expect(waitPage('/', 'en-GB', 'n')).toContain('<html lang="en">');
    expect(waitPage('/<script>', null, 'n')).not.toContain('<script');
  });
});
