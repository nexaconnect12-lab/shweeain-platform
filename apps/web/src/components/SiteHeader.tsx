import Link from 'next/link';
import { Suspense } from 'react';
import type { Dictionary } from '@/i18n/dictionary';
import { feedbackTexts } from '@/i18n/feedback';
import { helpTexts } from '@/i18n/help';
import { privacyTexts } from '@/i18n/privacy';
import { termsTexts } from '@/i18n/terms';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { type Lang, otherLang } from '@/lib/languages';
import { LOGO_BACK_HOME, LOGO_CREAM, LOGO_FRONT_HOME, LOGO_GOLD } from '@/lib/logo';
import { LanguageName } from './LanguageName';
import { LanguageSwitch } from './LanguageSwitch';

export function SiteHeader({ lang, d }: { lang: Lang; d: Dictionary }) {
  const other = otherLang(lang);
  return (
    <header className="site-header">
      <div className="container header-row">
        <Link href={`/${lang}`} className="brand">
          <svg viewBox="0 0 1024 1024" width="36" height="36" aria-hidden="true">
            <defs>
              <linearGradient id="logo-green" x1="0" y1="0" x2="0" y2="1">
                <stop offset="0" stopColor="#14757B" />
                <stop offset="1" stopColor="#0A4549" />
              </linearGradient>
            </defs>
            <rect width="1024" height="1024" rx="228" fill="url(#logo-green)" />
            <path fill={LOGO_GOLD} fillRule="evenodd" d={LOGO_BACK_HOME} />
            <path fill={LOGO_CREAM} fillRule="evenodd" d={LOGO_FRONT_HOME} />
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
