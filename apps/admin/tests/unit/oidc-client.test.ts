import { describe, expect, it } from 'vitest';
import { OidcClient, OidcError } from '@/lib/oidc/client';
import { accessClaims, AUDIENCE, CLIENT, idClaims, ISSUER, jwks, keyPair, sign } from './tokens';

const key = keyPair();
const stranger = keyPair();
const settings = {
  issuer: ISSUER,
  clientId: CLIENT,
  clientSecret: 'test-secret',
  apiAudience: AUDIENCE,
  requiredAcr: 'mfa',
  redirectUri: 'http://localhost:3001/auth/callback',
  postLogoutRedirectUri: 'http://localhost:3001/signed-out',
};

const discovery = {
  issuer: ISSUER,
  authorization_endpoint: `${ISSUER}/protocol/openid-connect/auth`,
  token_endpoint: `${ISSUER}/protocol/openid-connect/token`,
  jwks_uri: `${ISSUER}/protocol/openid-connect/certs`,
  end_session_endpoint: `${ISSUER}/protocol/openid-connect/logout`,
};

interface Call {
  url: string;
  init?: RequestInit;
}

function fakeFetch(token: () => unknown, overrides: { discovery?: unknown; jwks?: unknown; tokenStatus?: number } = {}) {
  const calls: Call[] = [];
  const fetcher = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    calls.push({ url, init });
    const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
    if (url.endsWith('/.well-known/openid-configuration')) return json(overrides.discovery ?? discovery);
    if (url === discovery.jwks_uri) return json(overrides.jwks ?? jwks(key.publicKey));
    if (url === discovery.token_endpoint) return json(token(), overrides.tokenStatus ?? 200);
    return json({}, 404);
  }) as typeof fetch;
  return { fetcher, calls };
}

function tokenResponse(nonce: string, access: Record<string, unknown> = {}, id: Record<string, unknown> = {}, signer = key.privateKey) {
  return {
    access_token: sign(accessClaims(access), signer),
    id_token: sign(idClaims(nonce, id), signer),
    refresh_token: 'refresh-1',
    token_type: 'Bearer',
    expires_in: 300,
    refresh_expires_in: 1800,
  };
}

async function oidcError(promise: Promise<unknown>): Promise<string> {
  try {
    await promise;
  } catch (error) {
    expect(error).toBeInstanceOf(OidcError);
    return (error as OidcError).reason;
  }

  throw new Error('expected an OidcError');
}

describe('OidcClient', () => {
  it('builds the authorization URL with PKCE S256 and acr_values=mfa', async () => {
    const { fetcher } = fakeFetch(() => ({}));
    const url = new URL(await new OidcClient(settings, fetcher).authorizationUrl({ state: 'st', nonce: 'no', challenge: 'ch' }));
    expect(url.origin + url.pathname).toBe(discovery.authorization_endpoint);
    expect(Object.fromEntries(url.searchParams)).toMatchObject({
      response_type: 'code',
      client_id: CLIENT,
      redirect_uri: settings.redirectUri,
      scope: 'openid',
      state: 'st',
      nonce: 'no',
      code_challenge: 'ch',
      code_challenge_method: 'S256',
      acr_values: 'mfa',
      prompt: 'login',
      max_age: '0',
    });
  });

  it('refuses a discovery document for another issuer', async () => {
    const { fetcher } = fakeFetch(() => ({}), { discovery: { ...discovery, issuer: 'https://evil.example/realms/shweeain' } });
    expect(await oidcError(new OidcClient(settings, fetcher).getDiscovery())).toMatch(/issuer/);
  });

  it('exchanges the code with the client secret and verifier and validates both tokens', async () => {
    const { fetcher, calls } = fakeFetch(() => tokenResponse('nonce-1'));
    const tokens = await new OidcClient(settings, fetcher).exchangeCode('code-1', 'verifier-1', 'nonce-1', Date.now() - 1000);
    expect(tokens.subject).toBe(accessClaims().sub);
    expect(tokens.refreshToken).toBe('refresh-1');
    expect(tokens.accessExpiresAt).toBeGreaterThan(Date.now());
    const call = calls.find((c) => c.url === discovery.token_endpoint);
    expect(call?.init?.method).toBe('POST');
    expect((call?.init?.headers as Record<string, string>).Authorization).toBe(`Basic ${Buffer.from(`${CLIENT}:test-secret`).toString('base64')}`);
    const form = new URLSearchParams(String(call?.init?.body));
    expect(Object.fromEntries(form)).toEqual({ grant_type: 'authorization_code', code: 'code-1', redirect_uri: settings.redirectUri, code_verifier: 'verifier-1' });
  });

  it('refuses an access token without acr = mfa', async () => {
    const { fetcher } = fakeFetch(() => tokenResponse('nonce-1', { acr: 'pwd' }, { acr: 'pwd' }));
    expect(await oidcError(new OidcClient(settings, fetcher).exchangeCode('c', 'v', 'nonce-1', Date.now() - 1000))).toBe('multi-factor sign-in required');
  });

  it('refuses a wrong nonce, a wrong signature and a token endpoint error', async () => {
    expect(await oidcError(new OidcClient(settings, fakeFetch(() => tokenResponse('other')).fetcher).exchangeCode('c', 'v', 'nonce-1', Date.now() - 1000))).toBe('wrong nonce');
    expect(await oidcError(new OidcClient(settings, fakeFetch(() => tokenResponse('nonce-1', {}, {}, stranger.privateKey)).fetcher).exchangeCode('c', 'v', 'nonce-1', Date.now() - 1000))).toBe(
      'bad signature',
    );
    expect(await oidcError(new OidcClient(settings, fakeFetch(() => ({ error: 'invalid_grant' }), { tokenStatus: 400 }).fetcher).exchangeCode('c', 'v', 'n', Date.now() - 1000))).toMatch(
      /invalid_grant/,
    );
  });

  it('refuses ID and access tokens for different subjects', async () => {
    const { fetcher } = fakeFetch(() => tokenResponse('n', {}, { sub: '00000000-0000-4000-8000-0000000000b2' }));
    expect(await oidcError(new OidcClient(settings, fetcher).exchangeCode('c', 'v', 'n', Date.now() - 1000))).toBe('subject mismatch');
  });

  it('refreshes, keeps the refresh token when none is returned, and refuses a changed subject', async () => {
    const body = () => ({ access_token: sign(accessClaims(), key.privateKey), token_type: 'Bearer', expires_in: 300 });
    const refreshed = await new OidcClient(settings, fakeFetch(body).fetcher).refresh('old-refresh', accessClaims().sub as string, 'old-id');
    expect(refreshed.refreshToken).toBe('old-refresh');
    expect(refreshed.idToken).toBe('old-id');
    expect(await oidcError(new OidcClient(settings, fakeFetch(body).fetcher).refresh('r', '00000000-0000-4000-8000-0000000000b2', 'old-id'))).toBe('subject changed');
  });

  it('builds the end-session URL with the ID token hint', async () => {
    const url = new URL(await new OidcClient(settings, fakeFetch(() => ({})).fetcher).endSessionUrl('id-token'));
    expect(url.searchParams.get('id_token_hint')).toBe('id-token');
    expect(url.searchParams.get('post_logout_redirect_uri')).toBe(settings.postLogoutRedirectUri);
  });
});
