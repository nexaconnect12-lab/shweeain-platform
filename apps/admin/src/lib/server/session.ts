import { cookies, headers } from 'next/headers';
import { redirect } from 'next/navigation';
import { cache } from 'react';
import { apiRequest, isApiError } from '@/lib/api/client';
import type { AdminMe } from '@/lib/api/types';
import { cookieNames, runtime } from '@/lib/server/runtime';
import { isKeptFor, type KeptForm } from '@/lib/kept';
import type { Flash, Session } from '@/lib/session/store';

/** The current request's correlation ID (set or passed through by src/proxy.ts). */
export async function correlationId(): Promise<string> {
  return (await headers()).get('x-correlation-id') ?? crypto.randomUUID();
}

/** Where to come back to after signing in: the current page (set by src/proxy.ts), only ever a local path. */
async function loginUrl(): Promise<string> {
  const current = (await headers()).get('x-admin-path') ?? '/';
  return `/auth/login?returnTo=${encodeURIComponent(current)}`;
}

/** The live session for this request, with an access token refreshed when it is about to expire; null when signed out. */
export const currentSession = cache(async (): Promise<Session | null> => {
  const { config, store, oidc } = runtime();
  const id = (await cookies()).get(cookieNames(config).session)?.value;
  const now = Date.now();
  const session = store.get(id, now);
  if (!session) {
    return null;
  }

  return store.ensureFresh(session, now, (s) => oidc.refresh(s.refreshToken ?? '', s.subject, s.idToken));
});

export async function requireSession(): Promise<Session> {
  const session = await currentSession();
  if (!session) {
    redirect(await loginUrl());
  }

  return session;
}

/** Calls the admin API for a page. A 401 ends the session and sends the user to sign in; other errors are thrown. */
export async function adminGet<T>(path: string): Promise<T> {
  const session = await requireSession();
  try {
    const result = await apiRequest<T>({ baseUrl: runtime().config.apiBaseUrl, accessToken: session.accessToken, correlationId: await correlationId(), method: 'GET', path });
    return result as T;
  } catch (error) {
    if (isApiError(error) && error.status === 401) {
      runtime().store.destroy(session);
      redirect(await loginUrl());
    }

    throw error;
  }
}

/**
 * The signed-in administrator from GET /admin/v1/me (once per request): roles and permissions decide which controls
 * are shown (the API enforces them anyway). A 403 means the account has no admin access.
 */
export const currentAdmin = cache(async (): Promise<{ session: Session; me: AdminMe }> => {
  const session = await requireSession();
  let me: AdminMe;
  try {
    me = await adminGet<AdminMe>('/admin/v1/me');
  } catch (error) {
    if (isApiError(error) && error.status === 403) {
      redirect(error.code === 'admin.actor_suspended' ? '/no-access?reason=suspended' : '/no-access');
    }

    throw error;
  }

  session.roles = Array.isArray(me.roles) ? me.roles : [];
  session.permissions = Array.isArray(me.permissions) ? me.permissions : [];
  return { session, me: { ...me, roles: session.roles, permissions: session.permissions } };
});

export async function can(permission: string): Promise<boolean> {
  return (await currentAdmin()).me.permissions.includes(permission);
}

/** The one-time message left by the last action, removed as it is read. */
export async function takeFlash(): Promise<Flash | null> {
  const session = await currentSession();
  if (!session?.flash) {
    return null;
  }

  const flash = session.flash;
  session.flash = null;
  return flash;
}

/**
 * What the form sent to `action` contained when it was refused, removed as it is read. Ask only when the form is
 * shown: while its page cannot load, the values wait.
 */
export async function takeKept(action: string, part: string | null = null): Promise<KeptForm | null> {
  const session = await currentSession();
  const kept = session?.kept;
  if (!kept || !isKeptFor(kept, action, part, Date.now())) {
    return null;
  }

  session.kept = null;
  return kept;
}
