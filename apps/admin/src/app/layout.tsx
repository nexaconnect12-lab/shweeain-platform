import type { Metadata } from 'next';
import { headers } from 'next/headers';
import type { ReactNode } from 'react';
import { app } from '@/lib/strings';
import './globals.css';

// Every page is rendered per request: the CSP nonce is per request and every page shows live, per-user data.
export const dynamic = 'force-dynamic';

export const metadata: Metadata = {
  title: { default: app.title, template: `%s · ${app.title}` },
  description: app.description,
  robots: { index: false, follow: false, nocache: true, googleBot: { index: false, follow: false } },
  referrer: 'no-referrer',
  formatDetection: { telephone: false, email: false, address: false },
};

export default async function RootLayout({ children }: { children: ReactNode }) {
  // Reading the request makes the nonce available to Next.js for its scripts.
  await headers();
  return (
    <html lang="en">
      <body>{children}</body>
    </html>
  );
}
