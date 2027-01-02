import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import { UUID } from '@/lib/server/actions';
import { picture, refusePicture } from '@/lib/server/picture';

export const dynamic = 'force-dynamic';

/** The screenshot somebody sent with feedback. */
export async function GET(_request: NextRequest, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return UUID.test(id) ? picture('reports.view', path`/admin/v1/feedback/${id}/screenshot`) : refusePicture(404);
}
