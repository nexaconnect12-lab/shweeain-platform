import type { NextRequest } from 'next/server';
import { removePhoto } from '@/lib/server/moderation';

export const dynamic = 'force-dynamic';

export async function POST(request: NextRequest, { params }: { params: Promise<{ id: string; photoId: string }> }) {
  const { id, photoId } = await params;
  return removePhoto(request, id, photoId);
}
