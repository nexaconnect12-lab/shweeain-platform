/**
 * Checks the configuration when the server starts: an invalid configuration stops the server (fail closed) instead
 * of serving a portal that cannot sign anyone in safely. src/proxy.ts refuses every request as a second line.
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
  }
}
