import { describe, expect, it } from 'vitest';
import { OidcClient, OidcError } from '@/lib/oidc/client';
import { BACKCHANNEL_LOGOUT_EVENT } from '@/lib/oidc/jwt';
import { accessClaims, AUDIENCE, CLIENT, idClaims, ISSUER, jwks, keyPair, nowSeconds, sign, SUBJECT } from './tokens';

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
      ui_locales: 'en',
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

  it('ends the provider session with a POST form (the ID token is a field, never in a URL)', async () => {
    const end = await new OidcClient(settings, fakeFetch(() => ({})).fetcher).endSession('id-token');
    expect(end).toEqual({
      kind: 'form',
      action: discovery.end_session_endpoint,
      fields: { client_id: CLIENT, post_logout_redirect_uri: settings.postLogoutRedirectUri, id_token_hint: 'id-token' },
    });
    expect(new URL((end as { action: string }).action).search).toBe('');
  });

  it('signs out locally with a reason code when the provider does not answer or offers no end-session endpoint', async () => {
    const down = (async () => {
      throw new TypeError('connect ECONNREFUSED');
    }) as typeof fetch;
    expect(await new OidcClient(settings, down).endSession('id-token')).toEqual({ kind: 'local', reason: 'idp_unreachable' });
    const noEnd = { ...discovery, end_session_endpoint: undefined };
    expect(await new OidcClient(settings, fakeFetch(() => ({}), { discovery: noEnd }).fetcher).endSession('id-token')).toEqual({ kind: 'local', reason: 'no_end_session_endpoint' });
  });

  it('checks that the provider answers at sign-out even when discovery is cached', async () => {
    let up = true;
    const { fetcher } = fakeFetch(() => ({}));
    const flaky = (async (input: RequestInfo | URL, init?: RequestInit) => {
      if (!up) throw new TypeError('connect ECONNREFUSED');
      return fetcher(input, init);
    }) as typeof fetch;
    const client = new OidcClient(settings, flaky);
    await client.getDiscovery();
    up = false;
    expect(await client.endSession('id-token')).toEqual({ kind: 'local', reason: 'idp_unreachable' });
    // The cached document still serves sign-in.
    expect((await client.getDiscovery()).issuer).toBe(ISSUER);
  });

  it('remembers a discovery failure for the failure cache time and shares one request between callers', async () => {
    let now = 1_800_000_000_000;
    let calls = 0;
    let up = false;
    const { fetcher } = fakeFetch(() => ({}));
    const counting = (async (input: RequestInfo | URL, init?: RequestInit) => {
      calls += 1;
      if (!up) throw new TypeError('connect ECONNREFUSED');
      return fetcher(input, init);
    }) as typeof fetch;
    const client = new OidcClient({ ...settings, oidcFailureCacheSeconds: 15 }, counting, () => now);
    expect(await oidcError(client.getDiscovery())).toBe('identity provider unreachable');
    expect(calls).toBe(1);
    up = true;
    now += 10_000;
    expect(await oidcError(client.getDiscovery())).toBe('identity provider unreachable');
    expect(calls).toBe(1);
    now += 6_000;
    const [a, b] = await Promise.all([client.getDiscovery(), client.getDiscovery()]);
    expect(a).toBe(b);
    expect(calls).toBe(2);
  });

  it('keeps the provider session ID (sid) from the ID token, also across a refresh without a new ID token', async () => {
    const withSid = () => tokenResponse('n', {}, { sid: 'provider-session-1' });
    const tokens = await new OidcClient(settings, fakeFetch(withSid).fetcher).exchangeCode('c', 'v', 'n', Date.now() - 1000);
    expect(tokens.sessionId).toBe('provider-session-1');
    const body = () => ({ access_token: sign(accessClaims(), key.privateKey), token_type: 'Bearer', expires_in: 300 });
    const refreshed = await new OidcClient(settings, fakeFetch(body).fetcher).refresh('r', SUBJECT, tokens.idToken);
    expect(refreshed.sessionId).toBe('provider-session-1');
  });

  describe('back-channel logout tokens', () => {
    const logout = (overrides: Record<string, unknown> = {}, signer = key.privateKey, header?: Record<string, unknown>) =>
      sign(
        Object.fromEntries(
          Object.entries({ iss: ISSUER, aud: CLIENT, iat: nowSeconds(), jti: 'jti-1', sid: 'provider-session-1', sub: SUBJECT, events: { [BACKCHANNEL_LOGOUT_EVENT]: {} }, ...overrides }).filter(([, v]) => v !== undefined),
        ),
        signer,
        header,
      );
    const client = () => new OidcClient(settings, fakeFetch(() => ({})).fetcher);

    it('accepts a valid token and returns sid, sub and jti', async () => {
      expect(await client().validateLogoutToken(logout(), 120)).toEqual({ sid: 'provider-session-1', sub: SUBJECT, jti: 'jti-1' });
      expect(await client().validateLogoutToken(logout({ sub: undefined }), 120)).toEqual({ sid: 'provider-session-1', sub: null, jti: 'jti-1' });
    });

    it('refuses a wrong signature, issuer, audience or authorised party', async () => {
      expect(await oidcError(client().validateLogoutToken(logout({}, stranger.privateKey), 120))).toBe('bad signature');
      expect(await oidcError(client().validateLogoutToken(logout({}, key.privateKey, { alg: 'none', kid: 'k1' }), 120))).toBe('unexpected algorithm');
      expect(await oidcError(client().validateLogoutToken(logout({ iss: 'https://evil.example/realms/shweeain' }), 120))).toBe('wrong issuer');
      expect(await oidcError(client().validateLogoutToken(logout({ aud: 'shweeain-mobile' }), 120))).toBe('wrong audience');
      expect(await oidcError(client().validateLogoutToken(logout({ azp: 'shweeain-mobile' }), 120))).toBe('wrong authorised party');
    });

    it('refuses an old, future or expired token', async () => {
      expect(await oidcError(client().validateLogoutToken(logout({ iat: nowSeconds() - 600 }), 120))).toBe('logout token too old');
      expect(await oidcError(client().validateLogoutToken(logout({ iat: nowSeconds() + 600 }), 120))).toBe('issued in the future');
      expect(await oidcError(client().validateLogoutToken(logout({ iat: undefined }), 120))).toBe('no issue time');
      expect(await oidcError(client().validateLogoutToken(logout({ exp: nowSeconds() - 600 }), 120))).toBe('expired');
    });

    it('refuses a token without the logout event, with a nonce (an ID token), without jti, or without sid and sub', async () => {
      expect(await oidcError(client().validateLogoutToken(logout({ events: undefined }), 120))).toBe('not a logout token');
      expect(await oidcError(client().validateLogoutToken(logout({ events: { [BACKCHANNEL_LOGOUT_EVENT]: 'yes' } }), 120))).toBe('not a logout token');
      expect(await oidcError(client().validateLogoutToken(logout({ events: { 'http://schemas.openid.net/event/other': {} } }), 120))).toBe('not a logout token');
      expect(await oidcError(client().validateLogoutToken(logout({ nonce: 'n' }), 120))).toBe('logout token has a nonce');
      expect(await oidcError(client().validateLogoutToken(logout({ jti: undefined }), 120))).toBe('logout token has no jti');
      expect(await oidcError(client().validateLogoutToken(logout({ sid: undefined, sub: undefined }), 120))).toBe('logout token has no sid or sub');
      expect(await oidcError(client().validateLogoutToken(sign(idClaims('n'), key.privateKey), 120))).toBe('not a logout token');
    });
  });
});
