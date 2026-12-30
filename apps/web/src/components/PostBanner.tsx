import Link from 'next/link';
import type { Dictionary } from '@/i18n/dictionary';
import { hasPrivacyNotice, readConfig } from '@/lib/config';
import type { Lang } from '@/lib/languages';

/**
 * Our own banner: rooms are posted in the app, and the help page says how. Counts nothing. Absent where there is no help
 * page. Once the app is public in Google Play, the button should lead there.
 */
export function PostBanner({ lang, d }: { lang: Lang; d: Dictionary }) {
  if (!hasPrivacyNotice(readConfig())) {
    return null;
  }

  return (
    <div className="post-banner">
      <svg viewBox="0 0 96 80" width="96" height="80" aria-hidden="true">
        <ellipse cx="48" cy="74" rx="46" ry="5" fill="#0f5e63" opacity="0.25" />
        <path d="M20 36h56v38H20z" fill="#ffffff" />
        <path d="M48 6 88 38l-5 6-35-28-35 28-5-6z" fill="#f2c14e" />
        <path d="M66 10h8v14l-8-6.4z" fill="#f2c14e" />
        <path d="M41 74V56a7 7 0 0 1 14 0v18z" fill="#0f5e63" />
        <circle cx="51.5" cy="63" r="1.4" fill="#f2c14e" />
        <path d="M26 46h10v10H26zM60 46h10v10H60z" fill="#89c4c3" />
      </svg>
      <p>{d.bannerPost}</p>
      <Link href={`/${lang}/help#post`} className="button">
        {d.bannerPostHow}
      </Link>
    </div>
  );
}
