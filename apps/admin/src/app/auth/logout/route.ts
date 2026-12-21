import { type NextRequest, NextResponse } from 'next/server';
import { CSRF_FIELD, csrfMatches, sameOrigin } from '@/lib/csrf';
import { refuse, seeOther } from '@/lib/server/actions';
import { cookieNames, runtime, sessionCookieOptions } from '@/lib/server/runtime';
import { authText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Sign-out (POST only, same origin, CSRF token): ends the server session, then the identity provider's session. */
export async function POST(request: NextRequest) {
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
  const response = NextResponse.redirect(await oidc.endSessionUrl(idToken), 303);
  response.headers.set('Cache-Control', 'no-store');
  response.cookies.set(names.session, '', { ...sessionCookieOptions(config), maxAge: 0 });
  return response;
}
