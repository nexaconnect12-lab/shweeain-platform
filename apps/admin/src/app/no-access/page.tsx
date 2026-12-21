import type { Metadata } from 'next';
import { PublicShell } from '@/components/PublicShell';
import { CsrfField } from '@/components/ui';
import { currentSession } from '@/lib/server/session';
import { app, authText } from '@/lib/strings';

export const metadata: Metadata = { title: authText.noAccessTitle };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

/** GET /admin/v1/me answered 403: no admin role, or (reason=suspended) the administrator's own account is suspended. */
export default async function NoAccessPage({ searchParams }: Props) {
  const suspended = (await searchParams).reason === 'suspended';
  const session = await currentSession();
  return (
    <PublicShell>
      <h1>{suspended ? authText.suspendedTitle : authText.noAccessTitle}</h1>
      <p>{suspended ? authText.suspendedBody : authText.noAccessBody}</p>
      {session ? (
        <form method="post" action="/auth/logout">
          <CsrfField token={session.csrfToken} />
          <button type="submit">{app.signOut}</button>
        </form>
      ) : (
        <p>
          <a href="/auth/login" className="button-link">
            {authText.signIn}
          </a>
        </p>
      )}
    </PublicShell>
  );
}
