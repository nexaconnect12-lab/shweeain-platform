import { describe, expect, it } from 'vitest';
import { dictionary } from '@/i18n/dictionary';
import { TtlCache } from '@/lib/cache';
import * as L from '@/lib/labels';
import { showableItems, showablePrice } from '@/lib/price';
import { robotsTxt } from '@/lib/sitemap-xml';

describe('TtlCache', () => {
  it('expires hard: never serves an entry after its time', async () => {
    let now = 0;
    const cache = new TtlCache(10, () => now);
    let calls = 0;
    const load = async () => ++calls;
    expect(await cache.get('k', 2, load, () => true)).toBe(1);
    now = 1999;
    expect(await cache.get('k', 2, load, () => true)).toBe(1);
    now = 2000;
    expect(await cache.get('k', 2, load, () => true)).toBe(2);
  });

  it('drops answers it should not keep, and failures', async () => {
    const cache = new TtlCache(10, () => 0);
    let calls = 0;
    await cache.get('k', 60, async () => ++calls, () => false);
    await Promise.resolve();
    await cache.get('k', 60, async () => ++calls, () => false);
    expect(calls).toBe(2);
    await expect(cache.get('e', 60, () => Promise.reject(new Error('x')), () => true)).rejects.toThrow('x');
    await Promise.resolve();
    expect(await cache.get('e', 60, async () => 'ok', () => true)).toBe('ok');
  });

  it('shares one call between concurrent requests and stays within its size', async () => {
    const cache = new TtlCache(2, () => 0);
    let calls = 0;
    const slow = () => new Promise<number>((r) => setTimeout(() => r(++calls), 5));
    const [a, b] = await Promise.all([cache.get('k', 60, slow, () => true), cache.get('k', 60, slow, () => true)]);
    expect([a, b, calls]).toEqual([1, 1, 1]);
    await cache.get('x', 60, async () => 0, () => true);
    await cache.get('y', 60, async () => 0, () => true);
    expect(cache.size).toBe(2);
    expect(await cache.get('k', 60, async () => 99, () => true)).toBe(99);
  });

  it('does not cache when the time is zero', async () => {
    const cache = new TtlCache(10, () => 0);
    let calls = 0;
    await cache.get('k', 0, async () => ++calls, () => true);
    await cache.get('k', 0, async () => ++calls, () => true);
    expect(calls).toBe(2);
    expect(cache.size).toBe(0);
  });
});

describe('prices', () => {
  it('shows only monthly prices with a known basis and a readable amount (K-75)', () => {
    expect(showablePrice({ amount: '900.00', basis: 'per_room', period: 'monthly' })).toBe(true);
    expect(showablePrice({ amount: 900, basis: 'per_person', period: 'monthly' })).toBe(true);
    expect(showablePrice({ amount: '900.00', basis: 'unknown', period: 'monthly' })).toBe(false);
    expect(showablePrice({ amount: '900.00', basis: 'per_room', period: 'weekly' })).toBe(false);
    expect(showablePrice({ amount: 'abc', basis: 'per_room', period: 'monthly' })).toBe(false);
    expect(showablePrice({ amount: '', basis: 'per_room', period: 'monthly' })).toBe(false);
    expect(showablePrice({ amount: -1, basis: 'per_room', period: 'monthly' })).toBe(false);
    expect(showableItems([{ price: { amount: '1', basis: 'per_bed', period: 'monthly' } }, { price: { amount: '1', basis: 'x', period: 'monthly' } }])).toHaveLength(1);
  });
});

describe('small rules', () => {
  it('an unknown advertiser type is not stated, never "agent"', () => {
    const d = dictionary('en');
    expect(L.advertiserType(d, 'agent')).toBe('Property agent');
    expect(L.advertiserType(d, 'unknown')).toBeNull();
    expect(L.policy(d, 'constructor')).toBeNull();
  });

  it('robots.txt keeps crawlers out of result pages once indexable', () => {
    expect(robotsTxt('https://s.example', true)).toContain('Disallow: /my/search\nDisallow: /en/search\n');
  });
});
