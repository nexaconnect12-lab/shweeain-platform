import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { format } from '@/i18n/dictionary';
import { privacyTexts } from '@/i18n/privacy';
import { TERMS_VALID_FROM, termsTexts } from '@/i18n/terms';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { date } from '@/lib/format';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';

type Props = { params: Promise<{ lang: string }> };

const PATH = '/terms';

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const t = termsTexts(lang);
  return {
    title: t.title,
    description: t.meta,
    alternates: alternates(lang, PATH),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: t.title, description: t.meta, path: PATH }),
  };
}

/** The terms of use members accept in the app (ADR-0031). Like the privacy notice, they must name who runs the site. */
export default async function Terms({ params }: Props) {
  const { lang } = await params;
  const config = readConfig();
  if (!isLang(lang) || !hasPrivacyNotice(config)) notFound();
  const t = termsTexts(lang);
  return (
    <div className="container">
      <h1>{t.title}</h1>
      <p className="muted">{format(t.valid, { date: date(TERMS_VALID_FROM, lang) })}</p>
      <p>
        {format(t.who, { name: config.operatorName ?? '' })} <a href={`mailto:${config.privacyContact}`}>{config.privacyContact}</a>
      </p>
      <p>{t.accept}</p>
      <h2>{t.aboutTitle}</h2>
      <Points items={[t.about1, t.about2, t.about3]} />
      <h2>{t.accountTitle}</h2>
      <Points items={[t.account1, t.account2, t.account3]} />
      <h2>{t.postTitle}</h2>
      <Points items={[t.post1, t.post2, t.post3, t.post4]} />
      <h2>{t.bannedTitle}</h2>
      <p>{t.bannedIntro}</p>
      <Points items={[t.banned1, t.banned2, t.banned3, t.banned4, t.banned5, t.banned6, t.banned7, t.banned8, t.banned9, t.banned10]} />
      <h2>{t.actionTitle}</h2>
      <Points items={[t.action1, t.action2, t.action3, t.action4]} />
      <h2>{t.safeTitle}</h2>
      <p>{t.safe}</p>
      <h2>{t.liabilityTitle}</h2>
      <Points items={[t.liability1, t.liability2]} />
      <h2>{t.endTitle}</h2>
      <p>{t.end}</p>
      <h2>{t.privacyTitle}</h2>
      <p>
        {t.privacy} <Link href={`/${lang}/privacy`}>{privacyTexts(lang).title}</Link>
      </p>
      <h2>{t.changesTitle}</h2>
      <p>{t.changes}</p>
      <h2>{t.lawTitle}</h2>
      <p>{t.law}</p>
    </div>
  );
}

function Points({ items }: { items: string[] }) {
  return (
    <ul>
      {items.map((text) => (
        <li key={text}>{text}</li>
      ))}
    </ul>
  );
}
