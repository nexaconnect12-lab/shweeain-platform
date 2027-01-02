import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { ErrorNotice, PageHeader } from '@/components/ui';
import type { Dashboard } from '@/lib/api/types';
import { cappedCount } from '@/lib/format';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { dashboardText } from '@/lib/strings';

export const metadata: Metadata = { title: dashboardText.title };

export default async function DashboardPage() {
  const { me } = await currentAdmin();
  let data: Dashboard;
  try {
    data = await adminGet<Dashboard>('/admin/v1/dashboard');
  } catch (error) {
    return (
      <>
        <PageHeader title={dashboardText.title} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const has = (p: string) => me.permissions.includes(p);
  const tiles: { label: string; value: string; href?: string; tone?: string }[] = [
    { label: dashboardText.pendingListings, value: cappedCount(data.pendingListings, data.pendingLimit), href: has('listing.moderate') ? '/listings' : undefined },
    { label: dashboardText.pendingWanted, value: cappedCount(data.pendingWanted, data.pendingLimit), href: has('wanted.moderate') ? '/wanted' : undefined },
    { label: dashboardText.openCases, value: String(data.openCases), href: has('reports.view') ? '/reports' : undefined },
    { label: dashboardText.urgentCases, value: String(data.urgentCases), tone: data.urgentCases > 0 ? 'urgent' : undefined },
    { label: dashboardText.overdueCases, value: String(data.overdueCases), tone: data.overdueCases > 0 ? 'overdue' : undefined },
    { label: dashboardText.openAppeals, value: String(data.openAppeals), href: has('reports.view') ? '/appeals' : undefined },
    { label: dashboardText.overdueAppeals, value: String(data.overdueAppeals), tone: data.overdueAppeals > 0 ? 'overdue' : undefined },
    { label: dashboardText.newFeedback, value: String(data.newFeedback), href: has('reports.view') ? '/feedback' : undefined },
    { label: dashboardText.activeSuspensions, value: String(data.activeSuspensions) },
  ];
  return (
    <>
      <PageHeader title={dashboardText.title} />
      <ul className="tiles">
        {tiles.map((t) => (
          <li key={t.label} className={`tile${t.tone ? ` tile-${t.tone}` : ''}`}>
            <p className="tile-value">{t.value}</p>
            <p className="tile-label">{t.label}</p>
            {t.href ? (
              <Link href={t.href}>
                {dashboardText.openQueue}
                <span className="visually-hidden">: {t.label}</span>
              </Link>
            ) : null}
          </li>
        ))}
      </ul>
    </>
  );
}
