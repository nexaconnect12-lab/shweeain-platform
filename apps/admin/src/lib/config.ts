// Runtime configuration from environment variables, read on the server only (never inlined into browser code).
// Every required value is checked; anything missing or unsafe throws, and the portal refuses to serve (fail closed).

export interface AdminConfig {
  /** OpenID Connect issuer (Keycloak realm URL), without a trailing slash. */
  issuer: string;
  clientId: string;
  clientSecret: string;
  /** Audience Keycloak adds to access tokens for the APIs (the API validates it too). */
  apiAudience: string;
  /** The `acr` value Keycloak issues after the second factor. */
  requiredAcr: string;
  /** The portal's own origin, without a trailing slash. */
  publicUrl: string;
  redirectUri: string;
  postLogoutRedirectUri: string;
  /** Core.Api base address (not the public gateway, which does not route /admin), without a trailing slash. */
  apiBaseUrl: string;
  idleMinutes: number;
  maxHours: number;
  /** A sign-in must finish within this many minutes (login cookie and server-side record). */
  loginTtlMinutes: number;
  /** Most sign-ins waiting for the callback at once (the oldest is dropped beyond this). */
  loginMaxPending: number;
  /** Requests per minute to /auth/* from one client address. */
  authRateLimitPerMinute: number;
  /**
   * Reverse proxies in front of the portal that append to `X-Forwarded-For`. 0 (default): only the TCP peer address
   * counts and the header is ignored.
   */
  trustedProxyHops: number;
  /** After a failed discovery request, further requests fail at once for this many seconds (0 = off). */
  oidcFailureCacheSeconds: number;
  /** A back-channel logout token issued longer ago than this (`iat`) is refused. */
  backchannelMaxAgeSeconds: number;
  /** True when the portal is served over https: cookies are Secure and use the `__Host-` prefix. */
  secure: boolean;
}

type Env = Record<string, string | undefined>;

export class ConfigError extends Error {
  constructor(public readonly problems: string[]) {
    super(`Admin portal configuration is invalid: ${problems.join('; ')}`);
    this.name = 'ConfigError';
  }
}

const LOCAL_HOSTS = new Set(['localhost', '127.0.0.1', '[::1]']);

/** Plain http is accepted only for loopback addresses (local development and tests). */
export function isLoopback(url: URL): boolean {
  return LOCAL_HOSTS.has(url.hostname);
}

function readUrl(env: Env, name: string, fallback: string | undefined, problems: string[], originOnly: boolean): URL | null {
  const raw = env[name]?.trim() || fallback;
  if (!raw) {
    problems.push(`${name} is required`);
    return null;
  }

  let url: URL;
  try {
    url = new URL(raw);
  } catch {
    problems.push(`${name} is not a URL`);
    return null;
  }

  if (url.protocol !== 'https:' && !(url.protocol === 'http:' && isLoopback(url))) {
    problems.push(`${name} must use https (http is allowed only for localhost)`);
    return null;
  }

  if (url.username || url.password || url.search || url.hash) {
    problems.push(`${name} must not contain credentials, a query or a fragment`);
    return null;
  }

  if (originOnly && url.pathname !== '/') {
    problems.push(`${name} must be an origin without a path`);
    return null;
  }

  return url;
}

function readInt(env: Env, name: string, fallback: number, min: number, max: number, problems: string[]): number {
  const raw = env[name]?.trim();
  if (!raw) {
    return fallback;
  }

  if (!/^\d+$/.test(raw) || Number(raw) < min || Number(raw) > max) {
    problems.push(`${name} must be a whole number from ${min} to ${max}`);
    return fallback;
  }

  return Number(raw);
}

function readCode(env: Env, name: string, fallback: string, problems: string[]): string {
  const value = env[name]?.trim() || fallback;
  if (!/^[A-Za-z0-9_.:-]{1,80}$/.test(value)) {
    problems.push(`${name} has unexpected characters`);
  }

  return value;
}

const trim = (url: URL) => url.href.replace(/\/+$/, '');

export function readConfig(env: Env = process.env): AdminConfig {
  const problems: string[] = [];
  const issuer = readUrl(env, 'ADMIN_OIDC_ISSUER', undefined, problems, false);
  const clientId = readCode(env, 'ADMIN_OIDC_CLIENT_ID', 'shweeain-admin', problems);
  const clientSecret = env.ADMIN_OIDC_CLIENT_SECRET ?? '';
  if (clientSecret.trim() === '' || clientSecret === 'CHANGE_ME') {
    problems.push('ADMIN_OIDC_CLIENT_SECRET is required (and must not be the placeholder)');
  }

  const apiAudience = readCode(env, 'ADMIN_OIDC_API_AUDIENCE', 'shweeain-api', problems);
  const requiredAcr = readCode(env, 'ADMIN_OIDC_REQUIRED_ACR', 'mfa', problems);
  // No default in production: a forgotten setting must not quietly drop Secure cookies and HSTS.
  const publicUrl = readUrl(env, 'ADMIN_PUBLIC_URL', env.NODE_ENV === 'production' ? undefined : 'http://localhost:3001', problems, true);
  const apiBaseUrl = readUrl(env, 'ADMIN_API_BASE_URL', undefined, problems, false);
  const idleMinutes = readInt(env, 'ADMIN_SESSION_IDLE_MINUTES', 30, 1, 480, problems);
  const maxHours = readInt(env, 'ADMIN_SESSION_MAX_HOURS', 8, 1, 24, problems);
  const loginTtlMinutes = readInt(env, 'ADMIN_LOGIN_TTL_MINUTES', 10, 1, 30, problems);
  const loginMaxPending = readInt(env, 'ADMIN_LOGIN_MAX_PENDING', 1000, 10, 100_000, problems);
  const authRateLimitPerMinute = readInt(env, 'ADMIN_AUTH_RATE_LIMIT_PER_MINUTE', 30, 1, 10_000, problems);
  const trustedProxyHops = readInt(env, 'ADMIN_TRUSTED_PROXY_HOPS', 0, 0, 5, problems);
  const oidcFailureCacheSeconds = readInt(env, 'ADMIN_OIDC_FAILURE_CACHE_SECONDS', 15, 0, 300, problems);
  const backchannelMaxAgeSeconds = readInt(env, 'ADMIN_BACKCHANNEL_MAX_AGE_SECONDS', 120, 10, 600, problems);
  if (problems.length > 0 || !issuer || !publicUrl || !apiBaseUrl) {
    throw new ConfigError(problems);
  }

  const origin = publicUrl.origin;
  return {
    issuer: trim(issuer),
    clientId,
    clientSecret,
    apiAudience,
    requiredAcr,
    publicUrl: origin,
    redirectUri: `${origin}/auth/callback`,
    postLogoutRedirectUri: `${origin}/signed-out`,
    apiBaseUrl: trim(apiBaseUrl),
    idleMinutes,
    maxHours,
    loginTtlMinutes,
    loginMaxPending,
    authRateLimitPerMinute,
    trustedProxyHops,
    oidcFailureCacheSeconds,
    backchannelMaxAgeSeconds,
    secure: publicUrl.protocol === 'https:',
  };
}

let cached: AdminConfig | undefined;

/** The process configuration, read once. Throws {@link ConfigError} when it is invalid. */
export function config(): AdminConfig {
  cached ??= readConfig();
  return cached;
}

export function isConfigError(error: unknown): error is ConfigError {
  return error instanceof Error && error.name === 'ConfigError' && Array.isArray((error as ConfigError).problems);
}
