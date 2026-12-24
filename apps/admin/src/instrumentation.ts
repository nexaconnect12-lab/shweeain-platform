/**
 * Runs once when the server starts, before it handles requests:
 * - checks the configuration: an invalid configuration stops the server (fail closed) instead of serving a portal that
 *   cannot sign anyone in safely. src/proxy.ts refuses every request as a second line;
 * - records each request's TCP peer address in a header that clients cannot set (the /auth rate limit keys on it;
 *   route handlers have no access to the socket).
 */
export async function register() {
  if (process.env.NEXT_RUNTIME === 'nodejs') {
    const { readConfig, isConfigError } = await import('@/lib/config');
    try {
      readConfig();
    } catch (error) {
      if (isConfigError(error)) {
        console.error(error.message);
        process.exit(1);
      }

      throw error;
    }

    const [{ Server }, { stampPeerAddress }] = await Promise.all([import('node:http'), import('@/lib/server/ratelimit')]);
    stampPeerAddress(Server.prototype as unknown as Parameters<typeof stampPeerAddress>[0]);
  }
}
