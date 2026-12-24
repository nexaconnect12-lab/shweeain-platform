// A mock OpenID Connect provider for the admin portal's end-to-end tests (not Keycloak; synthetic users only).
// Discovery, JWKS, an authorization endpoint that approves at once, a token endpoint (authorization code + PKCE with
// the client secret, refresh) and end-session. Tokens are RS256-signed with a key generated at start.
// Test controls: POST /__next {"sub"?, "acr"?} sets the user and acr of the next sign-in; GET /__stats; POST /__reset;
// POST /__down {"down": true} makes discovery and end-session answer 503 (an outage); POST /__logout-token {claims}
// signs a back-channel logout token for the last sign-in (claims override the defaults; null removes a claim).
import { createHash, createSign, generateKeyPairSync, randomBytes } from 'node:crypto';
import { createServer } from 'node:http';

const port = Number(process.env.MOCK_OIDC_PORT ?? 5198);
const issuer = `http://127.0.0.1:${port}/realms/shweeain`;
const clientId = process.env.MOCK_OIDC_CLIENT_ID ?? 'shweeain-admin';
const clientSecret = process.env.MOCK_OIDC_CLIENT_SECRET ?? 'e2e-synthetic-secret';
const portal = process.env.MOCK_OIDC_PORTAL_URL ?? 'http://localhost:3201';
const accessTtl = Number(process.env.MOCK_OIDC_ACCESS_TTL ?? 300);
export const ADMIN_SUB = '00000000-0000-4000-8000-0000000000a1';

const { publicKey, privateKey } = generateKeyPairSync('rsa', { modulusLength: 2048 });
const kid = randomBytes(8).toString('hex');
const jwk = { ...publicKey.export({ format: 'jwk' }), kid, use: 'sig', alg: 'RS256' };

const codes = new Map();
const refreshTokens = new Map();
let next = {};
let down = false;
const freshStats = () => ({ authorizations: 0, tokens: 0, refreshes: 0, logouts: [], lastAuthorization: null, lastSid: null, lastSub: null });
let stats = freshStats();

const b64 = (v) => Buffer.from(JSON.stringify(v)).toString('base64url');
function sign(payload) {
  const input = `${b64({ alg: 'RS256', typ: 'JWT', kid })}.${b64(payload)}`;
  return `${input}.${createSign('RSA-SHA256').update(input).sign(privateKey).toString('base64url')}`;
}

function issue(grant) {
  const now = Math.floor(Date.now() / 1000);
  const common = { iss: issuer, sub: grant.sub, iat: now, exp: now + accessTtl, azp: clientId, acr: grant.acr, sid: grant.sid };
  const refresh = randomBytes(24).toString('base64url');
  refreshTokens.set(refresh, grant);
  return {
    access_token: sign({ ...common, typ: 'Bearer', aud: ['shweeain-api', 'account'], jti: randomBytes(8).toString('hex') }),
    id_token: sign({ ...common, typ: 'ID', aud: clientId, nonce: grant.nonce, auth_time: grant.authTime ?? now }),
    refresh_token: refresh,
    token_type: 'Bearer',
    expires_in: accessTtl,
    refresh_expires_in: 1800,
    scope: 'openid',
  };
}

function send(res, status, body, headers = {}) {
  res.writeHead(status, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', ...headers });
  res.end(body === undefined ? '' : JSON.stringify(body));
}

async function readBody(req) {
  const chunks = [];
  for await (const c of req) chunks.push(c);
  return Buffer.concat(chunks).toString('utf8');
}

createServer(async (req, res) => {
  const url = new URL(req.url, issuer);
  const p = url.pathname;
  try {
    if (p === '/__stats') return send(res, 200, stats);
    if (p === '/__reset' && req.method === 'POST') {
      next = {};
      down = false;
      stats = freshStats();
      return send(res, 204);
    }

    if (p === '/__down' && req.method === 'POST') {
      down = JSON.parse((await readBody(req)) || '{}').down === true;
      return send(res, 204);
    }

    if (p === '/__logout-token' && req.method === 'POST') {
      const overrides = JSON.parse((await readBody(req)) || '{}');
      const claims = {
        iss: issuer,
        aud: clientId,
        iat: Math.floor(Date.now() / 1000),
        jti: randomBytes(12).toString('hex'),
        sid: stats.lastSid,
        sub: stats.lastSub,
        events: { 'http://schemas.openid.net/event/backchannel-logout': {} },
        ...overrides,
      };
      for (const [k, v] of Object.entries(claims)) if (v === null) delete claims[k];
      return send(res, 200, { token: sign(claims) });
    }

    if (down && (p === '/realms/shweeain/.well-known/openid-configuration' || p === '/realms/shweeain/protocol/openid-connect/logout')) {
      return send(res, 503, { error: 'temporarily_unavailable' });
    }

    if (p === '/__next' && req.method === 'POST') {
      next = JSON.parse((await readBody(req)) || '{}');
      return send(res, 204);
    }

    if (p === '/realms/shweeain/.well-known/openid-configuration') {
      return send(res, 200, {
        issuer,
        authorization_endpoint: `${issuer}/protocol/openid-connect/auth`,
        token_endpoint: `${issuer}/protocol/openid-connect/token`,
        jwks_uri: `${issuer}/protocol/openid-connect/certs`,
        end_session_endpoint: `${issuer}/protocol/openid-connect/logout`,
        response_types_supported: ['code'],
        code_challenge_methods_supported: ['S256'],
        id_token_signing_alg_values_supported: ['RS256'],
      });
    }

    if (p === '/realms/shweeain/protocol/openid-connect/certs') return send(res, 200, { keys: [jwk] });

    if (p === '/realms/shweeain/protocol/openid-connect/auth') {
      const q = Object.fromEntries(url.searchParams);
      stats.authorizations += 1;
      stats.lastAuthorization = q;
      if (q.client_id !== clientId || q.redirect_uri !== `${portal}/auth/callback` || q.response_type !== 'code' || q.code_challenge_method !== 'S256' || !q.code_challenge || !q.state || !q.nonce) {
        return send(res, 400, { error: 'invalid_request' });
      }

      const code = randomBytes(24).toString('base64url');
      codes.set(code, { challenge: q.code_challenge, nonce: q.nonce, redirectUri: q.redirect_uri, sub: next.sub ?? ADMIN_SUB, acr: next.acr ?? 'mfa', authTime: next.authTime, sid: randomBytes(8).toString('hex') });
      next = {};
      const target = new URL(q.redirect_uri);
      target.search = new URLSearchParams({ code, state: q.state, iss: issuer }).toString();
      res.writeHead(302, { Location: target.href, 'Cache-Control': 'no-store' });
      return res.end();
    }

    if (p === '/realms/shweeain/protocol/openid-connect/token' && req.method === 'POST') {
      const auth = req.headers.authorization ?? '';
      const expected = `Basic ${Buffer.from(`${encodeURIComponent(clientId)}:${encodeURIComponent(clientSecret)}`).toString('base64')}`;
      if (auth !== expected) return send(res, 401, { error: 'invalid_client' });
      const form = new URLSearchParams(await readBody(req));
      if (form.get('grant_type') === 'authorization_code') {
        const grant = codes.get(form.get('code') ?? '');
        codes.delete(form.get('code') ?? '');
        if (!grant || grant.redirectUri !== form.get('redirect_uri')) return send(res, 400, { error: 'invalid_grant' });
        const challenge = createHash('sha256').update(form.get('code_verifier') ?? '').digest('base64url');
        if (challenge !== grant.challenge) return send(res, 400, { error: 'invalid_grant' });
        stats.tokens += 1;
        stats.lastSid = grant.sid;
        stats.lastSub = grant.sub;
        return send(res, 200, issue(grant));
      }

      if (form.get('grant_type') === 'refresh_token') {
        const grant = refreshTokens.get(form.get('refresh_token') ?? '');
        refreshTokens.delete(form.get('refresh_token') ?? '');
        if (!grant) return send(res, 400, { error: 'invalid_grant' });
        stats.refreshes += 1;
        return send(res, 200, issue(grant));
      }

      return send(res, 400, { error: 'unsupported_grant_type' });
    }

    if (p === '/realms/shweeain/protocol/openid-connect/logout') {
      // RP-Initiated Logout: GET with a query or POST with a form body. Records where the ID token hint came from.
      const query = Object.fromEntries(url.searchParams);
      const form = req.method === 'POST' ? Object.fromEntries(new URLSearchParams(await readBody(req))) : {};
      const q = { ...query, ...form };
      stats.logouts.push({
        method: req.method,
        idTokenHint: Boolean(q.id_token_hint),
        hintInUrl: 'id_token_hint' in query,
        clientId: q.client_id ?? null,
        postLogout: q.post_logout_redirect_uri ?? null,
      });
      if (q.post_logout_redirect_uri === `${portal}/signed-out`) {
        res.writeHead(302, { Location: q.post_logout_redirect_uri });
        return res.end();
      }

      return send(res, 200, { loggedOut: true });
    }

    return send(res, 404, { error: 'not_found' });
  } catch {
    return send(res, 500, { error: 'server_error' });
  }
}).listen(port, '127.0.0.1', () => console.log(`Mock OIDC provider on ${issuer}`));
