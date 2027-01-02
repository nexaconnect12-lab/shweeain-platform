import { describe, expect, it } from 'vitest';
import { dictionary, format } from '@/i18n/dictionary';
import { date, isNow, localized, money, safeColour } from '@/lib/format';
import * as L from '@/lib/labels';

const en = dictionary('en');
const my = dictionary('my');

describe('format', () => {
  it('formats money like the app', () => {
    expect(money(900, 'SGD')).toBe('S$900');
    expect(money('899.50', 'SGD')).toBe('S$899.50');
    expect(money('1200.00', 'SGD')).toBe('S$1,200');
    expect(money(10, 'USD')).toBe('USD 10');
  });

  it('formats dates with Latin digits in both languages', () => {
    expect(date('2027-01-15', 'en')).toMatch(/15/);
    // 15 January starts in Singapore at 16:00 UTC the day before.
    expect(isNow('2027-01-15', new Date('2027-01-14T15:59:00Z'))).toBe(false);
    expect(isNow('2027-01-15', new Date('2027-01-14T16:00:00Z'))).toBe(true);
    expect(date('2027-01-15', 'my')).toMatch(/15/);
    expect(date('2027-01-15', 'my')).toMatch(/2027/);
    expect(date('not a date', 'en')).toBe('not a date');
  });

  it('says how long ago an ad was posted, in its first seven days only', () => {
    const at = '2026-12-29T10:00:00Z';
    const after = (hours: number) => L.withAge(en, 'Listed', at, Date.parse(at) + hours * 3_600_000);
    expect(after(0.9)).toBe('Listed (just now)');
    expect(after(18.5)).toBe('Listed (18h ago)');
    expect(after(24)).toBe('Listed (1d ago)');
    expect(after(7 * 24 - 0.1)).toBe('Listed (6d ago)');
    expect(after(7 * 24)).toBe('Listed');
    expect(after(-1)).toBe('Listed');
    expect(L.withAge(en, 'Listed', 'not a date')).toBe('Listed');
    expect(L.withAge(my, 'x', at, Date.parse(at) + 18 * 3_600_000)).toBe('x (18 နာရီက)');
  });

  it('falls back to the other language, and never shows blank text', () => {
    expect(localized({ my: null, en: 'Room' }, 'my')).toBe('Room');
    expect(localized({ my: 'အခန်း', en: 'Room' }, 'my')).toBe('အခန်း');
    expect(localized({ my: ' ', en: null }, 'en')).toBeNull();
  });

  it('accepts only #RRGGBB colours', () => {
    expect(safeColour('#D42E12')).toBe('#D42E12');
    expect(safeColour('red')).toBeNull();
    expect(safeColour('#fff;background:url(x)')).toBeNull();
  });

  it('fills placeholders and leaves unknown ones', () => {
    expect(format('{a} and {b}', { a: 1 })).toBe('1 and {b}');
  });
});

describe('labels', () => {
  it('returns null (not stated) for unknown values, never a guess', () => {
    expect(L.policy(en, 'unknown')).toBeNull();
    expect(L.yesNo(en, 'unknown')).toBeNull();
    expect(L.roomType(en, 'castle')).toBeNull();
    expect(L.agentFee(en, 'required', null, 'SGD')).toBeNull();
    expect(L.deposit(en, 'unknown', null, 'SGD', null)).toBeNull();
  });

  it('words costs like the app', () => {
    expect(L.deposit(en, 'required', null, 'SGD', 1)).toBe('1 month of rent');
    expect(L.deposit(en, 'required', null, 'SGD', 1.5)).toBe('1.5 months of rent');
    expect(L.deposit(en, 'none', null, 'SGD', null)).toBe('None');
    expect(L.utilities(en, 'separate', 60, 'SGD')).toBe('About S$60 a month, paid separately');
    expect(L.flatType(en, 'four_room')).toBe('4-room flat');
    expect(L.distance(en, 450)).toBe('About 450 m (straight line)');
    expect(L.distance(en, 1250)).toBe('About 1.3 km (straight line)');
    expect(L.distanceChoice(en, 2000)).toBe('Any (up to 2 km)');
    expect(L.lease(en, 'en', 1, null)).toBe('At least 1 month');
    expect(L.lease(en, 'en', 6, 12)).toBe('6 to 12 months');
    expect(L.lease(my, 'my', 6, null)).toBe('အနည်းဆုံး 6 လ');
  });

  it('has every key in both languages', () => {
    expect(Object.keys(my).sort()).toEqual(Object.keys(en).sort());
    for (const value of Object.values(my)) expect(value.trim()).not.toBe('');
  });
});
