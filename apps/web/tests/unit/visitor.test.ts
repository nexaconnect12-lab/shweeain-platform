import { describe, expect, it, vi } from 'vitest';
import { readConfig } from '../../src/lib/config';
import { visitorAddress } from '../../src/lib/visitor';

vi.mock('next/headers', () => ({ headers: vi.fn() }));

describe('the visitor behind the proxies', () => {
  it('is what the trusted proxy added, never what the visitor wrote', () => {
    expect(visitorAddress('203.0.113.7', 1)).toBe('203.0.113.7');
    expect(visitorAddress('198.51.100.1, 203.0.113.7', 1)).toBe('203.0.113.7');
    expect(visitorAddress('198.51.100.1, 203.0.113.7, 10.0.0.2', 2)).toBe('203.0.113.7');
    expect(visitorAddress('2001:db8::7', 1)).toBe('2001:db8::7');
    expect(visitorAddress('::ffff:203.0.113.7', 1)).toBe('203.0.113.7');
  });

  it('is not known without a trusted proxy or a real address', () => {
    expect(visitorAddress('203.0.113.7', 0)).toBeNull();
    expect(visitorAddress('203.0.113.7', 2)).toBeNull();
    for (const value of [null, '', 'unknown', '203.0.113.7:4711', '999.1.1.1', '203.0.113.7,']) {
      expect(visitorAddress(value, 1)).toBeNull();
    }
  });

  it('trusts no proxy unless configured', () => {
    expect(readConfig({}).trustedProxyHops).toBe(0);
    expect(readConfig({ SHWEEAIN_TRUSTED_PROXY_HOPS: '1' }).trustedProxyHops).toBe(1);
    expect(readConfig({ SHWEEAIN_TRUSTED_PROXY_HOPS: 'all' }).trustedProxyHops).toBe(0);
  });
});
