import type { NextRequest } from 'next/server';
import { rejectSeveral } from '@/lib/server/bulk';

export const dynamic = 'force-dynamic';

export async function POST(request: NextRequest) {
  return rejectSeveral(request, 'listings');
}
