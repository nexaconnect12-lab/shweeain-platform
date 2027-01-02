import type { Metadata } from 'next';
import type { SiteConfig } from './config';
import type { Lang } from './languages';
import { dictionary } from '@/i18n/dictionary';

/**
 * Canonical and hreflang links for a page that exists in both languages. `path` is the part after the language,
 * starting with `/` (or empty for the home page). x-default points at `/` for the home page (which picks the
 * language) and at the Myanmar page otherwise (Myanmar first).
 */
export function alternates(lang: Lang, path: string): NonNullable<Metadata['alternates']> {
  return {
    canonical: `/${lang}${path}`,
    languages: { my: `/my${path}`, en: `/en${path}`, 'x-default': path === '' ? '/' : `/my${path}` },
  };
}

/** What social media show for a shared page (Open Graph); `picture` is the file under /previews, otherwise the site's own. */
export function social(lang: Lang, page: { title: string; description: string; path: string; picture?: string }): Pick<Metadata, 'openGraph' | 'twitter'> {
  const image = { url: `/previews/${lang}/${page.picture ?? 'site.jpg'}`, width: 1200, height: 630, type: 'image/jpeg', alt: page.title };
  return {
    openGraph: {
      title: page.title,
      description: page.description,
      url: `/${lang}${page.path}`,
      type: 'website',
      siteName: dictionary(lang).appTitle,
      locale: lang === 'my' ? 'my_MM' : 'en_SG',
      images: [image],
    },
    twitter: { card: 'summary_large_image', images: [image] },
  };
}

/**
 * Robots rules: nothing is indexed until the site is configured as indexable (D-02); search result pages are never
 * indexed but their links are followed; listing and MRT pages are indexed when the site is.
 */
export function robots(config: SiteConfig, kind: 'page' | 'search' | 'hidden'): Metadata['robots'] {
  if (!config.indexable || kind === 'hidden') {
    return { index: false, follow: false };
  }

  return kind === 'search' ? { index: false, follow: true } : { index: true, follow: true };
}
