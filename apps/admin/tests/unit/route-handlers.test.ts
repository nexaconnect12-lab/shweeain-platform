// The form-to-body logic of the action route handlers (K-149): what each form sends to the admin API, what is refused
// before any call, and how API answers become messages. Runs the real handlers with the real session store; only the
// network (global fetch) is replaced. Synthetic values only.
import { NextRequest } from 'next/server';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

const PORTAL = 'http://localhost:3001';
const API = 'http://127.0.0.1:5999';
const ID = '00000000-0000-7000-8000-000000000001';

vi.stubEnv('ADMIN_OIDC_ISSUER', 'http://127.0.0.1:5998/realms/shweeain');
vi.stubEnv('ADMIN_OIDC_CLIENT_SECRET', 'synthetic-secret');
vi.stubEnv('ADMIN_API_BASE_URL', API);
vi.stubEnv('ADMIN_PUBLIC_URL', PORTAL);

type Handler = (request: NextRequest, context: { params: Promise<{ id: string }> }) => Promise<Response>;
interface Call {
  url: string;
  method: string;
  body: unknown;
}

let runtime: typeof import('@/lib/server/runtime').runtime;
let listings: Handler;
let wanted: Handler;
let reports: Handler;
let users: Handler;
let verify: (request: NextRequest) => Promise<Response>;
let calls: Call[];
let answer: () => Response;
let sessionId: string;

beforeAll(async () => {
  ({ runtime } = await import('@/lib/server/runtime'));
  listings = (await import('@/app/(portal)/listings/[id]/decide/route')).POST as Handler;
  wanted = (await import('@/app/(portal)/wanted/[id]/decide/route')).POST as Handler;
  reports = (await import('@/app/(portal)/reports/[id]/decide/route')).POST as Handler;
  users = (await import('@/app/(portal)/users/[id]/actions/route')).POST as Handler;
  verify = (await import('@/app/(portal)/audit/verify/route')).POST;
});

beforeEach(() => {
  calls = [];
  answer = () => new Response(null, { status: 204 });
  vi.stubGlobal('fetch', async (input: RequestInfo | URL, init?: RequestInit) => {
    calls.push({ url: String(input), method: init?.method ?? 'GET', body: typeof init?.body === 'string' ? JSON.parse(init.body) : null });
    return answer();
  });
  const now = Date.now();
  sessionId = runtime().store.create(
    { accessToken: 'synthetic-access', accessExpiresAt: now + 10 * 60_000, refreshToken: null, refreshExpiresAt: null, idToken: 'synthetic-id', subject: 'admin-1' },
    now,
  ).id;
});

afterEach(() => {
  vi.unstubAllGlobals();
});

function session() {
  const found = runtime().store.get(sessionId, Date.now());
  if (!found) throw new Error('session gone');
  return found;
}

function request(path: string, fields: Record<string, string>, options: { csrf?: string | null; origin?: string; length?: boolean } = {}) {
  const form = new URLSearchParams(fields);
  if (options.csrf !== null) form.set('csrf', options.csrf ?? session().csrfToken);
  const body = form.toString();
  const headers: Record<string, string> = {
    origin: options.origin ?? PORTAL,
    cookie: `shweeain_admin_session=${sessionId}`,
    'content-type': 'application/x-www-form-urlencoded',
  };
  if (options.length !== false) headers['content-length'] = String(Buffer.byteLength(body));
  return new NextRequest(`${PORTAL}${path}`, { method: 'POST', headers, body });
}

const params = (id = ID) => ({ params: Promise.resolve({ id }) });
const location = (response: Response) => new URL(response.headers.get('location') ?? '', PORTAL).pathname;
const problem = (status: number, code: string, title: string) => () =>
  new Response(JSON.stringify({ status, code, title }), { status, headers: { 'Content-Type': 'application/problem+json' } });

describe('listing and Room Wanted decisions', () => {
  it('approve posts an empty body and returns to the queue', async () => {
    const response = await listings(request(`/listings/${ID}/decide`, { decision: 'approve' }), params());
    expect(response.status).toBe(303);
    expect(location(response)).toBe('/listings');
    expect(calls).toEqual([{ url: `${API}/admin/v1/listings/${ID}/approve`, method: 'POST', body: {} }]);
    expect(session().flash).toEqual({ kind: 'success', message: 'Approved.' });
  });

  it('reject and remove send the reason and the trimmed note (null when empty)', async () => {
    await listings(request(`/listings/${ID}/decide`, { decision: 'reject', reason: 'scam', note: '  Synthetic note  ' }), params());
    const removed = await wanted(request(`/wanted/${ID}/decide`, { decision: 'remove', reason: 'duplicate', note: '   ' }), params());
    expect(calls.map((c) => [c.url, c.body])).toEqual([
      [`${API}/admin/v1/listings/${ID}/reject`, { reason: 'scam', note: 'Synthetic note' }],
      [`${API}/admin/v1/wanted/${ID}/remove`, { reason: 'duplicate', note: null }],
    ]);
    expect(location(removed)).toBe(`/wanted/${ID}`);
  });

  it('refuses before any call: no or unknown reason, unknown decision, a note over 1000 characters', async () => {
    const cases: [Record<string, string>, string][] = [
      [{ decision: 'reject' }, 'Choose a reason.'],
      [{ decision: 'remove', reason: 'not_a_reason' }, 'Choose a reason.'],
      [{ decision: 'delete', reason: 'scam' }, 'Something went wrong. Try again.'],
      [{ decision: 'reject', reason: 'scam', note: 'x'.repeat(1001) }, 'The note is longer than 1000 characters.'],
    ];
    for (const [fields, message] of cases) {
      const response = await listings(request(`/listings/${ID}/decide`, fields), params());
      expect(location(response)).toBe(`/listings/${ID}`);
      expect(session().flash).toEqual({ kind: 'error', message });
    }

    expect(calls).toEqual([]);
  });

  it('refuses a route ID that is not a UUID, a missing or wrong CSRF token, another origin and a body of unknown size', async () => {
    expect((await listings(request('/listings/x/decide', { decision: 'approve' }), params('not-a-uuid'))).status).toBe(404);
    expect((await listings(request(`/listings/${ID}/decide`, { decision: 'approve' }, { csrf: null }), params())).status).toBe(403);
    expect((await listings(request(`/listings/${ID}/decide`, { decision: 'approve' }, { csrf: 'x'.repeat(43) }), params())).status).toBe(403);
    expect((await listings(request(`/listings/${ID}/decide`, { decision: 'approve' }, { origin: 'https://evil.example' }), params())).status).toBe(403);
    expect((await listings(request(`/listings/${ID}/decide`, { decision: 'approve' }, { length: false }), params())).status).toBe(413);
    expect(calls).toEqual([]);
  });

  it('shows the API refusal as a readable message on the same page', async () => {
    answer = problem(409, 'listing.invalid_state', 'Invalid state.');
    const response = await listings(request(`/listings/${ID}/decide`, { decision: 'remove', reason: 'scam' }), params());
    expect(location(response)).toBe(`/listings/${ID}`);
    expect(session().flash?.message).toMatch(/not in a state that allows this decision/);
  });
});

describe('removing one photo', () => {
  const PHOTO = '00000005-0000-7000-8000-000000000001';
  const remove = async (fields: Record<string, string>, photoId = PHOTO) => {
    const { POST } = await import('@/app/(portal)/listings/[id]/photos/[photoId]/remove/route');
    return POST(request(`/listings/${ID}/photos/${photoId}/remove`, fields), { params: Promise.resolve({ id: ID, photoId }) });
  };

  it('sends the reason and note and returns to the ad', async () => {
    const response = await remove({ reason: 'prohibited', note: ' Shows a face ' });
    expect(location(response)).toBe(`/listings/${ID}`);
    expect(calls).toEqual([{ url: `${API}/admin/v1/listings/${ID}/photos/${PHOTO}/remove`, method: 'POST', body: { reason: 'prohibited', note: 'Shows a face' } }]);
    expect(session().flash).toEqual({ kind: 'success', message: 'Photo removed.' });
  });

  it('refuses before any call without a reason or with a photo ID that is not a UUID', async () => {
    await remove({});
    expect(session().flash).toEqual({ kind: 'error', message: 'Choose a reason.' });
    expect((await remove({ reason: 'scam' }, 'not-a-uuid')).status).toBe(404);
    expect(calls).toEqual([]);
  });

  it('says when the photo is already gone', async () => {
    answer = problem(404, 'listing.photo_not_found', 'Not shown.');
    await remove({ reason: 'scam' });
    expect(session().flash).toEqual({ kind: 'error', message: 'The ad no longer shows this photo.' });
  });
});

describe('report case decisions', () => {
  it('resolve sends the outcome and note; dismiss sends the note only', async () => {
    await reports(request(`/reports/${ID}/decide`, { decision: 'resolve', outcome: 'content_removed', note: 'Removed' }), params());
    await reports(request(`/reports/${ID}/decide`, { decision: 'dismiss', outcome: 'content_removed' }), params());
    expect(calls.map((c) => [c.url, c.body])).toEqual([
      [`${API}/admin/v1/reports/${ID}/resolve`, { outcome: 'content_removed', note: 'Removed' }],
      [`${API}/admin/v1/reports/${ID}/dismiss`, { note: null }],
    ]);
  });

  it('needs a known outcome to resolve', async () => {
    await reports(request(`/reports/${ID}/decide`, { decision: 'resolve' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'Choose an outcome.' });
    await reports(request(`/reports/${ID}/decide`, { decision: 'resolve', outcome: 'banned' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'Choose an outcome.' });
    expect(calls).toEqual([]);
  });

  it('explains admin.own_case', async () => {
    answer = problem(403, 'admin.own_case', 'You cannot decide a case about yourself.');
    await reports(request(`/reports/${ID}/decide`, { decision: 'dismiss' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'You cannot handle this case: it is about your own account or content, or you filed one of its reports.' });
  });
});

describe('suspension', () => {
  it('suspend needs a known reason and the confirmation, then sends reason and note', async () => {
    await users(request(`/users/${ID}/actions`, { action: 'suspend', reason: 'scam' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'Tick the confirmation box to suspend the account.' });
    await users(request(`/users/${ID}/actions`, { action: 'suspend', reason: 'bad', confirm: 'yes' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'Choose a reason.' });
    expect(calls).toEqual([]);

    answer = () => new Response(JSON.stringify({ id: ID }), { status: 201, headers: { 'Content-Type': 'application/json' } });
    await users(request(`/users/${ID}/actions`, { action: 'suspend', reason: 'scam', confirm: 'yes', note: 'Synthetic' }), params());
    await users(request(`/users/${ID}/actions`, { action: 'unsuspend', reason: 'scam', note: 'Appeal' }), params());
    expect(calls.map((c) => [c.url, c.body])).toEqual([
      [`${API}/admin/v1/users/${ID}/suspend`, { reason: 'scam', note: 'Synthetic' }],
      [`${API}/admin/v1/users/${ID}/unsuspend`, { note: 'Appeal' }],
    ]);
  });

  it('shows the API message for admin.enforcement_failed (502), which says whether anything was recorded', async () => {
    answer = problem(502, 'admin.enforcement_failed', 'The suspension was recorded, but the identity provider did not respond. Apply it again.');
    await users(request(`/users/${ID}/actions`, { action: 'suspend', reason: 'scam', confirm: 'yes' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'The suspension was recorded, but the identity provider did not respond. Apply it again.' });
  });

  it('an unknown action is refused', async () => {
    await users(request(`/users/${ID}/actions`, { action: 'delete' }), params());
    expect(session().flash).toEqual({ kind: 'error', message: 'Something went wrong. Try again.' });
    expect(calls).toEqual([]);
  });
});

describe('audit chain check', () => {
  it('reports the result and the rate limit', async () => {
    answer = () => new Response(JSON.stringify({ checked: 5, lastSequence: 5, valid: true, firstInvalidSequence: null }), { status: 200, headers: { 'Content-Type': 'application/json' } });
    await verify(request('/audit/verify', {}));
    expect(calls).toEqual([{ url: `${API}/admin/v1/audit/verify`, method: 'POST', body: {} }]);
    expect(session().flash?.message).toMatch(/intact: 5 entries/);
    answer = problem(429, 'rate_limited', 'Too many requests.');
    await verify(request('/audit/verify', {}));
    expect(session().flash).toEqual({ kind: 'error', message: 'The chain can be verified twice a minute. Wait a minute and try again.' });
  });

  it('a 401 from the API ends the session and goes to sign-in', async () => {
    answer = problem(401, 'auth.unauthenticated', 'Sign in.');
    const response = await verify(request('/audit/verify', {}));
    expect(location(response)).toBe('/auth/login');
    expect(runtime().store.get(sessionId, Date.now())).toBeNull();
  });
});

describe('photos', () => {
  const PHOTO = '00000005-0000-7000-8000-000000000001';
  let photo: (request: NextRequest, context: { params: Promise<{ id: string; variant: string }> }) => Promise<Response>;
  let sent: { url: string; authorization: string | null }[];
  let cookie: string | undefined;

  beforeAll(async () => {
    vi.doMock('next/headers', () => ({
      headers: async () => new Headers({ 'x-correlation-id': 'c-1' }),
      cookies: async () => ({ get: () => (cookie ? { value: cookie } : undefined) }),
    }));
    vi.resetModules();
    ({ runtime } = await import('@/lib/server/runtime'));
    photo = (await import('@/app/photos/[id]/[variant]/route')).GET;
  });

  beforeEach(() => {
    sent = [];
    cookie = sessionId;
    session().permissions = ['listing.moderate'];
    answer = () => new Response(new Uint8Array([0xff, 0xd8, 0xff]), { headers: { 'Content-Type': 'image/jpeg', 'Set-Cookie': 'x=1' } });
    vi.stubGlobal('fetch', async (input: RequestInfo | URL, init?: RequestInit) => {
      sent.push({ url: String(input), authorization: new Headers(init?.headers).get('authorization') });
      return answer();
    });
  });

  const get = (id = PHOTO, variant = 'medium') => photo(new NextRequest(`${PORTAL}/photos/${id}/${variant}`), { params: Promise.resolve({ id, variant }) });

  it('passes the photo on with the session token and only its own headers', async () => {
    const response = await get();
    expect(response.status).toBe(200);
    expect([...new Uint8Array(await response.arrayBuffer())]).toEqual([0xff, 0xd8, 0xff]);
    expect(response.headers.get('content-type')).toBe('image/jpeg');
    expect(response.headers.get('cache-control')).toBe('no-store');
    expect(response.headers.get('set-cookie')).toBeNull();
    expect(sent).toEqual([{ url: `${API}/media/v1/photos/${PHOTO}/medium`, authorization: 'Bearer synthetic-access' }]);
  });

  it('refuses before any call: a bad ID or size, no session, no permission to moderate', async () => {
    expect((await get('../../admin/v1/me')).status).toBe(404);
    expect((await get(PHOTO, 'original')).status).toBe(404);
    session().permissions = ['reports.view'];
    expect((await get()).status).toBe(403);
    cookie = undefined;
    expect((await get()).status).toBe(401);
    expect(sent).toEqual([]);
  });

  it('never serves anything but a JPEG, and hides API errors behind the status', async () => {
    answer = () => new Response('<script>1</script>', { headers: { 'Content-Type': 'text/html' } });
    expect((await get()).status).toBe(502);
    for (const [api, portal] of [[404, 404], [429, 429], [503, 502]]) {
      answer = () => new Response('{"code":"media.not_found"}', { status: api });
      const response = await get();
      expect(response.status).toBe(portal);
      expect(await response.text()).toBe('');
    }
  });

  it('ends the session when the API no longer accepts it', async () => {
    answer = () => new Response(null, { status: 401 });
    expect((await get()).status).toBe(401);
    expect(runtime().store.get(sessionId, Date.now())).toBeNull();
  });
});
