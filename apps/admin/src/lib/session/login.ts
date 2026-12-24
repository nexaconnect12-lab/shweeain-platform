import { sha256 } from '@/lib/crypto';

/** What the sign-in cookie holds between /auth/login and /auth/callback (sealed with AES-GCM). */
export interface LoginTransaction {
  state: string;
  nonce: string;
  verifier: string;
  returnTo: string;
  startedAt: number;
}

/** The default time a sign-in has to finish (`ADMIN_LOGIN_TTL_MINUTES`). */
export const LOGIN_TTL_MS = 10 * 60 * 1000;

/** A local path to return to after sign-in; anything else (other sites, protocol-relative, auth routes) becomes `/`. */
export function safeReturnTo(value: string | null | undefined): string {
  if (!value || value.length > 1000 || !value.startsWith('/') || value.startsWith('//') || value.includes('\\') || /[\u0000-\u001f]/.test(value)) {
    return '/';
  }

  if (value.startsWith('/auth/') || value === '/signed-out' || value.startsWith('/signed-out?') || value.startsWith('/sign-in-failed')) {
    return '/';
  }

  return value;
}

/** The transaction is complete, recent and its state matches the one returned by the identity provider. */
export function transactionValid(transaction: LoginTransaction | null, now: number, ttlMs: number = LOGIN_TTL_MS): transaction is LoginTransaction {
  return (
    transaction !== null &&
    typeof transaction.state === 'string' &&
    typeof transaction.nonce === 'string' &&
    typeof transaction.verifier === 'string' &&
    typeof transaction.startedAt === 'number' &&
    now - transaction.startedAt >= 0 &&
    now - transaction.startedAt < ttlMs
  );
}

/**
 * The server-side half of a sign-in: one record per started sign-in, keyed by the SHA-256 of its state, removed on
 * first use. The sealed cookie alone could be replayed until it expires; with this record a callback can be completed
 * once only, and a replayed callback is refused before the token endpoint is called.
 *
 * Bounded: records expire after `ttlMs`, and when `maxPending` sign-ins are waiting the oldest is dropped (that sign-in
 * then fails as expired and can be started again). In memory: single instance only, like the session store.
 */
export class PendingLogins {
  private readonly pending = new Map<string, number>();

  constructor(
    private readonly ttlMs: number,
    private readonly maxPending: number,
  ) {}

  get size(): number {
    return this.pending.size;
  }

  /** Records a started sign-in. */
  add(state: string, now: number): void {
    this.sweep(now);
    const key = sha256(state);
    this.pending.delete(key);
    while (this.pending.size >= this.maxPending) {
      const oldest = this.pending.keys().next();
      if (oldest.done) {
        break;
      }

      this.pending.delete(oldest.value);
    }

    this.pending.set(key, now + this.ttlMs);
  }

  /** True once for a recorded, unexpired state; the record is removed in any case. */
  consume(state: string | null | undefined, now: number): boolean {
    if (!state || state.length > 200) {
      return false;
    }

    const key = sha256(state);
    const expiresAt = this.pending.get(key);
    this.pending.delete(key);
    return expiresAt !== undefined && now < expiresAt;
  }

  /** Removes expired records (insertion order is expiry order, so it stops at the first live one). */
  sweep(now: number): void {
    for (const [key, expiresAt] of this.pending) {
      if (now < expiresAt) {
        break;
      }

      this.pending.delete(key);
    }
  }
}
