import type { NextRequest } from 'next/server';
import { decide } from '@/lib/server/moderation';

export const dynamic = 'force-dynamic';

export async function POST(request: NextRequest, { params }: { params: Promise<{ id: string }> }) {
  return decide(request, 'listings', (await params).id);
}
