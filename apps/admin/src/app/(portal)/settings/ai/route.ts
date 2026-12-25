import type { NextRequest } from 'next/server';
import { aiSettingsBody } from '@/lib/ad-rules';
import { handleAction } from '@/lib/server/actions';
import { aiText, masterText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Saves the AI help settings. */
export function POST(request: NextRequest) {
  return handleAction(request, '/settings', async (ctx) => {
    const change = await ctx.post<{ summary: string | null }>('/admin/v1/settings/ai', aiSettingsBody((name) => ctx.text(name)));
    return { flash: { kind: 'success', message: change?.summary ? aiText.saved : masterText.nothingChanged }, redirectTo: '/settings' };
  });
}
