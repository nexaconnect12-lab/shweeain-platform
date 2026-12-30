import { apiPhoto, isApiError } from '@/lib/api/client';
import { runtime } from '@/lib/server/runtime';
import { correlationId, currentSession } from '@/lib/server/session';

/** No body: the browser shows the image's text alternative. */
export const refusePicture = (status: number) => new Response(null, { status });

/** A JPEG that needs the session's access token, which the browser does not have (BFF). Core.Api decides as well. */
export async function picture(permission: string, apiPath: string): Promise<Response> {
  const session = await currentSession();
  if (!session) {
    return refusePicture(401);
  }

  // Set from GET /admin/v1/me when the page around the photo was rendered.
  if (!session.permissions.includes(permission)) {
    return refusePicture(403);
  }

  const { config, store } = runtime();
  try {
    const body = await apiPhoto({ baseUrl: config.apiBaseUrl, accessToken: session.accessToken, correlationId: await correlationId(), path: apiPath });
    return new Response(body, {
      headers: { 'Content-Type': 'image/jpeg', 'Content-Disposition': 'inline', 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' },
    });
  } catch (error) {
    if (!isApiError(error)) {
      throw error;
    }

    if (error.status === 401) {
      store.destroy(session);
    }

    return refusePicture([401, 403, 404, 429].includes(error.status) ? error.status : 502);
  }
}
