import { readConfig } from '@/lib/config';
import { FEEDBACK_TOPICS, MAX_SCREENSHOT_BYTES } from '@/lib/feedback';
import { visitorHeaders } from '@/lib/visitor';

export const dynamic = 'force-dynamic';

const TIMEOUT_MS = 30_000;

/**
 * Passes the feedback form on to the API. With JavaScript the form asks for JSON and keeps what was typed after an
 * error; without, the browser is sent back to the page. Only known fields are passed on.
 */
export async function POST(request: Request) {
  const wantsJson = request.headers.get('accept')?.includes('application/json') === true;
  let lang = 'my';
  const answer = (status: number, code?: string) =>
    wantsJson
      ? Response.json(code ? { code } : {}, { status, headers: { 'Cache-Control': 'no-store' } })
      : new Response(null, { status: 303, headers: { Location: `/${lang}/feedback?${code ? `error=${encodeURIComponent(code)}` : 'sent=1'}`, 'Cache-Control': 'no-store' } });

  // Another website must not make its visitors send feedback here.
  const site = request.headers.get('sec-fetch-site');
  if (site && site !== 'same-origin') {
    return Response.json({ code: 'cross_site' }, { status: 403 });
  }

  // Larger bodies arrive cut off (Next.js keeps at most 10 MB), so they are refused before reading.
  if (Number(request.headers.get('content-length') ?? 0) > MAX_SCREENSHOT_BYTES + 64 * 1024) {
    return answer(413, 'feedback.screenshot_too_large');
  }

  const form = await request.formData().catch(() => null);
  if (!form) {
    return answer(400, 'invalid');
  }

  const text = (name: string) => {
    const value = form.get(name);
    return typeof value === 'string' ? value : '';
  };
  lang = text('language') === 'en' ? 'en' : 'my';

  // People never see this field; simple robots fill in everything, and learn nothing from the answer.
  if (text('website') !== '') {
    return answer(201);
  }

  if (!FEEDBACK_TOPICS.some((topic) => topic === text('topic')) || text('text').trim() === '') {
    return answer(422, 'incomplete');
  }

  const { apiUrl } = readConfig();
  if (!apiUrl) {
    return answer(503, 'unavailable');
  }

  const body = new FormData();
  for (const [name, value] of [['topic', text('topic')], ['text', text('text')], ['email', text('email')], ['language', lang]] as const) {
    body.set(name, value);
  }

  const screenshot = form.get('screenshot');
  if (screenshot instanceof File && screenshot.size > 0) {
    body.set('screenshot', screenshot, 'screenshot'); // the name of the file can say something about the person
  }

  try {
    const response = await fetch(`${apiUrl}/feedback/v1`, {
      method: 'POST',
      headers: await visitorHeaders(),
      body,
      redirect: 'error',
      cache: 'no-store',
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
    if (response.ok) {
      return answer(201);
    }

    const problem = (await response.json().catch(() => null)) as { code?: unknown } | null;
    return answer(response.status, typeof problem?.code === 'string' ? problem.code : response.status === 429 ? 'rate_limited' : 'unavailable');
  } catch {
    return answer(502, 'unavailable');
  }
}
