// K-148: sign-out when the provider is down, single-use sign-in transactions, the /auth rate limit and back-channel
// logout. Against the mock OpenID Connect provider (tests/mock-oidc), which can play an outage and sign logout tokens.
import { expect, OIDC, PORTAL, signIn, test } from './fixtures';

async function logoutToken(page: import('@playwright/test').Page, claims: Record<string, unknown> = {}): Promise<string> {
  return ((await (await page.request.post(`${OIDC}/__logout-token`, { data: claims })).json()) as { token: string }).token;
}

async function signedIn(page: import('@playwright/test').Page): Promise<boolean> {
  return (await page.request.get('/', { maxRedirects: 0 })).status() === 200;
}

test.describe('sign-out when the identity provider is unreachable', () => {
  test('ends the portal session and says the provider session may still be active', async ({ watched: page }) => {
    await signIn(page);
    await page.request.post(`${OIDC}/__down`, { data: { down: true } });
    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page).toHaveURL(`${PORTAL}/signed-out?idp=unreachable`);
    await expect(page.locator('main').getByRole('alert')).toContainText('Your identity provider session may still be active');
    expect(await signedIn(page)).toBe(false);
    const stats = await (await page.request.get(`${OIDC}/__stats`)).json();
    expect(stats.logouts).toEqual([]);

    // Back up: signing in works again (the cached discovery document still serves sign-in).
    await page.request.post(`${OIDC}/__down`, { data: { down: false } });
    await signIn(page);
  });
});

test.describe('single-use sign-in transactions', () => {
  test('a replayed callback (same cookie, state and code) is refused without calling the token endpoint', async ({ watched: page }) => {
    const start = await page.request.get('/auth/login', { maxRedirects: 0 });
    expect(start.status()).toBe(303);
    const loginCookie = (await page.context().cookies(PORTAL)).find((c) => c.name === 'shweeain_admin_login');
    expect(loginCookie).toBeDefined();
    const atProvider = await page.request.get(start.headers().location ?? '', { maxRedirects: 0 });
    expect(atProvider.status()).toBe(302);
    const callback = atProvider.headers().location ?? '';
    expect(callback).toContain('/auth/callback?code=');

    const first = await page.request.get(callback, { maxRedirects: 0 });
    expect(first.status()).toBe(200);
    expect((await (await page.request.get(`${OIDC}/__stats`)).json()).tokens).toBe(1);

    // An attacker who captured the request replays it with the sealed cookie.
    await page.context().addCookies([loginCookie!]);
    const replay = await page.request.get(callback, { maxRedirects: 0 });
    expect(replay.status()).toBe(303);
    expect(replay.headers().location).toBe(`${PORTAL}/sign-in-failed?reason=expired`);
    expect((await (await page.request.get(`${OIDC}/__stats`)).json()).tokens).toBe(1);
  });
});

test.describe('/auth rate limit', () => {
  test('refuses a client address over the limit with 429 and Retry-After; other addresses are unaffected', async ({ watched: page }) => {
    const from = (address: string) => page.request.get('/auth/callback?code=x&state=y', { maxRedirects: 0, headers: { 'X-Forwarded-For': address } });
    for (let i = 0; i < 150; i += 1) {
      expect((await from('203.0.113.50')).status()).toBe(303);
    }

    const limited = await from('203.0.113.50');
    expect(limited.status()).toBe(429);
    expect(Number(limited.headers()['retry-after'])).toBeGreaterThan(0);
    expect(limited.headers()['cache-control']).toContain('no-store');
    // Entries left of the trusted proxy's are written by the client and do not change the address.
    expect((await from('198.51.100.9, 203.0.113.50')).status()).toBe(429);
    expect((await from('203.0.113.51')).status()).toBe(303);
  });
});

test.describe('back-channel logout', () => {
  test('a valid logout token for the provider session ends the portal session at once', async ({ watched: page }) => {
    await signIn(page);
    const post = (token: string) => page.request.post('/auth/backchannel-logout', { form: { logout_token: token }, maxRedirects: 0 });

    // Refused, and the session stays: a nonce (ID token), another audience, no logout event, a stale iat, garbage.
    for (const claims of [{ nonce: 'n' }, { aud: 'shweeain-mobile' }, { events: null }, { iat: Math.floor(Date.now() / 1000) - 3600 }]) {
      const response = await post(await logoutToken(page, claims));
      expect(response.status()).toBe(400);
      expect(response.headers()['cache-control']).toContain('no-store');
    }

    expect((await post('not-a-token')).status()).toBe(400);
    expect((await page.request.post('/auth/backchannel-logout', { data: { logout_token: 'x' } })).status()).toBe(400);
    expect(await signedIn(page)).toBe(true);

    // Another provider session: accepted, nothing ends.
    expect((await post(await logoutToken(page, { sid: 'another-session', sub: null }))).status()).toBe(200);
    expect(await signedIn(page)).toBe(true);

    const token = await logoutToken(page);
    const accepted = await post(token);
    expect(accepted.status()).toBe(200);
    expect(accepted.headers()['cache-control']).toContain('no-store');
    const after = await page.request.get('/', { maxRedirects: 0 });
    expect(after.status()).toBe(307);
    expect(after.headers().location).toContain('/auth/login');

    // The same token again is a replay.
    expect((await post(token)).status()).toBe(400);
  });
});
