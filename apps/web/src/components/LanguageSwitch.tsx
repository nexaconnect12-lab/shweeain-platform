'use client';

import Link from 'next/link';
import { usePathname, useSearchParams } from 'next/navigation';
import { LanguageName } from './LanguageName';

/** The same page in the other language, keeping the search filters (but not a results cursor). */
export function LanguageSwitch({ lang, label, hrefLang }: { lang: 'my' | 'en'; label: string; hrefLang: 'my' | 'en' }) {
  const pathname = usePathname() ?? `/${lang}`;
  const params = useSearchParams();
  const rest = pathname.replace(/^\/(my|en)(?=\/|$)/, '');
  const query = new URLSearchParams(params?.toString() ?? '');
  query.delete('cursor');
  const text = query.toString();
  return (
    <Link href={`/${hrefLang}${rest}${text ? `?${text}` : ''}`} hrefLang={hrefLang} lang={hrefLang} aria-label={label} className="lang-switch">
      <LanguageName lang={hrefLang} label={label} />
    </Link>
  );
}
