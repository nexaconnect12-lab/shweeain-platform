import { type NextRequest, NextResponse } from 'next/server';
import { safeEqual } from '@/lib/crypto';
import { isOidcError } from '@/lib/oidc/client';
import { seeOther } from '@/lib/server/actions';
import { limitAuth } from '@/lib/server/auth-limit';
import { escapeHtml } from '@/lib/server/html';
import { cookieNames, loginCookieOptions, runtime, sessionCookieOptions } from '@/lib/server/runtime';
import { type LoginTransaction, safeReturnTo, transactionValid } from '@/lib/session/login';
import { app, authText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/**
 * Finishes sign-in: checks the state, exchanges the code (client secret + PKCE verifier), validates the ID and access
 * tokens (signature from the issuer's keys, issuer, audience and authorised party, lifetime, nonce, `acr` = mfa), and
 * starts a server-side session. Anything else is refused.
 */
export async function GET(request: NextRequest) {
  const limited = limitAuth(request, 'callback');
  if (limited) {
    return limited;
  }

  const { config, sealer, store, oidc, pendingLogins } = runtime();
  const names = cookieNames(config);
  const transaction = sealer.unseal<LoginTransaction>(request.cookies.get(names.login)?.value);
  const params = request.nextUrl.searchParams;
  const now = Date.now();

  const fail = (reason: 'cancelled' | 'expired' | 'mfa' | 'failed') => {
    const response = seeOther(`/sign-in-failed?reason=${reason}`);
    response.cookies.set(names.login, '', { ...loginCookieOptions(config), maxAge: 0 });
    return response;
  };

  const stateMatches = transaction !== null && typeof transaction.state === 'string' && safeEqual(params.get('state'), transaction.state);
  if (params.get('error')) {
    // The sign-in is over either way: its server-side record goes too.
    if (stateMatches && transaction) {
      pendingLogins.consume(transaction.state, now);
    }

    return fail('cancelled');
  }

  const code = params.get('code');
  if (!transactionValid(transaction, now, config.loginTtlMinutes * 60_000) || !code || code.length > 4096 || !stateMatches) {
    return fail('expired');
  }

  // Single use: the record is removed now, so a replayed callback (same cookie, state and code) is refused here,
  // before the token endpoint is called.
  if (!pendingLogins.consume(transaction.state, now)) {
    console.warn('Admin sign-in refused: login transaction already used or unknown');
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
