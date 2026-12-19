import { androidAssetLinks } from '@/lib/app-links';

export const dynamic = 'force-dynamic';

/** Served at /.well-known/assetlinks.json (rewrite in next.config.ts); 404 until the app identity is configured. */
export function GET() {
  const body = androidAssetLinks();
  return body ? Response.json(body, { headers: { 'Cache-Control': 'public, max-age=3600' } }) : new Response('Not found', { status: 404 });
}
