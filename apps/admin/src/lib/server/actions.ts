import { type NextRequest, NextResponse } from 'next/server';
import { apiRequest, errorMessage, isApiError } from '@/lib/api/client';
import { CSRF_FIELD, csrfMatches, sameOrigin } from '@/lib/csrf';
import { keepForm } from '@/lib/kept';
import { cookieNames, runtime } from '@/lib/server/runtime';
import type { Flash, Session } from '@/lib/session/store';
import { authText } from '@/lib/strings';

/** Largest form accepted (a reason code and a 1000-character note, with room to spare). */
const MAX_FORM_BYTES = 16 * 1024;

export const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function noStore<T extends Response>(response: T): T {
  response.headers.set('Cache-Control', 'no-store');
  return response;
}

export function refuse(status: number, text: string): Response {
  return noStore(new Response(text, { status, headers: { 'Content-Type': 'text/plain; charset=utf-8' } }));
}

/** A 303 to a local path of the portal (never another site). */
export function seeOther(path: string): NextResponse {
  const { config } = runtime();
  const local = path.startsWith('/') && !path.startsWith('//') && !path.startsWith('/\\') ? path : '/';
  return noStore(new NextResponse(null, { status: 303, headers: { Location: new URL(local, config.publicUrl).href } }));
}

export interface ActionContext {
  session: Session;
  form: FormData;
  /** Text field, trimmed; empty is null. */
  text(name: string): string | null;
  /** The page of this form when that is not the fallback: where a refused form is shown again. */
  formPage: string | null;
  /** POSTs to the admin API with the session's token and this request's correlation ID. */
  post<T>(path: string, body?: unknown): Promise<T | null>;
}

export interface ActionResult {
  flash: Flash;
  /** Local path to show next. */
  redirectTo: string;
}

/**
 * Runs a state-changing form POST: same-origin check, session, size limit, CSRF token tied to the session, fresh
 * access token. API errors become a readable message on `fallback` (the page the form was on), which shows what was
 * typed again (`takeKept`); a 401 ends the session.
 */
export async function handleAction(request: NextRequest, fallback: string, run: (ctx: ActionContext) => Promise<ActionResult>): Promise<Response> {
  const { config, store, oidc } = runtime();
  if (!sameOrigin(request.headers, config.publicUrl)) {
    return refuse(403, authText.forbiddenRequest);
  }

  const now = Date.now();
  const found = store.get(request.cookies.get(cookieNames(config).session)?.value, now);
  if (!found) {
    return seeOther(`/auth/login?returnTo=${encodeURIComponent(fallback)}`);
  }

  // Browsers always send Content-Length for forms; without it the body size is unknown, so it is refused.
  const length = Number(request.headers.get('content-length') ?? 'NaN');
  if (!Number.isInteger(length) || length < 0 || length > MAX_FORM_BYTES) {
    return refuse(413, authText.forbiddenRequest);
  }

  let form: FormData;
  try {
    form = await request.formData();
  } catch {
    return refuse(400, authText.forbiddenRequest);
  }

  if (!csrfMatches(found.csrfToken, form.get(CSRF_FIELD))) {
    return refuse(403, authText.forbiddenRequest);
  }

  const session = await store.ensureFresh(found, now, (s) => oidc.refresh(s.refreshToken ?? '', s.subject, s.idToken));
  if (!session) {
    return seeOther(`/auth/login?returnTo=${encodeURIComponent(fallback)}`);
  }

  // Generated per action, never taken from the request: it reaches the audit log.
  const correlationId = crypto.randomUUID();
  const context: ActionContext = {
    session,
    form,
    formPage: null,
    text(name) {
      const value = form.get(name);
      return typeof value === 'string' && value.trim() !== '' ? value.trim() : null;
    },
    post: (path, body) => apiRequest({ baseUrl: config.apiBaseUrl, accessToken: session.accessToken, correlationId, method: 'POST', path, body: body ?? {} }),
  };

  try {
    const result = await run(context);
    session.flash = result.flash;
    session.kept = null;
    return seeOther(result.redirectTo);
  } catch (error) {
    if (isApiError(error) && error.status === 401) {
      store.destroy(session);
      return seeOther(`/auth/login?returnTo=${encodeURIComponent(fallback)}`);
    }

    session.flash = { kind: 'error', message: (error instanceof Error && error.name === 'ActionInputError') ? error.message : errorMessage(error) };
    const [status, code] = isApiError(error) ? [error.status, error.code ?? ''] : [0, ''];
    session.kept = keepForm(request.nextUrl.pathname, form, status === 409 && code.endsWith('.changed'), now);
    // Not allowed, gone, already decided or partly done: the form's own page may no longer fit.
    const over = [403, 404, 409].includes(status) || code === 'admin.enforcement_failed';
    return seeOther(context.formPage !== null && !over ? context.formPage : fallback);
  }
}

/** A form value the portal refuses before calling the API (shown to the user as is). */
export class ActionInputError extends Error {
  override name = 'ActionInputError';
}
