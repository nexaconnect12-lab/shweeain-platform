import { createServer, request as httpRequest, Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { describe, expect, it } from 'vitest';
import { readConfig } from '@/lib/config';
import { clientAddress, normaliseAddress, PEER_HEADER, peerStampingActive, RateLimiter, stampPeerAddress } from '@/lib/server/ratelimit';
import { PendingLogins } from '@/lib/session/login';
import { ReplayGuard } from '@/lib/session/replay';
import { SessionStore } from '@/lib/session/store';

const MIN = 60_000;
const T0 = 1_800_000_000_000;

describe('PendingLogins (single-use sign-in transactions)', () => {
  it('accepts a recorded state once and refuses a replay', () => {
    const pending = new PendingLogins(10 * MIN, 100);
    pending.add('state-1', T0);
    expect(pending.consume('state-1', T0 + MIN)).toBe(true);
    expect(pending.consume('state-1', T0 + MIN)).toBe(false);
    expect(pending.consume('never-recorded', T0)).toBe(false);
    expect(pending.consume(null, T0)).toBe(false);
  });

  it('refuses an expired record and removes it', () => {
    const pending = new PendingLogins(10 * MIN, 100);
    pending.add('state-1', T0);
    expect(pending.consume('state-1', T0 + 10 * MIN)).toBe(false);
    expect(pending.size).toBe(0);
  });

  it('stays bounded: expired records are swept and the oldest is dropped when full', () => {
    const pending = new PendingLogins(10 * MIN, 3);
    pending.add('a', T0);
    pending.add('b', T0 + 1);
    pending.add('c', T0 + 2);
    pending.add('d', T0 + 3);
    expect(pending.size).toBe(3);
    expect(pending.consume('a', T0 + 4)).toBe(false);
    expect(pending.consume('d', T0 + 4)).toBe(true);
    pending.add('e', T0 + 11 * MIN);
    expect(pending.size).toBe(1);
  });

  it('keeps only hashes of the state', () => {
    const pending = new PendingLogins(10 * MIN, 3);
    pending.add('secret-state', T0);
    expect(JSON.stringify([...(pending as unknown as { pending: Map<string, number> }).pending.keys()])).not.toContain('secret-state');
  });
});

describe('ReplayGuard (back-channel logout jti)', () => {
  it('accepts an ID once within the window, again after it, and stays bounded', () => {
    const guard = new ReplayGuard(5 * MIN, 2);
    expect(guard.firstUse('jti-1', T0)).toBe(true);
    expect(guard.firstUse('jti-1', T0 + MIN)).toBe(false);
    expect(guard.firstUse('jti-1', T0 + 6 * MIN)).toBe(true);
    guard.firstUse('jti-2', T0 + 6 * MIN);
    guard.firstUse('jti-3', T0 + 6 * MIN);
    expect(guard.size).toBe(2);
  });
});

describe('RateLimiter', () => {
  it('allows the limit per key and window, then answers the seconds to wait', () => {
    const limiter = new RateLimiter(3, MIN);
    expect([1, 2, 3].map(() => limiter.hit('a', T0))).toEqual([0, 0, 0]);
    expect(limiter.hit('a', T0 + 15_000)).toBe(45);
    expect(limiter.hit('b', T0 + 15_000)).toBe(0);
    expect(limiter.hit('a', T0 + MIN)).toBe(0);
  });

  it('puts new keys into one overflow window when full', () => {
    const limiter = new RateLimiter(2, MIN, 2);
    limiter.hit('a', T0);
    limiter.hit('b', T0);
    expect(limiter.hit('c', T0)).toBe(0);
    expect(limiter.hit('d', T0)).toBe(0);
    expect(limiter.hit('e', T0)).toBeGreaterThan(0);
    expect(limiter.size).toBeLessThanOrEqual(3);
    // Expired windows make room again.
    expect(limiter.hit('f', T0 + MIN)).toBe(0);
  });
});

describe('client address', () => {
  it('normalises IPv4, IPv4-mapped IPv6 and IPv6 (by /64)', () => {
    expect(normaliseAddress('203.0.113.7')).toBe('203.0.113.7');
    expect(normaliseAddress('::ffff:203.0.113.7')).toBe('203.0.113.7');
    expect(normaliseAddress('2001:db8:1:2:3:4:5:6')).toBe('2001:db8:1:2::/64');
    expect(normaliseAddress('2001:db8::1')).toBe('2001:db8:0:0::/64');
    expect(normaliseAddress('[2001:db8:1:2::9]')).toBe('2001:db8:1:2::/64');
    expect(normaliseAddress('::1')).toBe('0:0:0:0::/64');
    expect(normaliseAddress('fe80::1%eth0')).toBe('fe80:0:0:0::/64');
    expect(normaliseAddress('not-an-address')).toBeNull();
    expect(normaliseAddress('')).toBeNull();
  });

  it('uses the stamped peer address only, ignoring X-Forwarded-For without trusted proxies', () => {
    stampPeerAddress(new (class {
      emit() {
        return true;
      }
    })());
    expect(peerStampingActive()).toBe(true);
    const headers = new Headers({ [PEER_HEADER]: '198.51.100.1', 'x-forwarded-for': '203.0.113.7' });
    expect(clientAddress(headers, 0)).toBe('198.51.100.1');
    expect(clientAddress(new Headers({ 'x-forwarded-for': '203.0.113.7' }), 0)).toBe('unknown');
  });

  it('behind N trusted proxies, takes the entry N places from the right of X-Forwarded-For', () => {
    const headers = new Headers({ [PEER_HEADER]: '10.0.0.2', 'x-forwarded-for': '1.1.1.1, 203.0.113.7, 10.0.0.1' });
    expect(clientAddress(headers, 1)).toBe('10.0.0.1');
    expect(clientAddress(headers, 2)).toBe('203.0.113.7');
    // Fewer entries than proxies, or garbage: the peer.
    expect(clientAddress(headers, 5)).toBe('10.0.0.2');
    expect(clientAddress(new Headers({ [PEER_HEADER]: '10.0.0.2', 'x-forwarded-for': 'garbage' }), 1)).toBe('10.0.0.2');
  });

  it('stamps the real TCP peer on every request of an http server, replacing a forged header', async () => {
    // Already installed on the fake class above; install on http.Server's prototype through a fresh flag.
    delete (globalThis as Record<symbol, unknown>)[Symbol.for('shweeain.admin.peer-stamping')];
    const original = Server.prototype.emit;
    try {
      stampPeerAddress(Server.prototype as unknown as Parameters<typeof stampPeerAddress>[0]);
      const server = createServer((req, res) => {
        res.end(String(req.headers[PEER_HEADER]));
      });
      await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
      const { port } = server.address() as AddressInfo;
      const body = await new Promise<string>((resolve, reject) => {
        const req = httpRequest({ host: '127.0.0.1', port, path: '/', headers: { [PEER_HEADER]: '203.0.113.66' } }, (res) => {
          let text = '';
          res.on('data', (c: Buffer) => (text += c.toString()));
          res.on('end', () => resolve(text));
        });
        req.on('error', reject);
        req.end();
      });
      await new Promise<void>((resolve) => server.close(() => resolve()));
      expect(body).toBe('127.0.0.1');
    } finally {
      Server.prototype.emit = original;
    }
  });
});

describe('SessionStore.endProviderSession (back-channel logout)', () => {
  const tokens = (subject: string, sessionId: string | null) => ({
    accessToken: 'a',
    accessExpiresAt: T0 + 5 * MIN,
    refreshToken: 'r',
    refreshExpiresAt: null,
    idToken: 'i',
    subject,
    sessionId,
  });

  it('ends the sessions of a provider session, or of a user when only sub is given', () => {
    const store = new SessionStore({ idleMs: 30 * MIN, absoluteMs: 8 * 60 * MIN });
    const a1 = store.create(tokens('user-a', 'sid-1'), T0);
    const a2 = store.create(tokens('user-a', 'sid-2'), T0);
    const b = store.create(tokens('user-b', 'sid-3'), T0);
    expect(store.endProviderSession({ sid: 'sid-1', sub: 'user-b' })).toBe(0);
    expect(store.endProviderSession({ sid: 'sid-1', sub: 'user-a' })).toBe(1);
    expect(store.get(a1.id, T0)).toBeNull();
    expect(store.get(a2.id, T0)).not.toBeNull();
    expect(store.endProviderSession({ sid: null, sub: 'user-a' })).toBe(1);
    expect(store.get(a2.id, T0)).toBeNull();
    expect(store.get(b.id, T0)).not.toBeNull();
    expect(store.endProviderSession({ sid: 'unknown', sub: null })).toBe(0);
  });
});

describe('readConfig (K-148 settings)', () => {
  const env = { ADMIN_OIDC_ISSUER: 'http://localhost:58080/realms/shweeain', ADMIN_OIDC_CLIENT_SECRET: 'synthetic-secret', ADMIN_API_BASE_URL: 'http://localhost:5101' };

  it('has safe defaults: no trusted proxy, a bounded sign-in record, a per-minute limit', () => {
    expect(readConfig(env)).toMatchObject({
      loginTtlMinutes: 10,
      loginMaxPending: 1000,
      authRateLimitPerMinute: 30,
      trustedProxyHops: 0,
      oidcFailureCacheSeconds: 15,
      backchannelMaxAgeSeconds: 120,
    });
  });

  it('reads and range-checks the settings', () => {
    expect(readConfig({ ...env, ADMIN_TRUSTED_PROXY_HOPS: '1', ADMIN_AUTH_RATE_LIMIT_PER_MINUTE: '120', ADMIN_LOGIN_TTL_MINUTES: '5' })).toMatchObject({
      trustedProxyHops: 1,
      authRateLimitPerMinute: 120,
      loginTtlMinutes: 5,
    });
    expect(() => readConfig({ ...env, ADMIN_TRUSTED_PROXY_HOPS: '9' })).toThrow(/ADMIN_TRUSTED_PROXY_HOPS/);
    expect(() => readConfig({ ...env, ADMIN_LOGIN_MAX_PENDING: '1' })).toThrow(/ADMIN_LOGIN_MAX_PENDING/);
    expect(() => readConfig({ ...env, ADMIN_BACKCHANNEL_MAX_AGE_SECONDS: 'soon' })).toThrow(/ADMIN_BACKCHANNEL_MAX_AGE_SECONDS/);
  });
});
