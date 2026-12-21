import { type AdminConfig, config } from '@/lib/config';
import { Sealer } from '@/lib/crypto';
import { OidcClient } from '@/lib/oidc/client';
import { SessionStore } from '@/lib/session/store';

interface Runtime {
  config: AdminConfig;
  store: SessionStore;
  sealer: Sealer;
  oidc: OidcClient;
}

// Next.js may load this module once per server bundle (pages, route handlers); keeping the singletons on globalThis
// gives every bundle in the process the same session store. Single instance only (README "Limitations").
const KEY = Symbol.for('shweeain.admin.runtime');
type Holder = typeof globalThis & { [KEY]?: Runtime };

/** The process-wide session store, sign-in sealer and OpenID Connect client. Throws when configuration is invalid. */
export function runtime(): Runtime {
  const holder = globalThis as Holder;
  if (!holder[KEY]) {
    const settings = config();
    holder[KEY] = {
      config: settings,
      store: new SessionStore({ idleMs: settings.idleMinutes * 60_000, absoluteMs: settings.maxHours * 3_600_000 }),
      sealer: new Sealer(),
      oidc: new OidcClient(settings),
    };
  }

  return holder[KEY];
}

/** Cookie names: the `__Host-` prefix (Secure, Path=/, no Domain) whenever the portal is served over https. */
export function cookieNames(settings: AdminConfig) {
  const prefix = settings.secure ? '__Host-' : '';
  return { session: `${prefix}shweeain_admin_session`, login: `${prefix}shweeain_admin_login` };
}

export function sessionCookieOptions(settings: AdminConfig) {
  // No Max-Age: a browser-session cookie; the server enforces the idle and absolute limits.
  return { httpOnly: true, secure: settings.secure, sameSite: 'strict' as const, path: '/' };
}

export function loginCookieOptions(settings: AdminConfig) {
  // Lax: the cookie must come back on the top-level redirect from the identity provider (another site in production).
  return { httpOnly: true, secure: settings.secure, sameSite: 'lax' as const, path: '/', maxAge: 600 };
}
