import type { NextRequest } from 'next/server';
import { adRulesBody } from '@/lib/ad-rules';
import { handleAction } from '@/lib/server/actions';
import { masterText, settingsText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Saves the ad rules. */
export function POST(request: NextRequest) {
  return handleAction(request, '/settings', async (ctx) => {
    const change = await ctx.post<{ summary: string | null }>('/admin/v1/settings/ad-rules', adRulesBody((name) => ctx.text(name)));
    return { flash: { kind: 'success', message: change?.summary ? settingsText.saved : masterText.nothingChanged }, redirectTo: '/settings' };
  });
}
