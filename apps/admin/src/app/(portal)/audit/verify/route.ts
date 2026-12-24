import type { NextRequest } from 'next/server';
import { isApiError } from '@/lib/api/client';
import type { AuditVerification } from '@/lib/api/types';
import { ActionInputError, handleAction } from '@/lib/server/actions';
import { auditText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Recomputes the audit hash chain (the API records the check itself in the log and allows it twice a minute). */
export async function POST(request: NextRequest) {
  return handleAction(request, '/audit', async (ctx) => {
    let result: AuditVerification | null;
    try {
      result = await ctx.post<AuditVerification>('/admin/v1/audit/verify');
    } catch (error) {
      if (isApiError(error) && error.status === 429) {
        throw new ActionInputError(auditText.verifyRateLimited);
      }

      throw error;
    }

    if (!result) {
      throw new Error('empty verification result');
    }

    return {
      flash: result.valid
        ? { kind: 'success', message: auditText.verifyValid(result.checked, result.lastSequence) }
        : { kind: 'error', message: auditText.verifyInvalid(result.checked, result.firstInvalidSequence) },
      redirectTo: '/audit',
    };
  });
}
