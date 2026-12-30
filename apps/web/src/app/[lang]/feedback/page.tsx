import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { FeedbackForm } from '@/components/FeedbackForm';
import { feedbackTexts } from '@/i18n/feedback';
import { helpTexts } from '@/i18n/help';
import { privacyTexts } from '@/i18n/privacy';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import { feedbackError } from '@/lib/feedback';
import { isLang } from '@/lib/languages';
import { alternates, robots, social } from '@/lib/seo';

type Props = { params: Promise<{ lang: string }>; searchParams: Promise<Record<string, string | string[] | undefined>> };

const PATH = '/feedback';

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) return {};
  const t = feedbackTexts(lang);
  return {
    title: t.title,
    description: t.meta,
    alternates: alternates(lang, PATH),
    robots: robots(readConfig(), 'page'),
    ...social(lang, { title: t.title, description: t.meta, path: PATH }),
  };
}

/** Feedback without an account. Only with a privacy notice, which says what happens to it. */
export default async function Feedback({ params, searchParams }: Props) {
  const { lang } = await params;
  if (!isLang(lang) || !hasPrivacyNotice(readConfig())) notFound();
  const { sent, error } = await searchParams;
  const t = feedbackTexts(lang);
  return (
    <div className="container">
      <h1>{t.title}</h1>
      <FeedbackForm key={sent ? 'sent' : 'form'} lang={lang} t={t} sent={sent !== undefined} error={typeof error === 'string' ? t[feedbackError(error)] : null}>
        <p>{t.intro}</p>
        <p>
          {t.help} <Link href={`/${lang}/help`}>{helpTexts(lang).title}</Link>
        </p>
      </FeedbackForm>
      <p className="muted">
        {t.privacy} <Link href={`/${lang}/privacy`}>{privacyTexts(lang).title}</Link>
      </p>
    </div>
  );
}
