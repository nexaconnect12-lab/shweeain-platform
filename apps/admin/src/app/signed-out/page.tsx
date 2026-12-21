import type { Metadata } from 'next';
import { PublicShell } from '@/components/PublicShell';
import { authText } from '@/lib/strings';

export const metadata: Metadata = { title: authText.signedOutTitle };

export default function SignedOutPage() {
  return (
    <PublicShell>
      <h1>{authText.signedOutTitle}</h1>
      <p>{authText.signedOutBody}</p>
      <p>
        {/* A plain link: /auth/login is a route handler that redirects to the identity provider. */}
        <a href="/auth/login" className="button-link">
          {authText.signInAgain}
        </a>
      </p>
    </PublicShell>
  );
}
