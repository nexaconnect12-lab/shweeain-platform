import { describe, expect, it } from 'vitest';
import { ApiError, apiRequest, errorMessage, path } from '@/lib/api/client';
import { errorText } from '@/lib/strings';

function fake(status: number, body?: unknown, contentType = 'application/problem+json') {
  const calls: { url: string; init?: RequestInit }[] = [];
  const fetcher = (async (input: RequestInfo | URL, init?: RequestInit) => {
    calls.push({ url: String(input), init });
    return new Response(body === undefined ? null : typeof body === 'string' ? body : JSON.stringify(body), { status, headers: { 'Content-Type': contentType } });
  }) as typeof fetch;
  return { fetcher, calls };
}

const base = { baseUrl: 'http://127.0.0.1:5101', accessToken: 'tok', correlationId: 'corr-1234', method: 'GET' as const, path: '/admin/v1/me' };

async function failure(status: number, body?: unknown): Promise<ApiError> {
  try {
    await apiRequest({ ...base, fetcher: fake(status, body).fetcher });
  } catch (error) {
    return error as ApiError;
  }

  throw new Error('expected a failure');
}

describe('apiRequest', () => {
  it('sends the bearer token and the correlation ID, and JSON bodies', async () => {
    const { fetcher, calls } = fake(200, { ok: true }, 'application/json');
    expect(await apiRequest({ ...base, method: 'POST', path: '/admin/v1/x', body: { a: 1 }, fetcher })).toEqual({ ok: true });
    const headers = calls[0]?.init?.headers as Record<string, string>;
    expect(calls[0]?.url).toBe('http://127.0.0.1:5101/admin/v1/x');
    expect(headers.Authorization).toBe('Bearer tok');
    expect(headers['X-Correlation-Id']).toBe('corr-1234');
    expect(headers['Content-Type']).toBe('application/json');
    expect(calls[0]?.init?.body).toBe('{"a":1}');
  });

  it('answers null for 204', async () => {
    expect(await apiRequest({ ...base, fetcher: fake(204).fetcher })).toBeNull();
  });

  it('maps problem details to ApiError with the code', async () => {
    const error = await failure(409, { title: 'Closed', status: 409, code: 'admin.case_closed' });
    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(409);
    expect(error.code).toBe('admin.case_closed');
  });

  it('reports network failures as status 0', async () => {
    const fetcher = (async () => {
      throw new TypeError('fetch failed');
    }) as typeof fetch;
    const error = (await apiRequest({ ...base, fetcher }).catch((e: unknown) => e)) as ApiError;
    expect(error.status).toBe(0);
  });

  it('encodes values in paths', () => {
    expect(path`/admin/v1/users/${'a/../b'}/suspend`).toBe('/admin/v1/users/a%2F..%2Fb/suspend');
  });
});

describe('errorMessage', () => {
  it('uses the text for known codes', async () => {
    expect(errorMessage(await failure(403, { code: 'listing.own_listing', title: 'x' }))).toBe(errorText.codes['listing.own_listing']);
    expect(errorMessage(await failure(409, { code: 'admin.case_closed' }))).toBe(errorText.codes['admin.case_closed']);
    expect(errorMessage(await failure(403, { code: 'admin.self' }))).toBe(errorText.codes['admin.self']);
    expect(errorMessage(await failure(502, { code: 'admin.enforcement_failed' }))).toBe(errorText.codes['admin.enforcement_failed']);
    expect(errorMessage(await failure(409, { code: 'admin.not_suspended' }))).toBe(errorText.codes['admin.not_suspended']);
    expect(errorMessage(await failure(403, { code: 'admin.target_protected' }))).toMatch(/super administrator/);
    expect(errorMessage(await failure(403, { code: 'admin.actor_suspended' }))).toMatch(/Your own account is suspended/);
    expect(errorMessage(await failure(403, { code: 'admin.own_case' }))).toMatch(/filed one of its reports/);
  });

  it('falls back to the status for unknown codes and bodies', async () => {
    expect(errorMessage(await failure(403, { code: 'something.new' }))).toBe(errorText.forbidden);
    expect(errorMessage(await failure(404, 'not json'))).toBe(errorText.notFound);
    expect(errorMessage(await failure(429))).toBe(errorText.rateLimited);
    expect(errorMessage(await failure(503))).toBe(errorText.server);
    expect(errorMessage(new ApiError(0, null, null))).toBe(errorText.unreachable);
    expect(errorMessage(new Error('x'))).toBe(errorText.unexpected);
  });

  it('shows validation messages', async () => {
    const message = errorMessage(await failure(400, { title: 'One or more validation errors occurred.', errors: { reason: ['reason is scam, spam.'] } }));
    expect(message).toContain('reason is scam, spam.');
  });

  it('ignores codes with unexpected characters', async () => {
    const error = await failure(403, { code: '<script>' });
    expect(error.code).toBeNull();
  });
});
