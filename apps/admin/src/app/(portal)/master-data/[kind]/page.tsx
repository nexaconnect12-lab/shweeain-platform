import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import type { ReactNode } from 'react';
import { AppLink as Link } from '@/components/AppLink';
import { Badge, ErrorNotice, Field, NoPermission, PageHeader, TableScroll } from '@/components/ui';
import type { MasterAmenities, MasterLocation } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { isMasterKind, MASTER_KINDS, singaporeToday, stationStatus } from '@/lib/master-data';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, masterText, nav } from '@/lib/strings';

export const metadata: Metadata = { title: nav.masterData };

type Props = { params: Promise<{ kind: string }>; searchParams: Promise<Record<string, string | string[] | undefined>> };

interface Row {
  id: number;
  name: { en: string; my: string | null };
  editedAt: string | null;
  cells: ReactNode[];
}

/** One kind of master data as a table; administrators get a link to edit each record. */
export default async function MasterDataListPage({ params, searchParams }: Props) {
  const { kind } = await params;
  if (!isMasterKind(kind)) {
    notFound();
  }

  const { me } = await currentAdmin();
  if (!me.permissions.includes('masterdata.view')) {
    return <NoPermission />;
  }

  const canEdit = me.permissions.includes('masterdata.manage');
  const query = await searchParams;
  const lineFilter = typeof query.line === 'string' ? query.line : '';
  let headings: string[] = [];
  let rows: Row[] = [];
  let lineCodes: string[] = [];
  let failure: unknown = null;
  try {
    if (kind === 'amenities') {
      const data = await adminGet<MasterAmenities>('/admin/v1/master-data/amenities');
      const groups = new Map(data.categories.map((c) => [c.key, c.name.en]));
      headings = [masterText.category, masterText.shown];
      rows = data.amenities.map((a) => ({ ...a, cells: [groups.get(a.categoryKey) ?? a.categoryKey, a.isActive ? common.yes : common.no] }));
    } else {
      const data = await adminGet<MasterLocation>('/admin/v1/master-data/location');
      if (kind === 'stations') {
        const today = singaporeToday();
        lineCodes = data.lines.map((l) => l.code);
        headings = [masterText.lines, masterText.status];
        rows = data.stations
          .filter((s) => !lineFilter || s.lines.some((l) => l.lineCode === lineFilter))
          .map((s) => {
            const status = stationStatus(s, today);
            return {
              ...s,
              cells: [
                s.lines.map((l) => `${l.lineCode} ${l.stationCode}`).join(', '),
                <Badge key="status" tone={status === 'open' ? 'ok' : 'neutral'}>
                  {masterText.statuses[status]}
                </Badge>,
              ],
            };
          });
      } else if (kind === 'lines') {
        headings = [masterText.lineCode, masterText.transportType, masterText.colour];
        rows = data.lines.map((l) => ({ ...l, cells: [l.code, masterText.transportTypes[l.transportType] ?? l.transportType, l.colour] }));
      } else {
        const names = new Map(data.areas.map((a) => [a.key, a.name.en]));
        headings = [masterText.areaType, masterText.parent];
        rows = data.areas.map((a) => ({
          ...a,
          cells: [masterText.areaTypes[a.type] ?? a.type, a.parentKey ? (names.get(a.parentKey) ?? a.parentKey) : common.none],
        }));
      }
    }
  } catch (error) {
    failure = error;
  }

  const title = masterText.kinds[kind] ?? kind;
  return (
    <>
      <PageHeader title={title}>
        <p className="hint">{canEdit ? masterText.hint : masterText.readOnly}</p>
      </PageHeader>
      <nav aria-label={masterText.sections} className="pager">
        {MASTER_KINDS.map((k) => (
          <Link key={k} href={`/master-data/${k}`} aria-current={k === kind ? 'page' : undefined}>
            {masterText.kinds[k]}
          </Link>
        ))}
      </nav>
      {kind === 'amenities' ? <p>{masterText.notInApp}</p> : null}
      {canEdit ? (
        <p>
          <Link href={`/master-data/${kind}/new`} className="button-link">
            {masterText.add(masterText.one[kind] ?? kind)}
          </Link>
        </p>
      ) : null}
      {kind === 'stations' && lineCodes.length > 0 ? (
        <form method="get" action="/master-data/stations" className="filters" aria-label={common.filters}>
          <Field id="line" label={masterText.line}>
            <select id="line" name="line" defaultValue={lineCodes.includes(lineFilter) ? lineFilter : ''}>
              <option value="">{masterText.anyLine}</option>
              {lineCodes.map((code) => (
                <option key={code} value={code}>
                  {code}
                </option>
              ))}
            </select>
          </Field>
          <button type="submit">{common.apply}</button>
        </form>
      ) : null}
      {failure ? <ErrorNotice error={failure} /> : null}
      {!failure && rows.length === 0 ? <p>{masterText.empty}</p> : null}
      {rows.length > 0 ? (
        <TableScroll label={title}>
          <table>
            <caption className="visually-hidden">{title}</caption>
            <thead>
              <tr>
                <th scope="col">{masterText.name}</th>
                {headings.map((h) => (
                  <th key={h} scope="col">
                    {h}
                  </th>
                ))}
                <th scope="col">{masterText.edited}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id}>
                  <td>
                    {canEdit ? (
                      <Link href={`/master-data/${kind}/${r.id}`} aria-label={masterText.editLink(r.name.en)}>
                        {r.name.en}
                      </Link>
                    ) : (
                      r.name.en
                    )}
                    {r.name.my ? (
                      <span className="secondary" lang="my">
                        {r.name.my}
                      </span>
                    ) : null}
                  </td>
                  {r.cells.map((cell, i) => (
                    <td key={headings[i]}>{cell}</td>
                  ))}
                  <td>{r.editedAt ? formatDateTime(r.editedAt) : common.none}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
    </>
  );
}
