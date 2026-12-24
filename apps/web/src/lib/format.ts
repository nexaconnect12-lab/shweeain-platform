import type { Lang } from './languages';

// Digits are Latin in both languages and month names follow the language, like the app (Formatters, D-20).

const SYMBOLS: Record<string, string> = { SGD: 'S$' };

/** `S$900`, or `S$899.50` when the amount has cents. Other currencies use their code. */
export function money(amount: number | string, currency: string): string {
  const n = typeof amount === 'string' ? Number(amount) : amount;
  if (!Number.isFinite(n)) {
    return '';
  }

  const whole = Number.isInteger(n);
  const text = new Intl.NumberFormat('en-SG', { minimumFractionDigits: whole ? 0 : 2, maximumFractionDigits: whole ? 0 : 2 }).format(n);
  return currency in SYMBOLS ? `${SYMBOLS[currency]}${text}` : `${currency} ${text}`;
}

/** `450` or `1,250`. */
export function meters(value: number): string {
  return new Intl.NumberFormat('en').format(value);
}

/** Up to two decimals, no trailing zeros. */
export function decimal(value: number): string {
  return new Intl.NumberFormat('en', { maximumFractionDigits: 2 }).format(value);
}

/** `Jan 15, 2027` in English; the Myanmar month name with Latin digits in Myanmar. Dates are calendar dates (UTC). */
export function date(value: string, lang: Lang): string {
  const d = new Date(value.length === 10 ? `${value}T00:00:00Z` : value);
  if (Number.isNaN(d.getTime())) {
    return value;
  }

  return new Intl.DateTimeFormat(lang === 'my' ? 'my-MM' : 'en-US', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    timeZone: value.length === 10 ? 'UTC' : 'Asia/Singapore',
    numberingSystem: 'latn',
  }).format(d);
}

/** Text in the page language, falling back to the other one. */
export function localized(text: { my: string | null; en: string | null } | null | undefined, lang: Lang): string | null {
  if (!text) {
    return null;
  }

  const value = lang === 'my' ? (text.my ?? text.en) : (text.en ?? text.my);
  return value && value.trim() !== '' ? value : null;
}

/** A colour the API sent, if it is a plain `#RRGGBB` value (used as an SVG fill, never as markup). */
export function safeColour(value: string | null | undefined): string | null {
  return value && /^#[0-9A-Fa-f]{6}$/.test(value) ? value : null;
}
