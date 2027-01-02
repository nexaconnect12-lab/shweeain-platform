import { headers } from 'next/headers';
import { AppLink as Link } from '@/components/AppLink';
import type { ReactNode } from 'react';
import { CsrfField, FlashMessage } from '@/components/ui';
import { currentAdmin, takeFlash } from '@/lib/server/session';
import { app, nav } from '@/lib/strings';

const links: { href: string; text: string; permission: string }[] = [
  { href: '/', text: nav.dashboard, permission: 'admin.access' },
  { href: '/listings', text: nav.listings, permission: 'listing.moderate' },
  { href: '/wanted', text: nav.wanted, permission: 'wanted.moderate' },
  { href: '/ads', text: nav.ads, permission: 'listing.moderate' },
  { href: '/reports', text: nav.reports, permission: 'reports.view' },
  { href: '/appeals', text: nav.appeals, permission: 'reports.view' },
  { href: '/feedback', text: nav.feedback, permission: 'reports.view' },
  { href: '/app-errors', text: nav.appErrors, permission: 'reports.view' },
  { href: '/users', text: nav.users, permission: 'users.view' },
  { href: '/master-data', text: nav.masterData, permission: 'masterdata.view' },
  { href: '/statistics', text: nav.statistics, permission: 'statistics.view' },
  { href: '/settings', text: nav.settings, permission: 'settings.manage' },
  { href: '/audit', text: nav.audit, permission: 'audit.view' },
];

function isCurrent(href: string, path: string): boolean {
  return href === '/' ? path === '/' : path === href || path.startsWith(`${href}/`);
}

/** Every signed-in page: the session and admin access are checked here and again by each page. */
export default async function PortalLayout({ children }: { children: ReactNode }) {
  const { session, me } = await currentAdmin();
  const flash = await takeFlash();
  const path = ((await headers()).get('x-admin-path') ?? '/').split('?')[0] ?? '/';
  return (
    <>
      <a className="skip-link" href="#main">
        {app.skipToContent}
      </a>
      <header className="site-header">
        <p className="brand">
          <Link href="/">{app.title}</Link>
        </p>
        <nav aria-label={app.mainNav}>
          <ul>
            {links
              .filter((l) => me.permissions.includes(l.permission))
              .map((l) => (
                <li key={l.href}>
                  <Link href={l.href} aria-current={isCurrent(l.href, path) ? 'page' : undefined}>
                    {l.text}
                  </Link>
                </li>
              ))}
          </ul>
        </nav>
        <div className="account">
          <p>
            {app.signedInAs} <span className="mono">{me.userId}</span>
            <br />
            {app.roles}: {me.roles.length > 0 ? me.roles.join(', ') : '–'}
          </p>
          <form method="post" action="/auth/logout">
            <CsrfField token={session.csrfToken} />
            <button type="submit" className="button-secondary">
              {app.signOut}
            </button>
          </form>
        </div>
      </header>
      <main id="main" tabIndex={-1}>
        <FlashMessage flash={flash} />
        {children}
      </main>
    </>
  );
}
