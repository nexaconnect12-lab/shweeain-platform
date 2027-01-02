import Link from 'next/link';
import { Suspense } from 'react';
import type { Dictionary } from '@/i18n/dictionary';
import { feedbackTexts } from '@/i18n/feedback';
import { helpTexts } from '@/i18n/help';
import { privacyTexts } from '@/i18n/privacy';
import { termsTexts } from '@/i18n/terms';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { type Lang, otherLang } from '@/lib/languages';
import { LanguageName } from './LanguageName';
import { LanguageSwitch } from './LanguageSwitch';

export function SiteHeader({ lang, d }: { lang: Lang; d: Dictionary }) {
  const other = otherLang(lang);
  return (
    <header className="site-header">
      <div className="container header-row">
        <Link href={`/${lang}`} className="brand">
          <svg viewBox="18 18 72 72" width="36" height="36" aria-hidden="true">
            <rect x="18" y="18" width="72" height="72" rx="16" fill="#0f5e63" />
            <path
              fill="#f2c14e"
              fillRule="evenodd"
              d="M54,30 L79,52 L75,56.5 L72,53.9 V76 H36 V53.9 L33,56.5 L29,52 Z M48,76 V65 A6,6 0 0 1 60,65 V76 Z"
            />
          </svg>
          {d.appTitle}
        </Link>
        <nav aria-label={d.appTitle} className="site-nav">
          <Link href={`/${lang}/search`}>{d.navSearch}</Link>
          <Link href={`/${lang}/mrt`}>{d.navMrt}</Link>
          <Suspense
            fallback={
              <Link href={`/${other}`} hrefLang={other} lang={other} aria-label={d.navLanguageOther} className="lang-switch">
                <LanguageName lang={other} label={d.navLanguageOther} />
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
              · <Link href={`/${lang}/help`}>{helpTexts(lang).title}</Link> · <Link href={`/${lang}/feedback`}>{feedbackTexts(lang).title}</Link> · <Link href={`/${lang}/privacy`}>{privacyTexts(lang).title}</Link> · <Link href={`/${lang}/terms`}>{termsTexts(lang).title}</Link>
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
