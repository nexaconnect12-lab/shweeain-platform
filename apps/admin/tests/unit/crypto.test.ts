import { describe, expect, it } from 'vitest';
import { codeChallenge, codeVerifier, randomToken, safeEqual, Sealer } from '@/lib/crypto';
import { safeReturnTo, transactionValid } from '@/lib/session/login';

describe('PKCE, state and nonce', () => {
  it('creates 256-bit random tokens, base64url, never repeating', () => {
    const tokens = new Set(Array.from({ length: 200 }, () => randomToken()));
    expect(tokens.size).toBe(200);
    for (const t of tokens) {
      expect(t).toMatch(/^[A-Za-z0-9_-]{43}$/);
    }
  });

  it('creates verifiers of RFC 7636 length and alphabet', () => {
    const v = codeVerifier();
    expect(v.length).toBeGreaterThanOrEqual(43);
    expect(v.length).toBeLessThanOrEqual(128);
    expect(v).toMatch(/^[A-Za-z0-9._~-]+$/);
  });

  it('derives the S256 challenge (RFC 7636 appendix B test vector)', () => {
    expect(codeChallenge('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk')).toBe('E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM');
  });
});

describe('safeEqual', () => {
  it('matches equal strings only', () => {
    expect(safeEqual('abc', 'abc')).toBe(true);
    expect(safeEqual('abc', 'abd')).toBe(false);
    expect(safeEqual('abc', 'abcd')).toBe(false);
    expect(safeEqual('', '')).toBe(false);
    expect(safeEqual(null, 'a')).toBe(false);
  });
});

describe('Sealer', () => {
  const sealer = new Sealer();
  const value = { state: 's', nonce: 'n', verifier: 'v', returnTo: '/', startedAt: 1 };

  it('round-trips a value', () => {
    expect(sealer.unseal(sealer.seal(value))).toEqual(value);
  });

  it('refuses tampered, foreign and malformed values', () => {
    const sealed = sealer.seal(value);
    const [iv, tag, data] = sealed.split('.') as [string, string, string];
    const flipped = data.slice(0, -2) + (data.endsWith('A') ? 'BA' : 'AA');
    expect(sealer.unseal(`${iv}.${tag}.${flipped}`)).toBeNull();
    expect(new Sealer().unseal(sealed)).toBeNull();
    expect(sealer.unseal('not-sealed')).toBeNull();
    expect(sealer.unseal(undefined)).toBeNull();
  });
});

describe('sign-in transaction', () => {
  it('accepts only local return paths', () => {
    expect(safeReturnTo('/reports?status=open')).toBe('/reports?status=open');
    expect(safeReturnTo('https://evil.example/')).toBe('/');
    expect(safeReturnTo('//evil.example/')).toBe('/');
    expect(safeReturnTo('/\\evil.example')).toBe('/');
    expect(safeReturnTo('/auth/login')).toBe('/');
    expect(safeReturnTo(null)).toBe('/');
  });

  it('expires after ten minutes', () => {
    const t = { state: 's', nonce: 'n', verifier: 'v', returnTo: '/', startedAt: 1_000_000 };
    expect(transactionValid(t, 1_000_000 + 60_000)).toBe(true);
    expect(transactionValid(t, 1_000_000 + 600_000)).toBe(false);
    expect(transactionValid(null, 1)).toBe(false);
  });
});
