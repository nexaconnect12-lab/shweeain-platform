import type { Metadata } from 'next';
import Link from 'next/link';
import { dictionaries } from '@/i18n/dictionary';
import './globals.css';

export const metadata: Metadata = { title: 'ShweEain', robots: { index: false, follow: false } };

/** For addresses outside /my and /en: both languages, Myanmar first. */
export default function GlobalNotFound() {
  return (
    <html lang="my">
      <body>
        <main id="main" className="container narrow">
          <h1>{dictionaries.my.notFoundTitle}</h1>
          <p>
            <Link href="/my">{dictionaries.my.goHome}</Link>
          </p>
          <h2 lang="en">{dictionaries.en.notFoundTitle}</h2>
          <p lang="en">
            <Link href="/en">{dictionaries.en.goHome}</Link>
          </p>
        </main>
      </body>
    </html>
  );
}
