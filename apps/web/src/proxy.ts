import { type NextRequest, NextResponse } from 'next/server';
import { readConfig } from '@/lib/config';
import { contentSecurityPolicy } from '@/lib/csp';
import { pickLanguage } from '@/lib/languages';
import { overLimit, waitPage } from '@/lib/limit';

const newNonce = () => Buffer.from(crypto.getRandomValues(new Uint8Array(16))).toString('base64');

/**
 * Runs before every page and route:
 * - a visitor over the limit per minute gets 429 and, for a page, a short text (src/lib/limit.ts);
 * - `/` redirects to `/my` or `/en` from the browser's Accept-Language (Myanmar when neither is asked for);
 * - every response gets a Content-Security-Policy with a fresh nonce (Next.js puts it on its own scripts);
 * - until the site is indexable (a production https address and SHWEEAIN_SITE_INDEXING=allow), every response says
 *   `X-Robots-Tag: noindex, nofollow` (D-02); with https, HSTS is sent.
 */
export function proxy(request: NextRequest) {
  const config = readConfig();
  const { pathname } = request.nextUrl;
  const over = overLimit(pathname, request.headers, config);
  let response: NextResponse;
  if (over) {
    const nonce = newNonce();
    response = new NextResponse(over.page ? waitPage(pathname, request.headers.get('accept-language'), nonce) : null, {
      status: 429,
      headers: { 'Retry-After': String(over.wait), 'Cache-Control': 'no-store' },
    });
    response.headers.set('Content-Security-Policy', contentSecurityPolicy(nonce, { dev: false, https: config.https }));
    if (over.page) {
      response.headers.set('Content-Type', 'text/html; charset=utf-8');
    }
  } else if (pathname === '/') {
    const target = request.nextUrl.clone();
    target.pathname = `/${pickLanguage(request.headers.get('accept-language'))}`;
    response = NextResponse.redirect(target, 302);
    response.headers.set('Vary', 'Accept-Language');
    response.headers.set('Cache-Control', 'private, no-cache');
  } else {
    const nonce = newNonce();
    const csp = contentSecurityPolicy(nonce, { dev: process.env.NODE_ENV === 'development', https: config.https });
    const requestHeaders = new Headers(request.headers);
    requestHeaders.set('x-nonce', nonce);
    requestHeaders.set('x-pathname', pathname); // for not-found pages, which get no params; replaces a visitor's own
    requestHeaders.set('Content-Security-Policy', csp);
    response = NextResponse.next({ request: { headers: requestHeaders } });
    response.headers.set('Content-Security-Policy', csp);
  }

  if (!config.indexable) {
    response.headers.set('X-Robots-Tag', 'noindex, nofollow');
  }

  if (config.https) {
    response.headers.set('Strict-Transport-Security', 'max-age=31536000');
  }

  return response;
}

export const config = {
  matcher: [
    // Prefetches too, so every response carries the CSP and X-Robots-Tag.
    '/((?!_next/static|_next/image|fonts/|favicon.ico|icon.svg).*)',
  ],
};
