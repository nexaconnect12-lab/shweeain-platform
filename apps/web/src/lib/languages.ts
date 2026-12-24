export const LANGUAGES = ['my', 'en'] as const;
export type Lang = (typeof LANGUAGES)[number];

/** Myanmar first (agreement §4): used when the browser asks for neither language. */
export const DEFAULT_LANG: Lang = 'my';

export function isLang(value: unknown): value is Lang {
  return value === 'my' || value === 'en';
}

export function otherLang(lang: Lang): Lang {
  return lang === 'my' ? 'en' : 'my';
}

/**
 * Picks my or en from an Accept-Language header: the highest-weighted tag whose primary subtag is one of them,
 * the earlier one on a tie. Anything else, or no header, gives Myanmar.
 */
export function pickLanguage(header: string | null | undefined): Lang {
  if (!header) {
    return DEFAULT_LANG;
  }

  let best: { lang: Lang; q: number } | null = null;
  for (const part of header.split(',').slice(0, 20)) {
    const [tag = '', ...params] = part.trim().split(';');
    const primary = tag.trim().toLowerCase().split('-')[0];
    if (!isLang(primary)) {
      continue;
    }

    let q = 1;
    for (const param of params) {
      const m = /^\s*q\s*=\s*([01](?:\.\d{0,3})?)\s*$/i.exec(param);
      if (m) {
        q = Number(m[1]);
      }
    }

    if (q > 0 && (best === null || q > best.q)) {
      best = { lang: primary, q };
    }
  }

  return best?.lang ?? DEFAULT_LANG;
}
