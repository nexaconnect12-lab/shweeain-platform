import { createPublicKey, type KeyObject, verify } from 'node:crypto';
import { safeEqual } from '@/lib/crypto';

/** Why a token was refused. Never contains the token itself. */
export class TokenError extends Error {
  constructor(public readonly reason: string) {
    super(`Token refused: ${reason}`);
    this.name = 'TokenError';
  }
}

export interface JwtHeader {
  alg?: string;
  kid?: string;
  typ?: string;
}

export type JwtPayload = Record<string, unknown>;

export interface Jwk {
  kty?: string;
  kid?: string;
  use?: string;
  alg?: string;
  n?: string;
  e?: string;
}

/** Finds the issuer's public key for a key ID (the JWKS from discovery). */
export interface KeySource {
  getKey(kid: string | undefined): Promise<KeyObject | null>;
}

function part(text: string, what: string): unknown {
  try {
    return JSON.parse(Buffer.from(text, 'base64url').toString('utf8'));
  } catch {
    throw new TokenError(`malformed ${what}`);
  }
}

export function decodeJwt(token: string): { header: JwtHeader; payload: JwtPayload; signingInput: string; signature: Buffer } {
  if (typeof token !== 'string' || token.length > 16_384) {
    throw new TokenError('malformed token');
  }

  const parts = token.split('.');
  if (parts.length !== 3 || parts.some((p) => !/^[A-Za-z0-9_-]+$/.test(p))) {
    throw new TokenError('malformed token');
  }

  const [h, p, s] = parts as [string, string, string];
  const header = part(h, 'header');
  const payload = part(p, 'payload');
  if (!header || typeof header !== 'object' || !payload || typeof payload !== 'object' || Array.isArray(payload)) {
    throw new TokenError('malformed token');
  }

  return { header: header as JwtHeader, payload: payload as JwtPayload, signingInput: `${h}.${p}`, signature: Buffer.from(s, 'base64url') };
}

/** An RSA signing key from a JWK, or null when the JWK is not an RS256 signing key. */
export function rsaKeyFromJwk(jwk: Jwk): KeyObject | null {
  if (jwk.kty !== 'RSA' || !jwk.n || !jwk.e || (jwk.use && jwk.use !== 'sig') || (jwk.alg && jwk.alg !== 'RS256')) {
    return null;
  }

  try {
    return createPublicKey({ key: { kty: 'RSA', n: jwk.n, e: jwk.e }, format: 'jwk' });
  } catch {
    return null;
  }
}

/** Checks the RS256 signature (the only algorithm accepted) and returns the decoded token. */
export async function verifyJwt(token: string, keys: KeySource): Promise<{ header: JwtHeader; payload: JwtPayload }> {
  const { header, payload, signingInput, signature } = decodeJwt(token);
  if (header.alg !== 'RS256') {
    throw new TokenError('unexpected algorithm');
  }

  const key = await keys.getKey(header.kid);
  if (!key) {
    throw new TokenError('unknown signing key');
  }

  if (!verify('sha256', Buffer.from(signingInput, 'ascii'), key, signature)) {
    throw new TokenError('bad signature');
  }

  return { header, payload };
}

export interface ClaimRules {
  issuer: string;
  clientId: string;
  requiredAcr: string;
  /** Seconds since the Unix epoch. */
  now: number;
  skewSeconds?: number;
}

function audiences(payload: JwtPayload): string[] {
  const aud = payload.aud;
  if (typeof aud === 'string') {
    return [aud];
  }

  return Array.isArray(aud) ? aud.filter((a): a is string => typeof a === 'string') : [];
}

function checkCommon(payload: JwtPayload, rules: ClaimRules): void {
  const skew = rules.skewSeconds ?? 30;
  if (payload.iss !== rules.issuer) {
    throw new TokenError('wrong issuer');
  }

  if (typeof payload.exp !== 'number' || payload.exp + skew <= rules.now) {
    throw new TokenError('expired');
  }

  if (typeof payload.iat === 'number' && payload.iat - skew > rules.now) {
    throw new TokenError('issued in the future');
  }

  if (typeof payload.nbf === 'number' && payload.nbf - skew > rules.now) {
    throw new TokenError('not yet valid');
  }

  if (typeof payload.sub !== 'string' || payload.sub.length === 0) {
    throw new TokenError('no subject');
  }
}

/**
 * ID token rules (OpenID Connect Core §3.1.3.7): issuer, audience contains the client (and `azp` is the client when
 * present or when there are several audiences), lifetime, the nonce from this sign-in when one is expected, and the
 * multi-factor `acr` when the token carries one. On sign-in (`authenticatedAfter` set) the `acr` is required and
 * `auth_time` must fall within this sign-in, so a reused provider session cannot stand in for password and code.
 */
export function checkIdTokenClaims(payload: JwtPayload, rules: ClaimRules & { nonce?: string; authenticatedAfter?: number }): void {
  checkCommon(payload, rules);
  const aud = audiences(payload);
  if (!aud.includes(rules.clientId)) {
    throw new TokenError('wrong audience');
  }

  if ((aud.length > 1 || payload.azp !== undefined) && payload.azp !== rules.clientId) {
    throw new TokenError('wrong authorised party');
  }

  if (rules.nonce !== undefined && !safeEqual(typeof payload.nonce === 'string' ? payload.nonce : '', rules.nonce)) {
    throw new TokenError('wrong nonce');
  }

  if ((rules.authenticatedAfter !== undefined || payload.acr !== undefined) && payload.acr !== rules.requiredAcr) {
    throw new TokenError('multi-factor sign-in required');
  }

  if (rules.authenticatedAfter !== undefined
    && (typeof payload.auth_time !== 'number' || payload.auth_time + (rules.skewSeconds ?? 30) < rules.authenticatedAfter)) {
    throw new TokenError('multi-factor sign-in required');
  }
}

/**
 * Access token rules: issued by the realm to this client (`azp`), for the API audience, unexpired, Bearer type when
 * stated, and after multi-factor sign-in (`acr`). The API checks the same again; this refuses early.
 */
export function checkAccessTokenClaims(payload: JwtPayload, rules: ClaimRules & { audience: string }): void {
  checkCommon(payload, rules);
  if (payload.azp !== rules.clientId) {
    throw new TokenError('wrong authorised party');
  }

  if (!audiences(payload).includes(rules.audience)) {
    throw new TokenError('wrong audience');
  }

  if (payload.typ !== undefined && payload.typ !== 'Bearer') {
    throw new TokenError('not an access token');
  }

  if (payload.acr !== rules.requiredAcr) {
    throw new TokenError('multi-factor sign-in required');
  }
}

/** The event a back-channel logout token must carry (Back-Channel Logout 1.0 §2.4). */
export const BACKCHANNEL_LOGOUT_EVENT = 'http://schemas.openid.net/event/backchannel-logout';

/**
 * Back-channel logout token rules (Back-Channel Logout 1.0 §2.6): issuer, audience contains the client (and `azp` is
 * the client when present), `iat` present and no older than `maxAgeSeconds` (nor in the future), `exp` not passed when
 * present, an `events` object with the back-channel logout event (an object), no `nonce` (so an ID token cannot be
 * passed off as a logout token), a `jti` (for replay detection), and a `sid` or `sub`.
 */
export function checkLogoutTokenClaims(payload: JwtPayload, rules: { issuer: string; clientId: string; now: number; maxAgeSeconds: number; skewSeconds?: number }): void {
  const skew = rules.skewSeconds ?? 30;
  if (payload.iss !== rules.issuer) {
    throw new TokenError('wrong issuer');
  }

  if (!audiences(payload).includes(rules.clientId)) {
    throw new TokenError('wrong audience');
  }

  if (payload.azp !== undefined && payload.azp !== rules.clientId) {
    throw new TokenError('wrong authorised party');
  }

  if (typeof payload.iat !== 'number') {
    throw new TokenError('no issue time');
  }

  if (payload.iat - skew > rules.now) {
    throw new TokenError('issued in the future');
  }

  if (rules.now - payload.iat > rules.maxAgeSeconds + skew) {
    throw new TokenError('logout token too old');
  }

  if (payload.exp !== undefined && (typeof payload.exp !== 'number' || payload.exp + skew <= rules.now)) {
    throw new TokenError('expired');
  }

  const events = payload.events;
  const event = events && typeof events === 'object' && !Array.isArray(events) ? (events as Record<string, unknown>)[BACKCHANNEL_LOGOUT_EVENT] : undefined;
  if (!event || typeof event !== 'object' || Array.isArray(event)) {
    throw new TokenError('not a logout token');
  }

  if (payload.nonce !== undefined) {
    throw new TokenError('logout token has a nonce');
  }

  if (typeof payload.jti !== 'string' || payload.jti.length === 0 || payload.jti.length > 200) {
    throw new TokenError('logout token has no jti');
  }

  const sid = typeof payload.sid === 'string' && payload.sid.length > 0 ? payload.sid : null;
  const sub = typeof payload.sub === 'string' && payload.sub.length > 0 ? payload.sub : null;
  if (!sid && !sub) {
    throw new TokenError('logout token has no sid or sub');
  }

  if (payload.sid !== undefined && !sid) {
    throw new TokenError('malformed sid');
  }

  if (payload.sub !== undefined && !sub) {
    throw new TokenError('no subject');
  }
}

export function isTokenError(error: unknown): error is TokenError {
  return error instanceof Error && error.name === 'TokenError' && typeof (error as TokenError).reason === 'string';
}
