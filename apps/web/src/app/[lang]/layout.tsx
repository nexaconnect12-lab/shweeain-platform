import type { Metadata } from 'next';
import { headers } from 'next/headers';
import { notFound } from 'next/navigation';
import type { ReactNode } from 'react';
import { SiteFooter, SiteHeader } from '@/components/SiteHeader';
import { dictionary } from '@/i18n/dictionary';
import { readConfig } from '@/lib/config';
import { isLang } from '@/lib/languages';
import { robots, social } from '@/lib/seo';
import '../globals.css';

// Every page is rendered per request: the CSP nonce is per request, and API answers are cached by fetch instead.
export const dynamic = 'force-dynamic';

type Props = { children: ReactNode; params: Promise<{ lang: string }> };

export async function generateMetadata({ params }: Omit<Props, 'children'>): Promise<Metadata> {
  const { lang } = await params;
  if (!isLang(lang)) {
    return {};
  }

  const config = readConfig();
  const d = dictionary(lang);
  return {
    metadataBase: new URL(config.siteUrl),
    title: { default: d.metaHomeTitle, template: `%s · ${d.appTitle}` },
    description: d.metaHomeDescription,
    applicationName: d.appTitle,
    robots: robots(config, 'page'),
    formatDetection: { telephone: false, email: false, address: false },
    ...social(lang, { title: d.metaHomeTitle, description: d.metaHomeDescription, path: '' }),
  };
}

export default async function LangLayout({ children, params }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) {
    notFound();
  }

  // Reading the request makes the nonce available to Next.js for its scripts.
  await headers();
  const d = dictionary(lang);
  return (
    <html lang={lang}>
      <body>
        <a className="skip-link" href="#main">
          {d.skipToContent}
        </a>
        <SiteHeader lang={lang} d={d} />
        <main id="main" tabIndex={-1}>
          {children}
        </main>
        <SiteFooter lang={lang} d={d} />
      </body>
    </html>
  );
}
