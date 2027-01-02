import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import { UUID } from '@/lib/server/actions';
import { picture, refusePicture } from '@/lib/server/picture';

export const dynamic = 'force-dynamic';

const VARIANTS = ['medium', 'large'];

/** A photo of an ad, for the moderation pages: live ads for everyone, ads waiting for review for moderators. */
export async function GET(_request: NextRequest, { params }: { params: Promise<{ id: string; variant: string }> }) {
  const { id, variant } = await params;
  return UUID.test(id) && VARIANTS.includes(variant) ? picture('listing.moderate', path`/media/v1/photos/${id}/${variant}`) : refusePicture(404);
}
