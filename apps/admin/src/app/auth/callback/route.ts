import { type NextRequest, NextResponse } from 'next/server';
import { safeEqual } from '@/lib/crypto';
import { isOidcError } from '@/lib/oidc/client';
import { seeOther } from '@/lib/server/actions';
import { cookieNames, loginCookieOptions, runtime, sessionCookieOptions } from '@/lib/server/runtime';
import { type LoginTransaction, safeReturnTo, transactionValid } from '@/lib/session/login';
import { app, authText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
}

/**
 * Finishes sign-in: checks the state, exchanges the code (client secret + PKCE verifier), validates the ID and access
 * tokens (signature from the issuer's keys, issuer, audience and authorised party, lifetime, nonce, `acr` = mfa), and
 * starts a server-side session. Anything else is refused.
 */
export async function GET(request: NextRequest) {
  const { config, sealer, store, oidc } = runtime();
  const names = cookieNames(config);
  const transaction = sealer.unseal<LoginTransaction>(request.cookies.get(names.login)?.value);
  const params = request.nextUrl.searchParams;
  const now = Date.now();

  const fail = (reason: 'cancelled' | 'expired' | 'mfa' | 'failed') => {
    const response = seeOther(`/sign-in-failed?reason=${reason}`);
    response.cookies.set(names.login, '', { ...loginCookieOptions(config), maxAge: 0 });
    return response;
  };

  if (params.get('error')) {
    return fail('cancelled');
  }

  const code = params.get('code');
  if (!transactionValid(transaction, now) || !code || code.length > 4096 || !safeEqual(params.get('state'), transaction.state)) {
    return fail('expired');
  }

  let tokens;
  try {
    tokens = await oidc.exchangeCode(code, transaction.verifier, transaction.nonce, transaction.startedAt);
  } catch (error) {
    const reason = isOidcError(error) ? error.reason : 'unexpected error';
    console.warn(`Admin sign-in refused: ${reason}`);
    return fail(reason === 'multi-factor sign-in required' ? 'mfa' : 'failed');
  }

  // A new session ID at every sign-in (no fixation); any earlier session in this browser ends.
  store.destroy(store.get(request.cookies.get(names.session)?.value, now));
  const { id } = store.create(tokens, now);

  // A page rather than a redirect: the session cookie is SameSite=Strict, and a redirect chain that started at the
  // identity provider (another site in production) would not send it on the next request.
  const target = escapeHtml(safeReturnTo(transaction.returnTo));
  const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="robots" content="noindex, nofollow"><meta http-equiv="refresh" content="0;url=${target}"><title>${escapeHtml(authText.continueTitle)} · ${escapeHtml(app.title)}</title></head><body><main><h1>${escapeHtml(authText.continueTitle)}</h1><p><a href="${target}">${escapeHtml(authText.continueLink)}</a></p></main></body></html>`;
  const response = new NextResponse(html, { status: 200, headers: { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' } });
  response.cookies.set(names.session, id, sessionCookieOptions(config));
  response.cookies.set(names.login, '', { ...loginCookieOptions(config), maxAge: 0 });
  return response;
}
