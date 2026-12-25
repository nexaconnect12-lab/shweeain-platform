import type { NextRequest } from 'next/server';
import { path } from '@/lib/api/client';
import type { MasterChange } from '@/lib/api/types';
import { isMasterKind, MASTER_ID, masterDataBody } from '@/lib/master-data';
import { handleAction, refuse } from '@/lib/server/actions';
import { authText, masterText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Adds or changes one record of master data. */
export async function POST(request: NextRequest, { params }: { params: Promise<{ kind: string; id: string }> }) {
  const { kind, id } = await params;
  if (!isMasterKind(kind) || !MASTER_ID.test(id)) {
    return refuse(404, authText.forbiddenRequest);
  }

  return handleAction(request, `/master-data/${kind}/${id}`, async (ctx) => {
    const body = masterDataBody(kind, id, (name) => ctx.text(name));
    const change = await ctx.post<MasterChange>(id === 'new' ? path`/admin/v1/master-data/${kind}` : path`/admin/v1/master-data/${kind}/${id}`, body);
    return {
      flash: { kind: 'success', message: change?.summary ? masterText.saved : masterText.nothingChanged },
      redirectTo: `/master-data/${kind}`,
    };
  });
}
