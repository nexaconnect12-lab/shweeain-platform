import type { ReactNode } from 'react';
import { app } from '@/lib/strings';

/** Pages shown without an admin session (signed out, sign-in failed, no access, not found). */
export function PublicShell({ children }: { children: ReactNode }) {
  return (
    <>
      <a className="skip-link" href="#main">
        {app.skipToContent}
      </a>
      <header className="site-header">
        <p className="brand">{app.title}</p>
      </header>
      <main id="main" tabIndex={-1} className="narrow">
        {children}
      </main>
    </>
  );
}
