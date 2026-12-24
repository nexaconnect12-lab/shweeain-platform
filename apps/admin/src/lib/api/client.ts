import { errorText } from '@/lib/strings';

/** An answer from the admin API that is not a success (RFC 7807 problem details), or no answer at all (status 0). */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly code: string | null,
    public readonly title: string | null,
    public readonly fields: Record<string, string[]> = {},
  ) {
    super(`Admin API ${status}${code ? ` ${code}` : ''}`);
    this.name = 'ApiError';
  }
}

export interface ApiRequest {
  baseUrl: string;
  accessToken: string;
  correlationId: string;
  method: 'GET' | 'POST';
  /** Path below the base URL, already encoded (see {@link path}). */
  path: string;
  body?: unknown;
  fetcher?: typeof fetch;
  timeoutMs?: number;
}

const SAFE_CODE = /^[a-z][a-z0-9_.]{1,80}$/;

/** Builds an API path from literal parts and values, encoding every value. */
export function path(strings: TemplateStringsArray, ...values: (string | number)[]): string {
  return strings.reduce((out, s, i) => out + s + (i < values.length ? encodeURIComponent(String(values[i])) : ''), '');
}

async function problem(response: Response): Promise<ApiError> {
  let code: string | null = null;
  let title: string | null = null;
  const fields: Record<string, string[]> = {};
  try {
    const body = (await response.json()) as { code?: unknown; title?: unknown; errors?: unknown };
    code = typeof body.code === 'string' && SAFE_CODE.test(body.code) ? body.code : null;
    title = typeof body.title === 'string' ? body.title.slice(0, 300) : null;
    if (body.errors && typeof body.errors === 'object') {
      for (const [field, messages] of Object.entries(body.errors as Record<string, unknown>)) {
        if (Array.isArray(messages)) {
          fields[field] = messages.filter((m): m is string => typeof m === 'string').map((m) => m.slice(0, 300));
        }
      }
    }
  } catch {
    // Not JSON: the status alone decides the message.
  }

  return new ApiError(response.status, code, title, fields);
}

/** Calls the admin API with the session's access token. 204 answers null. Throws {@link ApiError}. */
export async function apiRequest<T>(request: ApiRequest): Promise<T | null> {
  const headers: Record<string, string> = {
    Authorization: `Bearer ${request.accessToken}`,
    Accept: 'application/json',
    'X-Correlation-Id': request.correlationId,
  };
  if (request.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  let response: Response;
  try {
    response = await (request.fetcher ?? fetch)(`${request.baseUrl}${request.path}`, {
      method: request.method,
      headers,
      body: request.body === undefined ? undefined : JSON.stringify(request.body),
      cache: 'no-store',
      redirect: 'error',
      signal: AbortSignal.timeout(request.timeoutMs ?? 15_000),
    });
  } catch {
    throw new ApiError(0, null, null);
  }

  if (!response.ok) {
    throw await problem(response);
  }

  if (response.status === 204) {
    return null;
  }

  try {
    return (await response.json()) as T;
  } catch {
    throw new ApiError(502, null, null);
  }
}

/**
 * Reads a photo with the session's access token and passes its bytes on as a stream. Anything but a JPEG (all the API
 * stores) is refused, so the portal never serves another type from its own origin. Throws {@link ApiError}.
 */
export async function apiPhoto(request: Pick<ApiRequest, 'baseUrl' | 'accessToken' | 'correlationId' | 'path'>): Promise<ReadableStream<Uint8Array>> {
  let response: Response;
  try {
    response = await fetch(`${request.baseUrl}${request.path}`, {
      headers: { Authorization: `Bearer ${request.accessToken}`, Accept: 'image/jpeg', 'X-Correlation-Id': request.correlationId },
      cache: 'no-store',
      redirect: 'error',
      signal: AbortSignal.timeout(15_000),
    });
  } catch {
    throw new ApiError(0, null, null);
  }

  if (!response.ok) {
    throw await problem(response);
  }

  if (!/^image\/jpeg\s*(;|$)/i.test(response.headers.get('content-type') ?? '') || !response.body) {
    await response.body?.cancel();
    throw new ApiError(502, null, null);
  }

  return response.body;
}

/** A readable message for an API failure: the error code's text when known, otherwise one for the status. */
export function errorMessage(error: unknown): string {
  if (!isApiError(error)) {
    return errorText.unexpected;
  }

  // The API's own message says whether anything was recorded (suspend: recorded, repeat; lift: nothing changed).
  if (error.code === 'admin.enforcement_failed' && error.title) {
    return error.title;
  }

  const known = error.code ? errorText.codes[error.code] : undefined;
  if (known) {
    return known;
  }

  const fieldMessages = Object.values(error.fields).flat();
  if (error.status === 400 && fieldMessages.length > 0) {
    return `${errorText.invalid} ${fieldMessages.join(' ')}`;
  }

  switch (error.status) {
    case 0:
      return errorText.unreachable;
    case 400:
    case 422:
      return error.title ? `${errorText.invalid} ${error.title}` : errorText.invalid;
    case 401:
      return errorText.unauthenticated;
    case 403:
      return errorText.forbidden;
    case 404:
      return errorText.notFound;
    case 409:
      return errorText.conflict;
    case 429:
      return errorText.rateLimited;
    default:
      return error.status >= 500 ? errorText.server : errorText.unexpected;
  }
}

/** Type guard by name: the bundler may load this module more than once, so `instanceof` is not reliable across chunks. */
export function isApiError(error: unknown): error is ApiError {
  return error instanceof Error && error.name === 'ApiError' && typeof (error as ApiError).status === 'number';
}
