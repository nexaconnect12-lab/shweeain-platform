import { refuse } from '@/lib/server/actions';
import { clientAddress } from '@/lib/server/ratelimit';
import { runtime } from '@/lib/server/runtime';
import { authText } from '@/lib/strings';

/**
 * The per-client-address limit on /auth/* (`ADMIN_AUTH_RATE_LIMIT_PER_MINUTE`). Each route counts separately.
 * Back-channel logout is not limited (see its route).
 * Returns a 429 response when the client is over the limit, otherwise null.
 */
export function limitAuth(request: Request, route: 'login' | 'callback' | 'logout'): Response | null {
  const { config, authLimiter } = runtime();
  const wait = authLimiter.hit(`${route}:${clientAddress(request.headers, config.trustedProxyHops)}`, Date.now());
  if (wait === 0) {
    return null;
  }

  const response = refuse(429, authText.tooManyRequests);
  response.headers.set('Retry-After', String(wait));
  return response;
}
