import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import type { ReactNode } from 'react';
import { dictionary, format } from '@/i18n/dictionary';
import { helpTexts } from '@/i18n/help';
import { privacyTexts } from '@/i18n/privacy';
import { termsTexts } from '@/i18n/terms';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';

type Props = { params: Promise<{ lang: string }> };

const PATH = '/help';

const LINKS = {
  agents: 'https://www.cea.gov.sg/consumers/rental-scams/',
  hdb: 'https://www.cea.gov.sg/consumers/transacting-on-your-own/renting-an-hdb-flat-or-bedroom',
  police: 'https://www.police.gov.sg/advisories/scams',
  scamShield: 'https://www.scamshield.gov.sg/',
};

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const t = helpTexts(lang);
  return {
    title: t.title,
    description: t.meta,
    alternates: alternates(lang, PATH),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: t.title, description: t.meta, path: PATH }),
  };
}

/** Help, safety and contact. Like the privacy notice, it must name who runs the site and where to write. */
export default async function Help({ params }: Props) {
  const { lang } = await params;
  const config = readConfig();
  if (!isLang(lang) || !hasPrivacyNotice(config)) notFound();
  const t = helpTexts(lang);
  const sections: { id: string; title: string; items: ReactNode[] }[] = [
    { id: 'find', title: t.findTitle, items: [t.find1, t.find2, t.find3, t.find4] },
    { id: 'post', title: t.postTitle, items: [t.post1, t.post2, t.post3, t.post4, t.post5] },
    {
      id: 'safety',
      title: t.safeTitle,
      items: [
        t.safe1,
        t.safe2,
        t.safe3,
        t.safe4,
        <WithLink key="agents" text={t.safe5} href={LINKS.agents} label={t.safe5Link} />,
        t.safe6,
        t.safe7,
        <WithLink key="hdb" text={t.safe8} href={LINKS.hdb} label={t.safe8Link} />,
      ],
    },
    {
      id: 'scammed',
      title: t.moneyTitle,
      items: [
        t.money1,
        <span key="scamshield">
          {t.money2} <a href="tel:1799">1799</a>. <a href={LINKS.scamShield}>{t.money2Link}</a>
        </span>,
        <WithLink key="police" text={t.money3} href={LINKS.police} label={t.money3Link} />,
        t.money4,
      ],
    },
    { id: 'report', title: t.reportTitle, items: [t.report1, t.report2, t.report3, t.report4] },
    {
      id: 'account',
      title: t.accountTitle,
      items: [
        t.account1,
        <span key="deletion">
          {t.account2} <Link href={`/${lang}/account-deletion`}>{dictionary(lang).footerDeletion}</Link>
        </span>,
      ],
    },
  ];

  return (
    <div className="container">
      <h1>{t.title}</h1>
      <p>{t.intro}</p>
      <nav aria-label={t.title}>
        <ul className="plain-links">
          {[...sections, { id: 'contact', title: t.contactTitle }].map((s) => (
            <li key={s.id}>
              <a href={`#${s.id}`}>{s.title}</a>
            </li>
          ))}
        </ul>
      </nav>
      {sections.map((s) => (
        <section key={s.id} aria-labelledby={s.id}>
          <h2 id={s.id}>{s.title}</h2>
          <ul>
            {s.items.map((item, i) => (
              <li key={i}>{item}</li>
            ))}
          </ul>
        </section>
      ))}
      <section aria-labelledby="contact" className="notice">
        <h2 id="contact">{t.contactTitle}</h2>
        <p>
          {t.contact} <a href={`mailto:${config.privacyContact}`}>{config.privacyContact}</a>
        </p>
        <p>{t.contactHint}</p>
        <p>
          {format(t.contactWho, { name: config.operatorName ?? '' })} <Link href={`/${lang}/privacy`}>{privacyTexts(lang).title}</Link> ·{' '}
          <Link href={`/${lang}/terms`}>{termsTexts(lang).title}</Link>
        </p>
      </section>
    </div>
  );
}

function WithLink({ text, href, label }: { text: string; href: string; label: string }) {
  return (
    <>
      {text} <a href={href}>{label}</a>
    </>
  );
}
