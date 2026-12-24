'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { dictionary } from '@/i18n/dictionary';
import { DEFAULT_LANG, isLang } from '@/lib/languages';

/** Not-found text in the page's language (not-found files get no params, so this reads them in the browser tree). */
export function NotFoundView({ listing = false }: { listing?: boolean }) {
  const params = useParams<{ lang?: string }>();
  const lang = isLang(params?.lang) ? params.lang : DEFAULT_LANG;
  const d = dictionary(lang);
  return (
    <div className="container narrow">
      <h1>{listing ? d.detailNotFoundTitle : d.notFoundTitle}</h1>
      <p>{listing ? d.listingMissingMessage : d.notFoundMessage}</p>
      <p>
        <Link href={listing ? `/${lang}/search` : `/${lang}`}>{listing ? d.searchAgain : d.goHome}</Link>
      </p>
    </div>
  );
}
