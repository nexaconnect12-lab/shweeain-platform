import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { dictionary, format } from '@/i18n/dictionary';
import { readConfig } from '@/lib/config';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';

type Props = { params: Promise<{ lang: string }> };

const PATH = '/account-deletion';

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const d = dictionary(lang);
  return {
    title: d.deletionTitle,
    description: d.deletionMeta,
    alternates: alternates(lang, PATH),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: d.deletionTitle, description: d.deletionMeta, path: PATH }),
  };
}

/** How to delete an account: the web address Google Play asks for (FR-ACC-05, ADR-0020). The site has no sign-in. */
export default async function AccountDeletion({ params }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) notFound();
  const d = dictionary(lang);
  const config = readConfig();
  return (
    <div className="container">
      <h1>{d.deletionTitle}</h1>
      <h2>{d.deletionStepsTitle}</h2>
      <ol>
        <li>{d.deletionStep1}</li>
        <li>{d.deletionStep2}</li>
        <li>{d.deletionStep3}</li>
      </ol>
      <p>{d.deletionExport}</p>
      <h2>{d.deletionTimeTitle}</h2>
      <p>{format(d.deletionTime, { days: config.deletionGraceDays })}</p>
      <p>{format(d.deletionDelay, { days: config.deletionMaxDays })}</p>
      <h2>{d.deletionErasedTitle}</h2>
      <p>{d.deletionErased}</p>
      <h2>{d.deletionKeptTitle}</h2>
      <ul>
        <li>{d.deletionKeptReports}</li>
        <li>{d.deletionKeptRecord}</li>
        <li>{d.deletionKeptCode}</li>
      </ul>
      <h2>{d.deletionContactTitle}</h2>
      {config.privacyContact ? (
        <p>
          {d.deletionContact} <a href={`mailto:${config.privacyContact}`}>{config.privacyContact}</a>
        </p>
      ) : (
        <p>{d.deletionContactSoon}</p>
      )}
    </div>
  );
}
