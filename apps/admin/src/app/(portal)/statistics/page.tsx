import type { Metadata } from 'next';
import { ErrorNotice, Field, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { Statistics } from '@/lib/api/types';
import { formatDate, formatMonth } from '@/lib/format';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, label, nav, statisticsText as t } from '@/lib/strings';

export const metadata: Metadata = { title: nav.statistics };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

const PLACE_KINDS = ['station', 'line', 'area'] as const;

/** Anonymous search counts, ads and reports (ADR-0024). A small search count is only ever "fewer than". */
export default async function StatisticsPage({ searchParams }: Props) {
  const { me } = await currentAdmin();
  if (!me.permissions.includes('statistics.view')) {
    return <NoPermission />;
  }

  const { period } = await searchParams;
  const wanted = typeof period === 'string' && /^(7d|30d|\d{4}-\d{2})$/.test(period) ? period : '30d';
  let data: Statistics;
  try {
    data = await adminGet<Statistics>(`/admin/v1/statistics?period=${wanted}`);
  } catch (error) {
    return (
      <>
        <PageHeader title={nav.statistics} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const { searches, days } = data;
  const countedFrom = searches?.countedFrom ?? null;
  /** `day` is the last day the number covers: before counting began there is no number, not a small one. */
  const notCounted = (day: string) => countedFrom === null || day < countedFrom;
  const count = (n: number | null, day: string) =>
    n !== null ? n.toLocaleString('en-SG') : !searches ? common.unknown : notCounted(day) ? t.notCounted : t.fewer(searches.hideBelow);
  const sum = (key: 'newListings' | 'newWanted' | 'rented' | 'reports') => days.reduce((total, d) => total + d[key], 0).toLocaleString('en-SG');
  const tiles: [string, string][] = [
    [t.searches, count(searches ? searches.total : null, data.to)],
    [t.noResult, count(searches ? searches.noResult : null, data.to)],
    [t.newListings, sum('newListings')],
    [t.newWanted, sum('newWanted')],
    [t.rented, sum('rented')],
    [t.reports, sum('reports')],
  ];
  return (
    <>
      <PageHeader title={nav.statistics}>
        <p>{t.intro}</p>
      </PageHeader>
      <form method="get" action="/statistics" className="filters" aria-label={common.filters}>
        <Field id="period" label={t.period}>
          <select key={data.period} id="period" name="period" defaultValue={data.period}>
            <option value="7d">{t.last(7)}</option>
            <option value="30d">{t.last(30)}</option>
            {data.months.map((m) => (
              <option key={m} value={m}>
                {formatMonth(m)}
              </option>
            ))}
          </select>
        </Field>
        <button type="submit">{t.show}</button>
      </form>
      <h2>{t.range(formatDate(data.from), formatDate(data.to))}</h2>
      {searches ? null : (
        <p className="flash flash-error" role="alert">
          {t.unavailable}
        </p>
      )}
      {countedFrom !== null && data.from < countedFrom ? <p className="hint">{t.countedFrom(formatDate(countedFrom))}</p> : null}
      <ul className="tiles">
        {tiles.map(([name, value]) => (
          <li key={name} className="tile">
            <p className="tile-value">{value}</p>
            <p className="tile-label">{name}</p>
          </li>
        ))}
      </ul>
      {searches ? (
        <section aria-labelledby="places">
          <h2 id="places">{t.places}</h2>
          <p className="hint">{t.placesHint(searches.hideBelow)}</p>
          <div className="columns">
            {PLACE_KINDS.map((kind) => {
              const places = searches.places.filter((p) => p.kind === kind);
              return (
                <div key={kind}>
                  <h3>{t.placeKinds[kind]}</h3>
                  {places.length === 0 ? (
                    <p>{notCounted(data.to) ? t.notCounted : t.noPlaces(searches.hideBelow)}</p>
                  ) : (
                    <table>
                      <caption className="visually-hidden">{t.placeKinds[kind]}</caption>
                      <thead>
                        <tr>
                          <th scope="col">{t.place}</th>
                          <th scope="col">{t.searches}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {places.map((p) => (
                          <tr key={p.place}>
                            <th scope="row">{p.nameEn}</th>
                            <td>{p.searches.toLocaleString('en-SG')}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  )}
                </div>
              );
            })}
          </div>
        </section>
      ) : null}
      <h2>{t.reasons}</h2>
      {data.reportReasons.length === 0 ? (
        <p>{t.noReports}</p>
      ) : (
        <table>
          <caption className="visually-hidden">{t.reasons}</caption>
          <thead>
            <tr>
              <th scope="col">{t.reason}</th>
              <th scope="col">{t.reports}</th>
            </tr>
          </thead>
          <tbody>
            {data.reportReasons.map((r) => (
              <tr key={r.reason}>
                <th scope="row">{label('reportReason', r.reason)}</th>
                <td>{r.count}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <h2>{t.perDay}</h2>
      <p className="hint">{t.perDayHint}</p>
      <TableScroll label={t.perDay}>
        <table>
          <caption className="visually-hidden">{t.perDay}</caption>
          <thead>
            <tr>
              <th scope="col">{t.day}</th>
              <th scope="col">{t.searches}</th>
              <th scope="col">{t.newListings}</th>
              <th scope="col">{t.newWanted}</th>
              <th scope="col">{t.rented}</th>
              <th scope="col">{t.reports}</th>
            </tr>
          </thead>
          <tbody>
            {[...days].reverse().map((d) => (
              <tr key={d.day}>
                <th scope="row">{formatDate(d.day)}</th>
                <td>{count(d.searches, d.day)}</td>
                <td>{d.newListings}</td>
                <td>{d.newWanted}</td>
                <td>{d.rented}</td>
                <td>{d.reports}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </TableScroll>
    </>
  );
}
