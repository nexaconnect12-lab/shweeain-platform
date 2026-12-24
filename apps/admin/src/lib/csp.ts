/**
 * The Content-Security-Policy for one response. Scripts need the per-request nonce (Next.js adds it to its own); there
 * are no inline scripts. Forms may post to the portal and to the identity provider (the sign-out form; redirects that
 * follow a form, such as sign-in), nothing else; the portal cannot be framed.
 */
export function contentSecurityPolicy(nonce: string, options: { dev: boolean; https: boolean; identityOrigin: string | null }): string {
  const formTargets = ["'self'", ...(options.identityOrigin ? [options.identityOrigin] : [])].join(' ');
  const directives = [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' 'strict-dynamic'${options.dev ? " 'unsafe-eval'" : ''}`,
    `style-src 'self' ${options.dev ? "'unsafe-inline'" : `'nonce-${nonce}'`}`,
    "img-src 'self' data:",
    "font-src 'self'",
    "connect-src 'self'",
    "object-src 'none'",
    "base-uri 'none'",
    `form-action ${formTargets}`,
    "frame-ancestors 'none'",
    "manifest-src 'self'",
    ...(options.https ? ['upgrade-insecure-requests'] : []),
  ];
  return directives.join('; ');
}
