import { describe, expect, it, vi } from 'vitest';
import type { TokenSet } from '@/lib/oidc/client';
import { REFRESH_MARGIN_MS, SessionStore } from '@/lib/session/store';

const MIN = 60_000;
const T0 = 1_800_000_000_000;

function tokens(overrides: Partial<TokenSet> = {}): TokenSet {
  return {
    accessToken: 'access-1',
    accessExpiresAt: T0 + 5 * MIN,
    refreshToken: 'refresh-1',
    refreshExpiresAt: T0 + 30 * MIN,
    idToken: 'id-1',
    subject: 'user-1',
    ...overrides,
  };
}

const store = () => new SessionStore({ idleMs: 30 * MIN, absoluteMs: 8 * 60 * MIN });

describe('SessionStore', () => {
  it('creates sessions with a random 256-bit ID and finds them by it only', () => {
    const s = store();
    const { id, session } = s.create(tokens(), T0);
    expect(id).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(session.key).not.toBe(id);
    expect(session.csrfToken).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(s.get(id, T0 + 1)).toBe(session);
    expect(s.get('unknown', T0)).toBeNull();
    expect(s.get(undefined, T0)).toBeNull();
  });

  it('ends a session after the idle timeout, and activity extends it', () => {
    const s = store();
    const { id } = s.create(tokens(), T0);
    expect(s.get(id, T0 + 29 * MIN)).not.toBeNull();
    expect(s.get(id, T0 + 58 * MIN)).not.toBeNull();
    expect(s.get(id, T0 + 88 * MIN)).toBeNull();
    expect(s.size).toBe(0);
  });

  it('ends a session at the absolute limit even when active', () => {
    const s = store();
    const { id } = s.create(tokens(), T0);
    for (let t = T0; t < T0 + 8 * 60 * MIN; t += 20 * MIN) {
      expect(s.get(id, t)).not.toBeNull();
    }

    expect(s.get(id, T0 + 8 * 60 * MIN)).toBeNull();
  });

  it('destroys sessions and sweeps expired ones', () => {
    const s = store();
    const a = s.create(tokens(), T0);
    s.create(tokens(), T0);
    s.destroy(a.session);
    expect(s.get(a.id, T0)).toBeNull();
    s.sweep(T0 + 31 * MIN);
    expect(s.size).toBe(0);
  });

  it('does not refresh while the access token has more than 60 s left', async () => {
    const s = store();
    const { session } = s.create(tokens(), T0);
    const refresh = vi.fn();
    expect(await s.ensureFresh(session, session.accessExpiresAt - REFRESH_MARGIN_MS - 1, refresh)).toBe(session);
    expect(refresh).not.toHaveBeenCalled();
  });

  it('refreshes within 60 s of expiry and keeps the absolute limit', async () => {
    const s = store();
    const { session } = s.create(tokens(), T0);
    const limit = session.absoluteExpiresAt;
    const refresh = vi.fn(async () => tokens({ accessToken: 'access-2', accessExpiresAt: T0 + 10 * MIN, refreshToken: 'refresh-2' }));
    const result = await s.ensureFresh(session, session.accessExpiresAt - 30_000, refresh);
    expect(refresh).toHaveBeenCalledOnce();
    expect(result?.accessToken).toBe('access-2');
    expect(result?.refreshToken).toBe('refresh-2');
    expect(result?.absoluteExpiresAt).toBe(limit);
  });

  it('runs one refresh for concurrent requests', async () => {
    const s = store();
    const { session } = s.create(tokens(), T0);
    let release: (t: TokenSet) => void = () => {};
    const refresh = vi.fn(() => new Promise<TokenSet>((resolve) => (release = resolve)));
    const at = session.accessExpiresAt - 1000;
    const first = s.ensureFresh(session, at, refresh);
    const second = s.ensureFresh(session, at, refresh);
    release(tokens({ accessToken: 'access-3', accessExpiresAt: T0 + 20 * MIN }));
    expect((await first)?.accessToken).toBe('access-3');
    expect((await second)?.accessToken).toBe('access-3');
    expect(refresh).toHaveBeenCalledOnce();
  });

  it('ends the session when the refresh fails', async () => {
    const s = store();
    const { id, session } = s.create(tokens(), T0);
    const result = await s.ensureFresh(session, session.accessExpiresAt, async () => {
      throw new Error('invalid_grant');
    });
    expect(result).toBeNull();
    expect(s.get(id, T0 + 1)).toBeNull();
  });

  it('ends the session when there is no usable refresh token or the subject changes', async () => {
    const s = store();
    const a = s.create(tokens({ refreshToken: null }), T0);
    expect(await s.ensureFresh(a.session, a.session.accessExpiresAt, vi.fn())).toBeNull();
    const b = s.create(tokens({ refreshExpiresAt: T0 + MIN }), T0);
    expect(await s.ensureFresh(b.session, T0 + 5 * MIN, vi.fn())).toBeNull();
    const c = s.create(tokens(), T0);
    expect(await s.ensureFresh(c.session, c.session.accessExpiresAt, async () => tokens({ subject: 'user-2' }))).toBeNull();
    expect(s.size).toBe(0);
  });
});
