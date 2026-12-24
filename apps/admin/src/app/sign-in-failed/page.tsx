import type { Metadata } from 'next';
import { PublicShell } from '@/components/PublicShell';
import { authText } from '@/lib/strings';

export const metadata: Metadata = { title: authText.failedTitle };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

const reasons: Record<string, string> = { mfa: authText.mfaRequired, cancelled: authText.cancelled, expired: authText.expired };

export default async function SignInFailedPage({ searchParams }: Props) {
  const reason = (await searchParams).reason;
  const text = typeof reason === 'string' && reason in reasons ? reasons[reason] : authText.failedBody;
  return (
    <PublicShell>
      <h1>{authText.failedTitle}</h1>
      <p role="alert">{text}</p>
      <p>
        <a href="/auth/login" className="button-link">
          {authText.signInAgain}
        </a>
      </p>
    </PublicShell>
  );
}
