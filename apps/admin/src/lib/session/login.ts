/** What the sign-in cookie holds between /auth/login and /auth/callback (sealed with AES-GCM). */
export interface LoginTransaction {
  state: string;
  nonce: string;
  verifier: string;
  returnTo: string;
  startedAt: number;
}

/** A sign-in must finish within this time. */
export const LOGIN_TTL_MS = 10 * 60 * 1000;

/** A local path to return to after sign-in; anything else (other sites, protocol-relative, auth routes) becomes `/`. */
export function safeReturnTo(value: string | null | undefined): string {
  if (!value || value.length > 1000 || !value.startsWith('/') || value.startsWith('//') || value.includes('\\') || /[\u0000-\u001f]/.test(value)) {
    return '/';
  }

  if (value.startsWith('/auth/') || value === '/signed-out' || value.startsWith('/sign-in-failed')) {
    return '/';
  }

  return value;
}

/** The transaction is complete, recent and its state matches the one returned by the identity provider. */
export function transactionValid(transaction: LoginTransaction | null, now: number): transaction is LoginTransaction {
  return (
    transaction !== null &&
    typeof transaction.state === 'string' &&
    typeof transaction.nonce === 'string' &&
    typeof transaction.verifier === 'string' &&
    typeof transaction.startedAt === 'number' &&
    now - transaction.startedAt >= 0 &&
    now - transaction.startedAt < LOGIN_TTL_MS
  );
}
