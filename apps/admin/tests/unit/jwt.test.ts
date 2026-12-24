import { describe, expect, it } from 'vitest';
import { checkAccessTokenClaims, checkIdTokenClaims, decodeJwt, TokenError, verifyJwt } from '@/lib/oidc/jwt';
import { accessClaims, AUDIENCE, CLIENT, idClaims, ISSUER, keyPair, keySource, nowSeconds, sign } from './tokens';

const good = keyPair();
const other = keyPair();
const keys = keySource({ k1: good.publicKey });
const rules = () => ({ issuer: ISSUER, clientId: CLIENT, requiredAcr: 'mfa', now: nowSeconds() });

async function refused(fn: () => unknown | Promise<unknown>): Promise<string> {
  try {
    await fn();
  } catch (error) {
    expect(error).toBeInstanceOf(TokenError);
    return (error as TokenError).reason;
  }

  throw new Error('expected the token to be refused');
}

describe('RS256 signature', () => {
  it('accepts a token signed by the issuer key', async () => {
    const { payload } = await verifyJwt(sign(accessClaims(), good.privateKey), keys);
    expect(payload.sub).toBeDefined();
  });

  it('refuses a bad signature (another key)', async () => {
    expect(await refused(() => verifyJwt(sign(accessClaims(), other.privateKey), keys))).toBe('bad signature');
  });

  it('refuses a modified payload', async () => {
    const [h, , s] = sign(accessClaims(), good.privateKey).split('.');
    const forged = `${h}.${Buffer.from(JSON.stringify(accessClaims({ acr: 'mfa', sub: 'someone-else' }))).toString('base64url')}.${s}`;
    expect(await refused(() => verifyJwt(forged, keys))).toBe('bad signature');
  });

  it('refuses alg none and HS256, and unknown key IDs', async () => {
    expect(await refused(() => verifyJwt(sign(accessClaims(), good.privateKey, { alg: 'none', kid: 'k1' }), keys))).toBe('unexpected algorithm');
    expect(await refused(() => verifyJwt(sign(accessClaims(), good.privateKey, { alg: 'HS256', kid: 'k1' }), keys))).toBe('unexpected algorithm');
    expect(await refused(() => verifyJwt(sign(accessClaims(), good.privateKey, { alg: 'RS256', kid: 'other' }), keys))).toBe('unknown signing key');
  });

  it('refuses malformed tokens', async () => {
    expect(await refused(() => decodeJwt('a.b'))).toBe('malformed token');
    expect(await refused(() => decodeJwt('a.b.c'))).toMatch(/malformed/);
  });
});

describe('access token claims', () => {
  const check = (overrides: Record<string, unknown>) => () => checkAccessTokenClaims(accessClaims(overrides), { ...rules(), audience: AUDIENCE });

  it('accepts a good token', () => {
    expect(check({})).not.toThrow();
  });

  it('refuses the wrong issuer', async () => {
    expect(await refused(check({ iss: 'http://127.0.0.1:5998/realms/other' }))).toBe('wrong issuer');
  });

  it('refuses the wrong audience', async () => {
    expect(await refused(check({ aud: 'account' }))).toBe('wrong audience');
  });

  it('refuses tokens issued to another client (azp)', async () => {
    expect(await refused(check({ azp: 'shweeain-mobile' }))).toBe('wrong authorised party');
  });

  it('refuses expired tokens (beyond the 30 s skew)', async () => {
    expect(await refused(check({ exp: nowSeconds() - 31 }))).toBe('expired');
    expect(check({ exp: nowSeconds() - 10 })).not.toThrow();
  });

  it('refuses tokens without acr = mfa', async () => {
    expect(await refused(check({ acr: 'pwd' }))).toBe('multi-factor sign-in required');
    expect(await refused(check({ acr: undefined }))).toBe('multi-factor sign-in required');
    expect(await refused(check({ acr: '1' }))).toBe('multi-factor sign-in required');
  });

  it('refuses refresh or ID tokens used as access tokens', async () => {
    expect(await refused(check({ typ: 'Refresh' }))).toBe('not an access token');
  });

  it('refuses a token without a subject', async () => {
    expect(await refused(check({ sub: undefined }))).toBe('no subject');
  });
});

describe('ID token claims', () => {
  const check = (overrides: Record<string, unknown>, nonce = 'n-1') => () => checkIdTokenClaims(idClaims('n-1', overrides), { ...rules(), nonce });

  it('accepts a good token', () => {
    expect(check({})).not.toThrow();
  });

  it('on sign-in requires the multi-factor acr and an authentication within this sign-in', async () => {
    const signIn = (overrides: Record<string, unknown>) => () =>
      checkIdTokenClaims(idClaims('n-1', overrides), { ...rules(), nonce: 'n-1', authenticatedAfter: Math.floor(Date.now() / 1000) - 5 });
    expect(signIn({})).not.toThrow();
    expect(await refused(signIn({ acr: undefined }))).toBe('multi-factor sign-in required');
    expect(await refused(signIn({ auth_time: undefined }))).toBe('multi-factor sign-in required');
    expect(await refused(signIn({ auth_time: Math.floor(Date.now() / 1000) - 3600 }))).toBe('multi-factor sign-in required');
    expect(check({ acr: undefined, auth_time: undefined })).not.toThrow(); // refresh: acr only checked when present
  });

  it('refuses the wrong nonce', async () => {
    expect(await refused(check({}, 'n-2'))).toBe('wrong nonce');
    expect(await refused(check({ nonce: undefined }))).toBe('wrong nonce');
  });

  it('refuses the wrong audience and authorised party', async () => {
    expect(await refused(check({ aud: 'shweeain-mobile', azp: 'shweeain-mobile' }))).toBe('wrong audience');
    expect(await refused(check({ aud: [CLIENT, 'x'], azp: 'x' }))).toBe('wrong authorised party');
  });

  it('refuses the wrong issuer, expiry and a non-mfa acr', async () => {
    expect(await refused(check({ iss: 'https://evil.example/realms/shweeain' }))).toBe('wrong issuer');
    expect(await refused(check({ exp: nowSeconds() - 600 }))).toBe('expired');
    expect(await refused(check({ acr: 'pwd' }))).toBe('multi-factor sign-in required');
  });
});
