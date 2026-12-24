import { type AdminConfig, config } from '@/lib/config';
import { Sealer } from '@/lib/crypto';
import { OidcClient } from '@/lib/oidc/client';
import { RateLimiter } from '@/lib/server/ratelimit';
import { PendingLogins } from '@/lib/session/login';
import { ReplayGuard } from '@/lib/session/replay';
import { SessionStore } from '@/lib/session/store';

interface Runtime {
  config: AdminConfig;
  store: SessionStore;
  sealer: Sealer;
  oidc: OidcClient;
  /** Started sign-ins (single use: removed when the callback arrives). */
  pendingLogins: PendingLogins;
  /** Per-client-address limit on /auth/*. */
  authLimiter: RateLimiter;
  /** Back-channel logout token IDs already accepted. */
  logoutTokens: ReplayGuard;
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
      pendingLogins: new PendingLogins(settings.loginTtlMinutes * 60_000, settings.loginMaxPending),
      authLimiter: new RateLimiter(settings.authRateLimitPerMinute),
      // Twice the accepted age plus the clock skew: a token old enough to fall out of the guard is refused as too old.
      logoutTokens: new ReplayGuard((settings.backchannelMaxAgeSeconds * 2 + 60) * 1000),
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

/**
 * The sign-in cookie. Lax: it must come back on the top-level redirect from the identity provider (another site in
 * production). Path=/ although only /auth/callback reads it: the `__Host-` prefix requires Path=/, and the prefix is
 * worth more than a narrower path (README "Security model", K-148). It is sealed, HttpOnly, short-lived, single use
 * on the server and cleared by the callback.
 */
export function loginCookieOptions(settings: AdminConfig) {
  return { httpOnly: true, secure: settings.secure, sameSite: 'lax' as const, path: '/', maxAge: settings.loginTtlMinutes * 60 };
}
