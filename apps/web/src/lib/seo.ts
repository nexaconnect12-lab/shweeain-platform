import type { Metadata } from 'next';
import type { SiteConfig } from './config';
import type { Lang } from './languages';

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
