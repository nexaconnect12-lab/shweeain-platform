import { type NextRequest, NextResponse } from 'next/server';
import { type AdminConfig, config as adminConfig, isConfigError } from '@/lib/config';
import { contentSecurityPolicy } from '@/lib/csp';
import { authText } from '@/lib/strings';

/**
 * Runs before every page and route:
 * - refuses to serve anything when the configuration is invalid (fail closed);
 * - gives every response a Content-Security-Policy with a fresh nonce (Next.js puts it on its own scripts),
 *   `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow`, and HSTS on https;
 * - passes the nonce, a correlation ID and the current path to the server code as request headers.
 */
export function proxy(request: NextRequest) {
  let settings: AdminConfig;
  try {
    settings = adminConfig();
  } catch (error) {
    if (isConfigError(error)) {
      console.error(error.message);
    }

    return new NextResponse(`${authText.misconfiguredTitle}. ${authText.misconfiguredBody}`, {
      status: 500,
      headers: { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store', 'X-Robots-Tag': 'noindex, nofollow' },
    });
  }

  const nonce = Buffer.from(crypto.getRandomValues(new Uint8Array(16))).toString('base64');
  const csp = contentSecurityPolicy(nonce, { dev: process.env.NODE_ENV === 'development', https: settings.secure, identityOrigin: new URL(settings.issuer).origin });
  const requestHeaders = new Headers(request.headers);
  requestHeaders.set('x-nonce', nonce);
  requestHeaders.set('Content-Security-Policy', csp);
  // Always generated here: the ID reaches the audit log, so a client must not choose it.
  requestHeaders.set('x-correlation-id', crypto.randomUUID());
  requestHeaders.set('x-admin-path', `${request.nextUrl.pathname}${request.nextUrl.search}`.slice(0, 1000));
  const response = NextResponse.next({ request: { headers: requestHeaders } });
  response.headers.set('Content-Security-Policy', csp);
  response.headers.set('Cache-Control', 'no-store');
  response.headers.set('X-Robots-Tag', 'noindex, nofollow');
  if (settings.secure) {
    response.headers.set('Strict-Transport-Security', 'max-age=31536000');
  }

  return response;
}

export const config = {
  matcher: ['/((?!_next/static|_next/image|favicon.ico|icon.svg).*)'],
};
