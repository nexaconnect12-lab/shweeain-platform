import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { format } from '@/i18n/dictionary';
import { PRIVACY_VALID_FROM, privacyTexts } from '@/i18n/privacy';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { date } from '@/lib/format';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';

type Props = { params: Promise<{ lang: string }> };

const PATH = '/privacy';

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const t = privacyTexts(lang);
  return {
    title: t.title,
    description: t.meta,
    alternates: alternates(lang, PATH),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: t.title, description: t.meta, path: PATH }),
  };
}

/** The privacy notice, linked from the footer, the sign-in pages, the app and Google Play. Without a name it does not exist. */
export default async function Privacy({ params }: Props) {
  const { lang } = await params;
  const config = readConfig();
  if (!isLang(lang) || !hasPrivacyNotice(config)) notFound();
  const t = privacyTexts(lang);
  const mail = <a href={`mailto:${config.privacyContact}`}>{config.privacyContact}</a>;
  const collected = [
    [t.accountName, t.accountText],
    [t.adsName, t.adsText],
    [t.advertiserName, t.advertiserText],
    [t.contactName, t.contactText],
    [t.requestsName, t.requestsText],
    [t.messagesName, t.messagesText],
    [t.savedName, t.savedText],
    [t.pushName, t.pushText],
    [t.postalName, t.postalText],
    [t.acceptedName, t.acceptedText],
    [t.reportsName, t.reportsText],
    [t.feedbackName, t.feedbackText],
    [t.errorsName, t.errorsText],
    [t.internetName, t.internetText],
  ];
  const kept = [
    [t.keepAccountName, format(t.keepAccount, { days: config.deletionGraceDays, max: config.deletionMaxDays })],
    [t.keepUnconfirmedName, t.keepUnconfirmed],
    [t.keepDraftsName, t.keepDrafts],
    [t.keepAdsName, t.keepAds],
    [t.keepMessagesName, t.keepMessages],
    [t.keepNoticesName, t.keepNotices],
    [t.keepReportsName, t.keepReports],
    [t.keepFeedbackName, t.keepFeedback],
    [t.keepErrorsName, t.keepErrors],
    [t.keepSuspendedName, t.keepSuspended],
    [t.keepLogName, t.keepLog],
    [t.keepBackupsName, t.keepBackups],
  ];
  return (
    <div className="container">
      <h1>{t.title}</h1>
      <p className="muted">{format(t.valid, { date: date(PRIVACY_VALID_FROM, lang) })}</p>
      <p>
        {format(t.who, { name: config.operatorName ?? '' })} {mail}
      </p>
      <h2>{t.collectTitle}</h2>
      <Pairs items={collected} />
      <p>{t.notCollected}</p>
      <h2>{t.receiveTitle}</h2>
      <ul>
        <li>{t.receivePublic}</li>
        <li>{t.receiveCompanies}</li>
        <li>{t.receiveGoogle}</li>
        <li>{t.receiveApple}</li>
        <li>{t.receiveWhatsApp}</li>
        <li>{t.receiveMaps}</li>
        <li>{t.receiveAuthorities}</li>
      </ul>
      <h2>{t.keepTitle}</h2>
      <Pairs items={kept} />
      <h2>{t.rightsTitle}</h2>
      <p>
        {t.rightsApp} <Link href={`/${lang}/account-deletion`}>{t.rightsDelete}</Link>
      </p>
      <p>
        {t.rightsWrite} <a href="https://www.pdpc.gov.sg">pdpc.gov.sg</a>
      </p>
      <h2>{t.ageTitle}</h2>
      <p>{t.age}</p>
      <h2>{t.changesTitle}</h2>
      <p>{t.changes}</p>
    </div>
  );
}

function Pairs({ items }: { items: string[][] }) {
  return (
    <dl className="notice-list">
      {items.map(([name, text]) => (
        <div key={name}>
          <dt>{name}</dt>
          <dd>{text}</dd>
        </div>
      ))}
    </dl>
  );
}
