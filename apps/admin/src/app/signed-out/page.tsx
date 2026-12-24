import type { Metadata } from 'next';
import { PublicShell } from '@/components/PublicShell';
import { authText } from '@/lib/strings';

export const metadata: Metadata = { title: authText.signedOutTitle };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

/** `?idp=unreachable` or `?idp=unsupported`: only the portal session ended (src/app/auth/logout/route.ts). */
const NOTICES: Record<string, string> = { unreachable: authText.idpUnreachable, unsupported: authText.idpNoEndSession };

export default async function SignedOutPage({ searchParams }: Props) {
  const idp = (await searchParams).idp;
  const notice = typeof idp === 'string' ? NOTICES[idp] : undefined;
  return (
    <PublicShell>
      <h1>{authText.signedOutTitle}</h1>
      <p>{authText.signedOutBody}</p>
      {notice ? (
        <p className="flash flash-error" role="alert">
          {notice}
        </p>
      ) : null}
      <p>
        {/* A plain link: /auth/login is a route handler that redirects to the identity provider. */}
        <a href="/auth/login" className="button-link">
          {authText.signInAgain}
        </a>
      </p>
    </PublicShell>
  );
}
