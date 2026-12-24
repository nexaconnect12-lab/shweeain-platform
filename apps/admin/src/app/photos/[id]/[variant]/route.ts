import type { NextRequest } from 'next/server';
import { apiPhoto, isApiError, path } from '@/lib/api/client';
import { UUID } from '@/lib/server/actions';
import { runtime } from '@/lib/server/runtime';
import { correlationId, currentSession } from '@/lib/server/session';

export const dynamic = 'force-dynamic';

const VARIANTS = ['medium', 'large'];

/** No body: the browser shows the image's text alternative. */
const refuse = (status: number) => new Response(null, { status });

/**
 * A photo of an ad, for the moderation pages. The browser has no access token (BFF), so the portal reads the photo from
 * Core.Api with the session's. Core.Api decides: live ads for everyone, ads waiting for review for moderators.
 */
export async function GET(_request: NextRequest, { params }: { params: Promise<{ id: string; variant: string }> }) {
  const { id, variant } = await params;
  if (!UUID.test(id) || !VARIANTS.includes(variant)) {
    return refuse(404);
  }

  const session = await currentSession();
  if (!session) {
    return refuse(401);
  }

  // Set from GET /admin/v1/me when the page around the photo was rendered.
  if (!session.permissions.includes('listing.moderate')) {
    return refuse(403);
  }

  const { config, store } = runtime();
  try {
    const body = await apiPhoto({ baseUrl: config.apiBaseUrl, accessToken: session.accessToken, correlationId: await correlationId(), path: path`/media/v1/photos/${id}/${variant}` });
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

    return refuse([401, 403, 404, 429].includes(error.status) ? error.status : 502);
  }
}
