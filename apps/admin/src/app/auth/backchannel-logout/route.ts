import type { NextRequest } from 'next/server';
import { isOidcError } from '@/lib/oidc/client';
import { runtime } from '@/lib/server/runtime';

export const dynamic = 'force-dynamic';

/** A logout token is a few hundred bytes; anything much larger is refused unread. */
const MAX_BODY_BYTES = 16 * 1024;

function answer(status: 200 | 400, error?: string): Response {
  // Back-Channel Logout 1.0 §2.8: 200 on success, 400 with an error otherwise, never cached.
  return new Response(error ? JSON.stringify({ error }) : null, {
    status,
    headers: { 'Cache-Control': 'no-store', ...(error ? { 'Content-Type': 'application/json' } : {}) },
  });
}

/**
 * OpenID Connect back-channel logout: the identity provider POSTs a signed logout token when a provider session ends
 * (sign-out elsewhere, an administrator ending sessions, a disabled or suspended account). The token is validated
 * (signature, issuer, audience, age, event, no nonce, sid/sub; see OidcClient.validateLogoutToken), accepted once
 * (`jti`), and every portal session of that provider session or user ends at once.
 *
 * A server-to-server call: no cookies, CSRF token or Origin are involved; the signature is the authentication. There is
 * deliberately no per-address limit: every call comes from the provider's one address and is not retried, so refusing
 * one would leave a suspended person signed in. In production only the provider should reach this route.
 */
export async function POST(request: NextRequest) {
  const { config, oidc, store, logoutTokens } = runtime();
  const contentType = (request.headers.get('content-type') ?? '').split(';')[0]?.trim().toLowerCase();
  const length = Number(request.headers.get('content-length') ?? 'NaN');
  if (contentType !== 'application/x-www-form-urlencoded' || !Number.isInteger(length) || length < 0 || length > MAX_BODY_BYTES) {
    return answer(400, 'invalid_request');
  }

  let token: string | null;
  try {
    const text = await request.text();
    if (text.length > MAX_BODY_BYTES) {
      return answer(400, 'invalid_request');
    }

    token = new URLSearchParams(text).get('logout_token');
  } catch {
    return answer(400, 'invalid_request');
  }

  if (!token) {
    return answer(400, 'invalid_request');
  }

  let claims;
  try {
    claims = await oidc.validateLogoutToken(token, config.backchannelMaxAgeSeconds);
  } catch (error) {
    console.warn(`Admin back-channel logout refused: ${isOidcError(error) ? error.reason : 'unexpected error'}`);
    return answer(400, 'invalid_request');
  }

  const now = Date.now();
  if (!logoutTokens.firstUse(claims.jti, now)) {
    console.warn('Admin back-channel logout refused: token already used');
    return answer(400, 'invalid_request');
  }

  const ended = store.endProviderSession({ sid: claims.sid, sub: claims.sub });
  console.info(`Admin back-channel logout: ${ended} portal session(s) ended`);
  return answer(200);
}
