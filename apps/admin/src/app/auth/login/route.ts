import { type NextRequest, NextResponse } from 'next/server';
import { codeChallenge, codeVerifier, randomToken } from '@/lib/crypto';
import { isOidcError } from '@/lib/oidc/client';
import { seeOther } from '@/lib/server/actions';
import { cookieNames, loginCookieOptions, runtime } from '@/lib/server/runtime';
import { type LoginTransaction, safeReturnTo } from '@/lib/session/login';

export const dynamic = 'force-dynamic';

/**
 * Starts the authorization code + PKCE sign-in: a fresh state, nonce and verifier go into a short-lived, encrypted,
 * HttpOnly cookie, and the browser goes to the identity provider, which asks for the password and a one-time code.
 */
export async function GET(request: NextRequest) {
  const { config, sealer, oidc } = runtime();
  const transaction: LoginTransaction = {
    state: randomToken(32),
    nonce: randomToken(32),
    verifier: codeVerifier(),
    returnTo: safeReturnTo(request.nextUrl.searchParams.get('returnTo')),
    startedAt: Date.now(),
  };

  let target: string;
  try {
    target = await oidc.authorizationUrl({ state: transaction.state, nonce: transaction.nonce, challenge: codeChallenge(transaction.verifier) });
  } catch (error) {
    console.error(`Admin sign-in could not start: ${isOidcError(error) ? error.reason : 'unexpected error'}`);
    return seeOther('/sign-in-failed?reason=failed');
  }

  const response = NextResponse.redirect(target, 303);
  response.headers.set('Cache-Control', 'no-store');
  response.cookies.set(cookieNames(config).login, sealer.seal(transaction), loginCookieOptions(config));
  return response;
}
