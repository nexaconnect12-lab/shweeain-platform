import type { NextRequest } from 'next/server';
import { ActionInputError, handleAction } from '@/lib/server/actions';
import { errorText, userText } from '@/lib/strings';

export const dynamic = 'force-dynamic';

/** Finds an account by its email address. A POST, so the address is in no page address, history or log. */
export async function POST(request: NextRequest) {
  return handleAction(request, '/users', async (ctx) => {
    const email = ctx.text('email');
    if (!email || email.length > 254 || !/^[^\s@,;<>]+@[^\s@,;<>]+$/.test(email)) {
      throw new ActionInputError(userText.invalidEmail);
    }

    const found = await ctx.post<{ userId: string }>('/admin/v1/users/find', { email });
    if (!found) {
      throw new ActionInputError(errorText.unexpected);
    }

    return { flash: { kind: 'success', message: userText.found }, redirectTo: `/users/${found.userId}` };
  });
}
