import { randomToken, sha256 } from '@/lib/crypto';
import type { KeptForm } from '@/lib/kept';
import type { TokenSet } from '@/lib/oidc/client';

/** A one-time message shown on the next page (the result of an action). */
export interface Flash {
  kind: 'success' | 'error';
  message: string;
}

/**
 * A signed-in staff session. It lives only in this server process's memory: tokens never reach the browser, which
 * holds only the random session ID. Single instance only (a restart signs everyone out; several instances would
 * need a shared store).
 */
export interface Session {
  /** SHA-256 of the cookie value (the store never keeps the raw ID). */
  key: string;
  subject: string;
  accessToken: string;
  accessExpiresAt: number;
  refreshToken: string | null;
  refreshExpiresAt: number | null;
  idToken: string;
  /** The provider's session ID (`sid`), matched by back-channel logout; null when the provider sent none. */
  providerSessionId: string | null;
  createdAt: number;
  lastSeenAt: number;
  /** Hard limit: never extended, not even by a refresh. */
  absoluteExpiresAt: number;
  csrfToken: string;
  roles: string[];
  permissions: string[];
  flash: Flash | null;
  /** The last refused form, until its page shows it again. */
  kept: KeptForm | null;
}

export interface SessionLimits {
  idleMs: number;
  absoluteMs: number;
}

/** Refreshes the access token this long before it expires. */
export const REFRESH_MARGIN_MS = 60_000;

export class SessionStore {
  private readonly sessions = new Map<string, Session>();
  private readonly refreshing = new Map<string, Promise<Session | null>>();

  constructor(private readonly limits: SessionLimits) {}

  get size(): number {
    return this.sessions.size;
  }

  /** Starts a session for validated tokens and returns the cookie value (256 random bits). */
  create(tokens: TokenSet, now: number): { id: string; session: Session } {
    this.sweep(now);
    const id = randomToken(32);
    const session: Session = {
      key: sha256(id),
      subject: tokens.subject,
      accessToken: tokens.accessToken,
      accessExpiresAt: tokens.accessExpiresAt,
      refreshToken: tokens.refreshToken,
      refreshExpiresAt: tokens.refreshExpiresAt,
      idToken: tokens.idToken,
      providerSessionId: tokens.sessionId ?? null,
      createdAt: now,
      lastSeenAt: now,
      absoluteExpiresAt: now + this.limits.absoluteMs,
      csrfToken: randomToken(32),
      roles: [],
      permissions: [],
      flash: null,
      kept: null,
    };
    this.sessions.set(session.key, session);
    return { id, session };
  }

  private expired(session: Session, now: number): boolean {
    return now >= session.absoluteExpiresAt || now - session.lastSeenAt >= this.limits.idleMs;
  }

  /** The live session for a cookie value, marked as used now; expired sessions are ended. */
  get(id: string | undefined | null, now: number): Session | null {
    if (!id || id.length > 100) {
      return null;
    }

    const key = sha256(id);
    const session = this.sessions.get(key);
    if (!session) {
      return null;
    }

    if (this.expired(session, now)) {
      this.sessions.delete(key);
      return null;
    }

    session.lastSeenAt = now;
    return session;
  }

  /** Ends a session (sign-out, failed refresh, API said the token is no longer valid). */
  destroy(session: Session | null | undefined): void {
    if (session) {
      this.sessions.delete(session.key);
      this.refreshing.delete(session.key);
    }
  }

  /**
   * Ends the sessions a back-channel logout names: with a `sid`, the sessions of that provider session (and of that
   * user when `sub` is given too); with only a `sub`, every session of that user. Returns how many ended.
   */
  endProviderSession(match: { sid: string | null; sub: string | null }): number {
    let ended = 0;
    for (const session of [...this.sessions.values()]) {
      const hit = match.sid
        ? session.providerSessionId === match.sid && (!match.sub || session.subject === match.sub)
        : match.sub !== null && session.subject === match.sub;
      if (hit) {
        this.destroy(session);
        ended += 1;
      }
    }

    return ended;
  }

  /** Removes every expired session. */
  sweep(now: number): void {
    for (const [key, session] of this.sessions) {
      if (this.expired(session, now)) {
        this.sessions.delete(key);
      }
    }
  }

  /**
   * Returns the session with an access token valid for at least {@link REFRESH_MARGIN_MS}, refreshing it with the
   * refresh token when needed (one refresh at a time per session). When the refresh fails, or there is no usable
   * refresh token, the session ends and null is returned.
   */
  async ensureFresh(session: Session, now: number, refresh: (session: Session) => Promise<TokenSet>): Promise<Session | null> {
    if (!this.sessions.has(session.key)) {
      return null;
    }

    if (session.accessExpiresAt - now > REFRESH_MARGIN_MS) {
      return session;
    }

    const pending = this.refreshing.get(session.key);
    if (pending) {
      return pending;
    }

    const run = (async () => {
      if (!session.refreshToken || (session.refreshExpiresAt !== null && session.refreshExpiresAt <= now)) {
        this.destroy(session);
        return null;
      }

      try {
        const tokens = await refresh(session);
        if (tokens.subject !== session.subject) {
          this.destroy(session);
          return null;
        }

        session.accessToken = tokens.accessToken;
        session.accessExpiresAt = tokens.accessExpiresAt;
        session.refreshToken = tokens.refreshToken;
        session.refreshExpiresAt = tokens.refreshExpiresAt;
        session.idToken = tokens.idToken;
        session.providerSessionId = tokens.sessionId ?? session.providerSessionId;
        return this.sessions.has(session.key) ? session : null;
      } catch {
        this.destroy(session);
        return null;
      } finally {
        this.refreshing.delete(session.key);
      }
    })();
    this.refreshing.set(session.key, run);
    return run;
  }
}
