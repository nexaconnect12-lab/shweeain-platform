import type { Metadata } from 'next';
import { AppLink as Link } from '@/components/AppLink';
import { ErrorNotice, Field, IdLink, NoPermission, PageHeader, StateLabel, TableScroll } from '@/components/ui';
import type { FoundListings, FoundWanted } from '@/lib/api/types';
import { formatDateTime, wantedSummary } from '@/lib/format';
import { UUID } from '@/lib/server/actions';
import { adminGet, can } from '@/lib/server/session';
import { AD_STATES, adsText, common, label, moderationText } from '@/lib/strings';

export const metadata: Metadata = { title: adsText.title };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };
type Kind = keyof typeof AD_STATES;
type Row = { id: string; title: string; lang: 'en' | 'my'; state: string; accountId: string; publishedAt: string | null; expiresAt: string | null };

/** The API's limit for the search text (AdSearchQuery.MaxLength). */
const MAX_SEARCH = 200;
const one = (value: string | string[] | undefined) => (typeof value === 'string' ? value.trim() : '');

async function find(kind: Kind, query: string): Promise<{ rows: Row[]; nextCursor: string | null }> {
  const path = `/admin/v1/${kind}${query ? `?${query}` : ''}`;
  if (kind === 'wanted') {
    const page = await adminGet<FoundWanted>(path);
    return {
      nextCursor: page.nextCursor,
      rows: page.items.map(({ ownerId, request: r }) => ({ id: r.ad.id, ...wantedSummary(r.ad), state: r.state, accountId: ownerId, publishedAt: r.publishedAt, expiresAt: r.expiresAt })),
    };
  }

  const page = await adminGet<FoundListings>(path);
  return {
    nextCursor: page.nextCursor,
    rows: page.items.map((l) => ({
      id: l.listingId,
      title: l.title.en ?? l.title.my ?? l.listingId,
      lang: !l.title.en && l.title.my ? 'my' : 'en',
      state: l.state,
      accountId: l.advertiserId,
      publishedAt: l.publishedAt,
      expiresAt: l.expiresAt,
    })),
  };
}

/** Every ad of the members with search: how staff get from an ad they saw to the page where it can be removed. */
export default async function FindAdsPage({ searchParams }: Props) {
  const query = await searchParams;
  const kind: Kind = one(query.kind) === 'wanted' ? 'wanted' : 'listings';
  if (!(await can(kind === 'wanted' ? 'wanted.moderate' : 'listing.moderate'))) {
    return <NoPermission />;
  }

  const states: readonly string[] = AD_STATES[kind];
  const state = states.includes(one(query.state)) ? one(query.state) : '';
  const q = one(query.q).slice(0, MAX_SEARCH);
  const cursor = UUID.test(one(query.cursor)) ? one(query.cursor) : '';
  const filters = new URLSearchParams();
  if (state) {
    filters.set('state', state);
  }

  if (q) {
    filters.set('q', q);
  }

  const params = new URLSearchParams(filters);
  if (cursor) {
    params.set('cursor', cursor);
  }

  let page: Awaited<ReturnType<typeof find>> | null = null;
  let failure: unknown = null;
  try {
    page = await find(kind, params.toString());
  } catch (error) {
    failure = error;
  }

  const pageLink = (after?: string) => `/ads?${new URLSearchParams([['kind', kind], ...filters, ...(after ? [['cursor', after]] : [])]).toString()}`;
  // The two kinds have different states, so the state list offers both; one that does not fit the kind is ignored.
  const allStates = [...new Set<string>([...AD_STATES.listings, ...AD_STATES.wanted])];
  return (
    <>
      <PageHeader title={adsText.title}>
        <p className="hint">{adsText.intro}</p>
      </PageHeader>
      <form method="get" action="/ads" className="filters" aria-label={common.filters}>
        <Field id="kind" label={adsText.kind}>
          <select id="kind" name="kind" defaultValue={kind}>
            <option value="listings">{adsText.kinds.listings}</option>
            <option value="wanted">{adsText.kinds.wanted}</option>
          </select>
        </Field>
        <Field id="state" label={common.state}>
          <select id="state" name="state" defaultValue={state}>
            <option value="">{adsText.published}</option>
            {allStates.map((s) => (
              <option key={s} value={s}>
                {label('state', s)}
              </option>
            ))}
          </select>
        </Field>
        <Field id="q" label={adsText.search} hint={adsText.searchHint}>
          <input id="q" name="q" type="text" defaultValue={q} maxLength={MAX_SEARCH} autoComplete="off" spellCheck={false} size={40} aria-describedby="q-hint" />
        </Field>
        <button type="submit">{adsText.submit}</button>
        {state || q ? <Link href={`/ads?kind=${kind}`}>{common.clear}</Link> : null}
      </form>
      {failure ? <ErrorNotice error={failure} /> : null}
      {page && page.rows.length === 0 ? <p>{adsText.empty}</p> : null}
      {page && page.rows.length > 0 ? (
        <TableScroll label={adsText.kinds[kind]}>
          <table>
            <caption className="visually-hidden">{adsText.kinds[kind]}</caption>
            <thead>
              <tr>
                <th scope="col">{adsText.ad}</th>
                <th scope="col">{common.state}</th>
                <th scope="col">{moderationText.published}</th>
                <th scope="col">{moderationText.expires}</th>
                <th scope="col">{adsText.account}</th>
              </tr>
            </thead>
            <tbody>
              {page.rows.map((row) => (
                <tr key={row.id}>
                  <td>
                    <Link href={`/${kind}/${row.id}`}>
                      <span lang={row.lang}>{row.title}</span>
                    </Link>
                  </td>
                  <td>
                    <StateLabel state={row.state} />
                  </td>
                  <td>{row.publishedAt ? formatDateTime(row.publishedAt) : common.none}</td>
                  <td>{row.expiresAt ? formatDateTime(row.expiresAt) : common.none}</td>
                  <td>
                    <IdLink href={`/users/${row.accountId}`} id={row.accountId} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableScroll>
      ) : null}
      <nav aria-label={common.pages} className="pager">
        {cursor ? <Link href={pageLink()}>{common.first}</Link> : null}
        {page?.nextCursor ? <Link href={pageLink(page.nextCursor)}>{common.next}</Link> : null}
      </nav>
    </>
  );
}
