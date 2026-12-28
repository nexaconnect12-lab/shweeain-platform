import Link from 'next/link';
import type { Dictionary } from '@/i18n/dictionary';
import type { ApiFailure } from '@/lib/api';
import type { Lang } from '@/lib/languages';
import type { SearchItem } from '@/lib/types';
import { ListingCard } from './ListingCard';

export function failureMessage(d: Dictionary, error: ApiFailure): string {
  switch (error) {
    case 'rate_limited':
      return d.errorRateLimitedMessage;
    case 'invalid':
      return d.errorInvalidMessage;
    case 'stale_cursor':
      return d.resultsChanged;
    case 'not_configured':
      return d.errorNotConfigured;
    default:
      return d.errorServerMessage;
  }
}

export function ResultList({ items, lang, d, near }: { items: SearchItem[]; lang: Lang; d: Dictionary; near?: string | null }) {
  return (
    <>
      {/* The cards are headings of level 3; without this one, screen readers would meet a gap after the page title. */}
      <h2 className="visually-hidden">{d.searchHeading}</h2>
      <ol className="results">
        {items.map((item) => (
          <li key={item.listingId}>
            <ListingCard item={item} lang={lang} d={d} near={near} />
          </li>
        ))}
      </ol>
    </>
  );
}

export function Notice({ title, message, action }: { title: string; message: string; action?: { href: string; label: string } }) {
  return (
    <div className="notice" role="status">
      <h2>{title}</h2>
      <p>{message}</p>
      {action && (
        <p>
          <Link href={action.href}>{action.label}</Link>
        </p>
      )}
    </div>
  );
}
