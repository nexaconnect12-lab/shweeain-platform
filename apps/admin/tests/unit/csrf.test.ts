import { describe, expect, it } from 'vitest';
import { csrfMatches, sameOrigin } from '@/lib/csrf';

const ORIGIN = 'http://localhost:3001';

describe('sameOrigin', () => {
  it('accepts the portal origin only', () => {
    expect(sameOrigin(new Headers({ origin: ORIGIN }), ORIGIN)).toBe(true);
    expect(sameOrigin(new Headers({ origin: 'https://evil.example' }), ORIGIN)).toBe(false);
    expect(sameOrigin(new Headers({ origin: 'http://localhost:3002' }), ORIGIN)).toBe(false);
    expect(sameOrigin(new Headers({ origin: 'null' }), ORIGIN)).toBe(false);
  });

  it('falls back to Sec-Fetch-Site only when Origin is missing', () => {
    expect(sameOrigin(new Headers({ 'sec-fetch-site': 'same-origin' }), ORIGIN)).toBe(true);
    expect(sameOrigin(new Headers({ 'sec-fetch-site': 'same-site' }), ORIGIN)).toBe(false);
    expect(sameOrigin(new Headers({ 'sec-fetch-site': 'cross-site' }), ORIGIN)).toBe(false);
    expect(sameOrigin(new Headers(), ORIGIN)).toBe(false);
    expect(sameOrigin(new Headers({ origin: 'https://evil.example', 'sec-fetch-site': 'same-origin' }), ORIGIN)).toBe(false);
  });

  it('accepts Origin: null (no-referrer policy) only from the same origin', () => {
    expect(sameOrigin(new Headers({ origin: 'null', 'sec-fetch-site': 'same-origin' }), ORIGIN)).toBe(true);
    expect(sameOrigin(new Headers({ origin: 'null', 'sec-fetch-site': 'cross-site' }), ORIGIN)).toBe(false);
    expect(sameOrigin(new Headers({ origin: 'null' }), ORIGIN)).toBe(false);
  });
});

describe('csrfMatches', () => {
  it('requires the session token exactly', () => {
    expect(csrfMatches('token-1', 'token-1')).toBe(true);
    expect(csrfMatches('token-1', 'token-2')).toBe(false);
    expect(csrfMatches('token-1', null)).toBe(false);
    expect(csrfMatches('token-1', '')).toBe(false);
    expect(csrfMatches('', '')).toBe(false);
    expect(csrfMatches(undefined, 'x')).toBe(false);
    expect(csrfMatches('token-1', new File(['token-1'], 'f'))).toBe(false);
  });
});
