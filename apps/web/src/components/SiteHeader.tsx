import Link from 'next/link';
import { Suspense } from 'react';
import type { Dictionary } from '@/i18n/dictionary';
import { helpTexts } from '@/i18n/help';
import { privacyTexts } from '@/i18n/privacy';
import { termsTexts } from '@/i18n/terms';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { type Lang, otherLang } from '@/lib/languages';
import { LanguageSwitch } from './LanguageSwitch';

export function SiteHeader({ lang, d }: { lang: Lang; d: Dictionary }) {
  const other = otherLang(lang);
  return (
    <header className="site-header">
      <div className="container header-row">
        <Link href={`/${lang}`} className="brand">
          {d.appTitle}
        </Link>
        <nav aria-label={d.appTitle} className="site-nav">
          <Link href={`/${lang}/search`}>{d.navSearch}</Link>
          <Link href={`/${lang}/mrt`}>{d.navMrt}</Link>
          <Suspense
            fallback={
              <Link href={`/${other}`} hrefLang={other} lang={other} className="lang-switch">
                {d.navLanguageOther}
              </Link>
            }
          >
            <LanguageSwitch lang={lang} hrefLang={other} label={d.navLanguageOther} />
          </Suspense>
        </nav>
      </div>
    </header>
  );
}

export function SiteFooter({ lang, d }: { lang: Lang; d: Dictionary }) {
  return (
    <footer className="site-footer">
      <div className="container">
        <p>{d.footerAbout}</p>
        <p>{d.footerApp}</p>
        <p>
          <Link href={`/${lang}/mrt`}>{d.navMrt}</Link> · <Link href={`/${lang}/search`}>{d.navSearch}</Link> ·{' '}
          <Link href={`/${lang}/account-deletion`}>{d.footerDeletion}</Link>
          {hasPrivacyNotice(readConfig()) && (
            <>
              {' '}
              · <Link href={`/${lang}/help`}>{helpTexts(lang).title}</Link> · <Link href={`/${lang}/privacy`}>{privacyTexts(lang).title}</Link> · <Link href={`/${lang}/terms`}>{termsTexts(lang).title}</Link>
            </>
          )}
        </p>
        <p>
          {d.footerData} <a href="https://data.gov.sg/open-data-licence">{d.footerLicence}</a>
        </p>
      </div>
    </footer>
  );
}
