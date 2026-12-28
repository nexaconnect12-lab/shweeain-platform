import { readConfig } from '@/lib/config';
import { visitorHeaders } from '@/lib/visitor';

export const dynamic = 'force-dynamic';

const ACTIONS = new Set(['check', 'export', 'deletion', 'deletion/cancel']);
const TIMEOUT_MS = 30_000;
/** As long as Core.Api lets one download take (Export:MaxMinutes). */
const DOWNLOAD_TIMEOUT_MS = 30 * 60_000;

const answer = (status: number, code: string) => Response.json({ code }, { status, headers: { 'Cache-Control': 'no-store' } });

/**
 * Passes the link a suspended person got by e-mail on to the API (ADR-0032). The secret is in the body only, so it
 * reaches no log, and nothing is cached. No cookies are involved: whoever has the link may use it.
 */
export async function POST(request: Request, { params }: { params: Promise<{ action: string[] }> }) {
  const action = (await params).action.join('/');
  if (!ACTIONS.has(action)) {
    return answer(404, 'not_found');
  }

  const body = (await request.json().catch(() => null)) as { token?: unknown } | null;
  const token = body?.token;
  if (typeof token !== 'string' || !/^[A-Za-z0-9_-]{43}$/.test(token)) {
    return answer(404, 'data_link.invalid');
  }

  const { apiUrl } = readConfig();
  if (!apiUrl) {
    return answer(503, 'unavailable');
  }

  const visitor = await visitorHeaders();
  let response: Response;
  try {
    response = await fetch(`${apiUrl}/profile/v1/data-link/${action}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...visitor },
      body: JSON.stringify({ token }),
      redirect: 'error',
      cache: 'no-store',
      signal: AbortSignal.any([request.signal, AbortSignal.timeout(action === 'export' ? DOWNLOAD_TIMEOUT_MS : TIMEOUT_MS)]),
    });
  } catch {
    return answer(502, 'unavailable');
  }

  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as { code?: unknown } | null;
    return answer(response.status, typeof problem?.code === 'string' ? problem.code : 'unavailable');
  }

  if (action === 'export') {
    return new Response(response.body, { headers: { 'Content-Type': 'application/zip', 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' } });
  }

  return Response.json(await response.json(), { headers: { 'Cache-Control': 'no-store' } });
}
