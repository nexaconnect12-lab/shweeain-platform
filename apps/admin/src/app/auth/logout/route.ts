import { type NextRequest, NextResponse } from 'next/server';
import { CSRF_FIELD, csrfMatches, sameOrigin } from '@/lib/csrf';
import { refuse, seeOther } from '@/lib/server/actions';
import { limitAuth } from '@/lib/server/auth-limit';
import { cookieNames, runtime, sessionCookieOptions } from '@/lib/server/runtime';
import { escapeHtml } from '@/lib/server/html';
import { app, authText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/**
 * Sign-out (POST only, same origin, CSRF token): ends the server session, then the identity provider's session.
 *
 * The provider session ends through a form the browser POSTs to the end-session endpoint (`id_token_hint`,
 * `client_id`, `post_logout_redirect_uri`), so the ID token is never put in a URL. A small script from the portal
 * (allowed by the CSP nonce; no inline script) submits it at once; without JavaScript the person presses the button.
 * When the provider does not answer, only the portal session ends and /signed-out says so.
 */
export async function POST(request: NextRequest) {
  const limited = limitAuth(request, 'logout');
  if (limited) {
    return limited;
  }

  const { config, store, oidc } = runtime();
  if (!sameOrigin(request.headers, config.publicUrl)) {
    return refuse(403, authText.forbiddenRequest);
  }

  const names = cookieNames(config);
  const session = store.get(request.cookies.get(names.session)?.value, Date.now());
  if (!session) {
    const response = seeOther('/signed-out');
    response.cookies.set(names.session, '', { ...sessionCookieOptions(config), maxAge: 0 });
    return response;
  }

  let form: FormData;
  try {
    form = await request.formData();
  } catch {
    return refuse(400, authText.forbiddenRequest);
  }

  if (!csrfMatches(session.csrfToken, form.get(CSRF_FIELD))) {
    return refuse(403, authText.forbiddenRequest);
  }

  const idToken = session.idToken;
  store.destroy(session);
  const end = await oidc.endSession(idToken);
  if (end.kind === 'local') {
    // The reason code only: never the token or the provider's answer.
    console.warn(`Admin sign-out ended the portal session only (reason=${end.reason})`);
    const response = seeOther(`/signed-out?idp=${end.reason === 'idp_unreachable' ? 'unreachable' : 'unsupported'}`);
    response.cookies.set(names.session, '', { ...sessionCookieOptions(config), maxAge: 0 });
    return response;
  }

  const nonce = request.headers.get('x-nonce') ?? '';
  const fields = Object.entries(end.fields)
    .map(([name, value]) => `<input type="hidden" name="${escapeHtml(name)}" value="${escapeHtml(value)}">`)
    .join('');
  const html =
    `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="robots" content="noindex, nofollow">` +
    `<meta name="viewport" content="width=device-width, initial-scale=1"><title>${escapeHtml(authText.signingOutTitle)} · ${escapeHtml(app.title)}</title></head>` +
    `<body><main><h1>${escapeHtml(authText.signingOutTitle)}</h1><p>${escapeHtml(authText.signingOutBody)}</p>` +
    `<form id="end-session" method="post" action="${escapeHtml(end.action)}">${fields}<button type="submit">${escapeHtml(authText.signingOutButton)}</button></form>` +
    `</main><script nonce="${escapeHtml(nonce)}" src="/signout.js"></script></body></html>`;
  const response = new NextResponse(html, { status: 200, headers: { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' } });
  response.cookies.set(names.session, '', { ...sessionCookieOptions(config), maxAge: 0 });
  return response;
}
