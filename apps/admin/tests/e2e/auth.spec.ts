import { apiCalls, csrfToken, expect, LISTING, NO_ACCESS, OIDC, PORTAL, signIn, test } from './fixtures';

test.describe('sign-in', () => {
  test('goes to the identity provider with PKCE and acr_values=mfa, then shows the dashboard', async ({ watched: page }) => {
    await signIn(page, '/reports?status=open');
    await expect(page).toHaveURL(`${PORTAL}/reports?status=open`);
    const stats = await (await page.request.get(`${OIDC}/__stats`)).json();
    expect(stats.lastAuthorization).toMatchObject({ client_id: 'shweeain-admin', code_challenge_method: 'S256', acr_values: 'mfa', response_type: 'code', scope: 'openid' });
    expect(stats.lastAuthorization.code_challenge).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(stats.tokens).toBe(1);

    // The browser holds only an opaque session ID: HttpOnly, SameSite=Strict; no token anywhere in the page.
    const cookies = await page.context().cookies(PORTAL);
    const session = cookies.find((c) => c.name === 'shweeain_admin_session');
    expect(session).toMatchObject({ httpOnly: true, sameSite: 'Strict', path: '/' });
    expect(session?.value).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(cookies.find((c) => c.name === 'shweeain_admin_login')).toBeUndefined();
    expect(await page.content()).not.toContain('eyJ');

    // The API received the bearer token and a correlation ID from the server.
    const calls = await apiCalls(page);
    expect(calls.length).toBeGreaterThan(0);
    expect(calls.every((c) => c.authorized && typeof c.correlationId === 'string' && c.correlationId.length >= 8)).toBe(true);
  });

  test('refuses a sign-in whose access token has no acr = mfa', async ({ watched: page }) => {
    await page.request.post(`${OIDC}/__next`, { data: { acr: 'pwd' } });
    await page.goto('/');
    await expect(page).toHaveURL(`${PORTAL}/sign-in-failed?reason=mfa`);
    await expect(page.getByRole('heading', { name: 'Sign-in failed' })).toBeVisible();
    await expect(page.getByText(/second factor was not used/)).toBeVisible();
    expect((await page.context().cookies(PORTAL)).find((c) => c.name === 'shweeain_admin_session')).toBeUndefined();
    expect(await apiCalls(page)).toEqual([]);
  });

  test('shows "no admin access" when the API refuses /me', async ({ watched: page }) => {
    await page.request.post(`${OIDC}/__next`, { data: { sub: NO_ACCESS } });
    await page.goto('/');
    await expect(page).toHaveURL(`${PORTAL}/no-access`);
    await expect(page.getByRole('heading', { name: 'Your account has no admin access' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
  });

  test('refuses a callback with a forged state', async ({ watched: page }) => {
    const response = await page.goto('/auth/callback?code=forged&state=forged');
    expect(response?.url()).toBe(`${PORTAL}/sign-in-failed?reason=expired`);
  });

  test('sends security headers on every page', async ({ watched: page }) => {
    await signIn(page);
    const response = await page.request.get('/');
    const h = response.headers();
    expect(h['content-security-policy']).toMatch(/script-src 'self' 'nonce-[A-Za-z0-9+/=]+' 'strict-dynamic'/);
    expect(h['content-security-policy']).toContain("frame-ancestors 'none'");
    expect(h['content-security-policy']).toContain(`form-action 'self' ${OIDC}`);
    expect(h['cache-control']).toContain('no-store');
    expect(h['x-robots-tag']).toBe('noindex, nofollow');
    expect(h['referrer-policy']).toBe('no-referrer');
    expect(h['x-content-type-options']).toBe('nosniff');
    expect(h['x-frame-options']).toBe('DENY');
    expect(h['x-powered-by']).toBeUndefined();
  });
});

test.describe('CSRF and origin checks', () => {
  test('refuses POSTs without the CSRF token, with a wrong one, or from another origin', async ({ watched: page }) => {
    await signIn(page, `/listings/${LISTING}`);
    const token = await csrfToken(page);
    expect(token).toMatch(/^[A-Za-z0-9_-]{43}$/);
    const url = `/listings/${LISTING}/decide`;

    const missing = await page.request.post(url, { form: { decision: 'approve' }, headers: { Origin: PORTAL }, maxRedirects: 0 });
    expect(missing.status()).toBe(403);
    const wrong = await page.request.post(url, { form: { decision: 'approve', csrf: 'x'.repeat(43) }, headers: { Origin: PORTAL }, maxRedirects: 0 });
    expect(wrong.status()).toBe(403);
    const foreign = await page.request.post(url, { form: { decision: 'approve', csrf: token }, headers: { Origin: 'https://evil.example' }, maxRedirects: 0 });
    expect(foreign.status()).toBe(403);
    const logout = await page.request.post('/auth/logout', { form: {}, headers: { Origin: PORTAL }, maxRedirects: 0 });
    expect(logout.status()).toBe(403);

    expect((await apiCalls(page)).filter((c) => c.method === 'POST')).toEqual([]);

    // The same request with the token and the portal origin is accepted.
    const ok = await page.request.post(url, { form: { decision: 'approve', csrf: token }, headers: { Origin: PORTAL }, maxRedirects: 0 });
    expect(ok.status()).toBe(303);
    expect((await apiCalls(page)).filter((c) => c.method === 'POST').map((c) => c.path)).toEqual([`/admin/v1/listings/${LISTING}/approve`]);
  });

  test('accepts only POST for sign-out', async ({ watched: page }) => {
    await signIn(page);
    const response = await page.request.get('/auth/logout', { maxRedirects: 0 });
    expect(response.status()).toBe(405);
    await page.goto('/');
    await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
  });
});

test.describe('sign-out', () => {
  test('ends the server session, then the provider session with a POSTed ID token hint (never in a URL)', async ({ watched: page }) => {
    await signIn(page);
    const urls: string[] = [];
    page.on('request', (r) => urls.push(r.url()));
    const before = (await page.context().cookies(PORTAL)).find((c) => c.name === 'shweeain_admin_session');
    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page).toHaveURL(`${PORTAL}/signed-out`);
    await expect(page.getByRole('heading', { name: 'You are signed out' })).toBeVisible();
    const stats = await (await page.request.get(`${OIDC}/__stats`)).json();
    expect(stats.logouts).toEqual([{ method: 'POST', idTokenHint: true, hintInUrl: false, clientId: 'shweeain-admin', postLogout: `${PORTAL}/signed-out` }]);
    expect(urls.filter((u) => u.includes('id_token_hint') || u.includes('eyJ'))).toEqual([]);
    await expect(page.locator('main').getByRole('alert')).toHaveCount(0);

    // The old session ID no longer works.
    expect(before).toBeDefined();
    await page.context().addCookies([{ ...before!, expires: -1 }]);
    const response = await page.request.get('/', { maxRedirects: 0 });
    expect(response.status()).toBe(307);
    expect(response.headers().location).toContain('/auth/login');
  });
});
