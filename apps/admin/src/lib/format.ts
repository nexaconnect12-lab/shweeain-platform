import { common } from '@/lib/strings';

const dateTime = new Intl.DateTimeFormat('en-SG', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Singapore' });
const dateOnly = new Intl.DateTimeFormat('en-SG', { dateStyle: 'medium', timeZone: 'Asia/Singapore' });

/** A date and time in Singapore time, or "Unknown date". */
export function formatDateTime(value: string | null | undefined): string {
  if (!value) {
    return common.dateUnknown;
  }

  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? common.dateUnknown : `${dateTime.format(date)} SGT`;
}

export function formatDate(value: string | null | undefined): string {
  if (!value) {
    return common.dateUnknown;
  }

  const date = new Date(value.length === 10 ? `${value}T00:00:00+08:00` : value);
  return Number.isNaN(date.getTime()) ? common.dateUnknown : dateOnly.format(date);
}

/** A count from the dashboard: pending counts stop at the API's limit, shown as "200+". */
export function cappedCount(count: number, limit: number): string {
  return count >= limit ? `${limit}+` : String(count);
}

/** A money amount with its currency; never shows an unknown amount as zero. */
export function money(amount: number | null | undefined, currency: string): string {
  if (amount === null || amount === undefined) {
    return common.unknown;
  }

  return `${currency} ${amount.toLocaleString('en-SG', { minimumFractionDigits: 0, maximumFractionDigits: 2 })}`;
}

export function orUnknown(value: string | number | null | undefined): string {
  return value === null || value === undefined || value === '' ? common.unknown : String(value);
}

/** `2026-11` → "November 2026". */
export function formatMonth(month: string): string {
  return new Date(`${month}-01T00:00:00Z`).toLocaleDateString('en-SG', { month: 'long', year: 'numeric', timeZone: 'UTC' });
}

/** The start of a Room Wanted ad's text, which has no title; its ID when it has no text. */
export function wantedSummary(ad: { id: string; description: { en: string | null; my: string | null } }): { title: string; lang: 'en' | 'my' } {
  const text = ad.description.en ?? ad.description.my;
  return { title: text ? (text.length > 80 ? `${text.slice(0, 80)}…` : text) : ad.id, lang: ad.description.en || !text ? 'en' : 'my' };
}
