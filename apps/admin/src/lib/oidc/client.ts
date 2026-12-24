import type { KeyObject } from 'node:crypto';
import type { AdminConfig } from '@/lib/config';
import { isLoopback } from '@/lib/config';
import { checkAccessTokenClaims, checkIdTokenClaims, checkLogoutTokenClaims, decodeJwt, isTokenError, type Jwk, type JwtPayload, type KeySource, rsaKeyFromJwk, TokenError, verifyJwt } from '@/lib/oidc/jwt';

/** The parts of the issuer's discovery document the portal uses. */
export interface Discovery {
  issuer: string;
  authorization_endpoint: string;
  token_endpoint: string;
  jwks_uri: string;
  end_session_endpoint?: string;
}

export interface TokenSet {
  accessToken: string;
  /** Milliseconds since the Unix epoch, from the validated `exp` claim. */
  accessExpiresAt: number;
  refreshToken: string | null;
  /** Milliseconds since the Unix epoch, or null when the provider did not say. */
  refreshExpiresAt: number | null;
  idToken: string;
  subject: string;
  /** The provider's session ID (`sid` in the ID token), used to match back-channel logout; null when absent. */
  sessionId?: string | null;
}

/** How to end the provider session at sign-out. */
export type EndSession =
  /** The browser POSTs these fields to the end-session endpoint (the ID token never goes into a URL). */
  | { kind: 'form'; action: string; fields: Record<string, string> }
  /** Only the portal session ended; `reason` is a code that is safe to log. */
  | { kind: 'local'; reason: 'idp_unreachable' | 'no_end_session_endpoint' };

/** A validated back-channel logout token: the provider session (`sid`) and/or user (`sub`) whose sessions end. */
export interface LogoutClaims {
  sid: string | null;
  sub: string | null;
  jti: string;
}

/** Sign-in or refresh failed. `reason` is safe to log (no token material). */
export class OidcError extends Error {
  constructor(public readonly reason: string) {
    super(`OpenID Connect: ${reason}`);
    this.name = 'OidcError';
  }
}

type Fetch = typeof fetch;
type Settings = Pick<AdminConfig, 'issuer' | 'clientId' | 'clientSecret' | 'apiAudience' | 'requiredAcr' | 'redirectUri' | 'postLogoutRedirectUri'> &
  Partial<Pick<AdminConfig, 'oidcFailureCacheSeconds'>>;

const DISCOVERY_TTL_MS = 60 * 60 * 1000;
const JWKS_TTL_MS = 10 * 60 * 1000;
/** An unknown key ID refetches the key set at most this often (key rotation without hammering the issuer). */
const JWKS_REFETCH_MS = 30 * 1000;
const TIMEOUT_MS = 10_000;
/** The reachability check at sign-out waits at most this long, then signs out locally with a notice. */
const PROBE_TIMEOUT_MS = 3_000;
const DEFAULT_FAILURE_CACHE_SECONDS = 15;

function endpoint(value: unknown, name: string): string {
  if (typeof value !== 'string') {
    throw new OidcError(`discovery has no ${name}`);
  }

  const url = new URL(value);
  if (url.protocol !== 'https:' && !(url.protocol === 'http:' && isLoopback(url))) {
    throw new OidcError(`discovery ${name} is not https`);
  }

  return url.href;
}

/** The `sid` claim when it is a plausible session ID. */
function providerSession(payload: JwtPayload): string | null {
  return typeof payload.sid === 'string' && payload.sid.length > 0 && payload.sid.length <= 200 ? payload.sid : null;
}

export class OidcClient implements KeySource {
  private discovery: { value: Discovery; at: number } | null = null;
  /** The last failed discovery request: further requests fail at once until the failure cache time has passed. */
  private discoveryFailure: { error: OidcError; at: number } | null = null;
  private discoveryInFlight: Promise<Discovery> | null = null;
  private keys: { value: Map<string, KeyObject>; at: number } | null = null;

  constructor(
    private readonly settings: Settings,
    private readonly fetcher: Fetch = fetch,
    private readonly clock: () => number = Date.now,
  ) {}

  private async getJson(url: string, init?: RequestInit, timeoutMs: number = TIMEOUT_MS): Promise<{ status: number; body: unknown }> {
    let response: Response;
    try {
      response = await this.fetcher(url, { ...init, cache: 'no-store', redirect: 'error', signal: AbortSignal.timeout(timeoutMs) });
    } catch {
      throw new OidcError('identity provider unreachable');
    }

    let body: unknown = null;
    try {
      body = await response.json();
    } catch {
      body = null;
    }

    return { status: response.status, body };
  }

  private get failureCacheMs(): number {
    return (this.settings.oidcFailureCacheSeconds ?? DEFAULT_FAILURE_CACHE_SECONDS) * 1000;
  }

  /**
   * The discovery document, cached for an hour. Concurrent callers share one request. After a failure, callers within
   * the failure cache time get the same error at once instead of each waiting for the timeout during an outage.
   */
  async getDiscovery(): Promise<Discovery> {
    const now = this.clock();
    if (this.discovery && now - this.discovery.at < DISCOVERY_TTL_MS) {
      return this.discovery.value;
    }

    if (this.discoveryFailure && now - this.discoveryFailure.at < this.failureCacheMs) {
      throw this.discoveryFailure.error;
    }

    this.discoveryInFlight ??= this.fetchDiscovery(TIMEOUT_MS).finally(() => {
      this.discoveryInFlight = null;
    });
    return this.discoveryInFlight;
  }

  /**
   * Fetches the discovery document now (ignoring both caches) with a short timeout: whether the provider answers at
   * sign-out. A success refreshes the cache; a failure is recorded like any other.
   */
  async probe(): Promise<Discovery> {
    return this.fetchDiscovery(PROBE_TIMEOUT_MS);
  }

  private async fetchDiscovery(timeoutMs: number): Promise<Discovery> {
    try {
      const value = await this.loadDiscovery(timeoutMs);
      this.discovery = { value, at: this.clock() };
      this.discoveryFailure = null;
      return value;
    } catch (error) {
      const failure = isOidcError(error) ? error : new OidcError('discovery failed');
      this.discoveryFailure = { error: failure, at: this.clock() };
      throw failure;
    }
  }

  private async loadDiscovery(timeoutMs: number): Promise<Discovery> {
    const { status, body } = await this.getJson(`${this.settings.issuer}/.well-known/openid-configuration`, undefined, timeoutMs);
    if (status !== 200 || !body || typeof body !== 'object') {
      throw new OidcError('discovery failed');
    }

    const doc = body as Record<string, unknown>;
    if (doc.issuer !== this.settings.issuer) {
      throw new OidcError('discovery issuer does not match the configured issuer');
    }

    const value: Discovery = {
      issuer: doc.issuer,
      authorization_endpoint: endpoint(doc.authorization_endpoint, 'authorization_endpoint'),
      token_endpoint: endpoint(doc.token_endpoint, 'token_endpoint'),
      jwks_uri: endpoint(doc.jwks_uri, 'jwks_uri'),
      end_session_endpoint: doc.end_session_endpoint === undefined ? undefined : endpoint(doc.end_session_endpoint, 'end_session_endpoint'),
    };
    return value;
  }

  private async loadKeys(): Promise<Map<string, KeyObject>> {
    const { jwks_uri } = await this.getDiscovery();
    const { status, body } = await this.getJson(jwks_uri);
    const list = body && typeof body === 'object' ? (body as { keys?: unknown }).keys : undefined;
    if (status !== 200 || !Array.isArray(list)) {
      throw new OidcError('key set unavailable');
    }

    const map = new Map<string, KeyObject>();
    for (const jwk of list as Jwk[]) {
      const key = rsaKeyFromJwk(jwk);
      if (key) {
        map.set(jwk.kid ?? '', key);
      }
    }

    this.keys = { value: map, at: this.clock() };
    return map;
  }

  async getKey(kid: string | undefined): Promise<KeyObject | null> {
    const id = kid ?? '';
    const now = this.clock();
    let keys = this.keys && now - this.keys.at < JWKS_TTL_MS ? this.keys.value : await this.loadKeys();
    if (!keys.has(id) && this.keys && now - this.keys.at >= JWKS_REFETCH_MS) {
      keys = await this.loadKeys();
    }

    return keys.get(id) ?? null;
  }

  async authorizationUrl(input: { state: string; nonce: string; challenge: string }): Promise<string> {
    const { authorization_endpoint } = await this.getDiscovery();
    const url = new URL(authorization_endpoint);
    url.search = new URLSearchParams({
      response_type: 'code',
      client_id: this.settings.clientId,
      redirect_uri: this.settings.redirectUri,
      scope: 'openid',
      state: input.state,
      nonce: input.nonce,
      code_challenge: input.challenge,
      code_challenge_method: 'S256',
      acr_values: this.settings.requiredAcr,
      prompt: 'login',
      ui_locales: 'en', // the portal is English only; the members' sign-in pages also speak Myanmar
      max_age: '0',
    }).toString();
    return url.href;
  }

  private async tokenRequest(form: Record<string, string>): Promise<Record<string, unknown>> {
    const { token_endpoint } = await this.getDiscovery();
    const basic = Buffer.from(`${encodeURIComponent(this.settings.clientId)}:${encodeURIComponent(this.settings.clientSecret)}`).toString('base64');
    const { status, body } = await this.getJson(token_endpoint, {
      method: 'POST',
      headers: { Authorization: `Basic ${basic}`, 'Content-Type': 'application/x-www-form-urlencoded', Accept: 'application/json' },
      body: new URLSearchParams(form).toString(),
    });
    if (status !== 200 || !body || typeof body !== 'object') {
      const error = body && typeof body === 'object' ? (body as { error?: unknown }).error : undefined;
      throw new OidcError(`token endpoint refused (${status}${typeof error === 'string' && /^[a-z_]{1,40}$/.test(error) ? `, ${error}` : ''})`);
    }

    return body as Record<string, unknown>;
  }

  private rules() {
    return { issuer: this.settings.issuer, clientId: this.settings.clientId, requiredAcr: this.settings.requiredAcr, now: Math.floor(this.clock() / 1000) };
  }

  /** Validates both tokens of a token response. `nonce` is checked on sign-in; `subject` must not change on refresh. */
  async validate(body: Record<string, unknown>, expect: { nonce?: string; authenticatedAfter?: number; subject?: string; previousIdToken?: string }): Promise<TokenSet> {
    const accessToken = body.access_token;
    const idToken = typeof body.id_token === 'string' ? body.id_token : expect.previousIdToken;
    if (typeof accessToken !== 'string' || typeof idToken !== 'string') {
      throw new OidcError('token response is incomplete');
    }

    if (typeof body.token_type === 'string' && body.token_type.toLowerCase() !== 'bearer') {
      throw new OidcError('unexpected token type');
    }

    let access: JwtPayload;
    let sessionId: string | null = null;
    try {
      access = (await verifyJwt(accessToken, this)).payload;
      checkAccessTokenClaims(access, { ...this.rules(), audience: this.settings.apiAudience });
      if (typeof body.id_token === 'string') {
        const id = (await verifyJwt(idToken, this)).payload;
        checkIdTokenClaims(id, { ...this.rules(), nonce: expect.nonce, authenticatedAfter: expect.authenticatedAfter });
        if (id.sub !== access.sub) {
          throw new TokenError('subject mismatch');
        }

        sessionId = providerSession(id);
      } else if (expect.previousIdToken) {
        // Refresh without a new ID token: keep the provider session of the one validated at sign-in.
        try {
          sessionId = providerSession(decodeJwt(expect.previousIdToken).payload);
        } catch {
          sessionId = null;
        }
      }
    } catch (error) {
      if (isTokenError(error)) {
        throw new OidcError(error.reason);
      }

      throw error;
    }

    const subject = access.sub as string;
    if (expect.subject !== undefined && expect.subject !== subject) {
      throw new OidcError('subject changed');
    }

    const now = this.clock();
    const refreshIn = typeof body.refresh_expires_in === 'number' && body.refresh_expires_in > 0 ? body.refresh_expires_in : null;
    return {
      accessToken,
      accessExpiresAt: (access.exp as number) * 1000,
      refreshToken: typeof body.refresh_token === 'string' ? body.refresh_token : null,
      refreshExpiresAt: refreshIn === null ? null : now + refreshIn * 1000,
      idToken,
      subject,
      sessionId,
    };
  }

  /** `startedAt` (ms) is when this sign-in began: the provider must have authenticated the person after it. */
  async exchangeCode(code: string, verifier: string, nonce: string, startedAt: number): Promise<TokenSet> {
    const body = await this.tokenRequest({ grant_type: 'authorization_code', code, redirect_uri: this.settings.redirectUri, code_verifier: verifier });
    if (typeof body.id_token !== 'string') {
      throw new OidcError('token response is incomplete');
    }

    return this.validate(body, { nonce, authenticatedAfter: Math.floor(startedAt / 1000) });
  }

  async refresh(refreshToken: string, subject: string, previousIdToken: string): Promise<TokenSet> {
    const body = await this.tokenRequest({ grant_type: 'refresh_token', refresh_token: refreshToken });
    const tokens = await this.validate(body, { subject, previousIdToken });
    return { ...tokens, refreshToken: tokens.refreshToken ?? refreshToken };
  }

  /**
   * How to end the provider session after the portal session has ended. The provider is asked first whether it
   * answers (a fresh discovery request with a short timeout): when it does not, only the portal session ends and the
   * signed-out page says the provider session may still be active. Otherwise the browser POSTs `id_token_hint`,
   * `client_id` and `post_logout_redirect_uri` to the end-session endpoint (RP-Initiated Logout §2 allows POST), so
   * the ID token never appears in a URL, a server log or the browser history.
   */
  async endSession(idToken: string | null): Promise<EndSession> {
    let discovery: Discovery;
    try {
      discovery = await this.probe();
    } catch {
      return { kind: 'local', reason: 'idp_unreachable' };
    }

    if (!discovery.end_session_endpoint) {
      return { kind: 'local', reason: 'no_end_session_endpoint' };
    }

    const fields: Record<string, string> = { client_id: this.settings.clientId, post_logout_redirect_uri: this.settings.postLogoutRedirectUri };
    if (idToken) {
      fields.id_token_hint = idToken;
    }

    return { kind: 'form', action: discovery.end_session_endpoint, fields };
  }

  /**
   * Validates an OpenID Connect back-channel logout token (Back-Channel Logout 1.0 §2.6): RS256 signature with the
   * issuer's keys, `iss`, `aud` containing the client (`azp` the client when present), `iat` within `maxAgeSeconds`,
   * the back-channel logout event, no `nonce`, a `jti`, and a `sid` or `sub`. Throws {@link OidcError} otherwise.
   */
  async validateLogoutToken(token: string, maxAgeSeconds: number): Promise<LogoutClaims> {
    try {
      const { payload } = await verifyJwt(token, this);
      checkLogoutTokenClaims(payload, { issuer: this.settings.issuer, clientId: this.settings.clientId, now: Math.floor(this.clock() / 1000), maxAgeSeconds });
      return {
        sid: typeof payload.sid === 'string' ? payload.sid : null,
        sub: typeof payload.sub === 'string' ? payload.sub : null,
        jti: payload.jti as string,
      };
    } catch (error) {
      if (isTokenError(error)) {
        throw new OidcError(error.reason);
      }

      throw error;
    }
  }
}

/** Type guard by name: the bundler may load this module more than once, so `instanceof` is not reliable across chunks. */
export function isOidcError(error: unknown): error is OidcError {
  return error instanceof Error && error.name === 'OidcError' && typeof (error as OidcError).reason === 'string';
}
