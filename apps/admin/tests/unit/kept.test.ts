// What a refused form keeps, and what its page shows afterwards (K-187).
import { describe, expect, it } from 'vitest';
import { isKeptFor, keepForm, KEPT_MS, keptBox, keptField, keptRevision } from '@/lib/kept';

function form(values: Record<string, string>) {
  const data = new FormData();
  for (const [name, value] of Object.entries(values)) data.set(name, value);
  return data;
}

const sent = { csrf: 'token', confirm: 'yes', decision: 'reject', note: ' two  words ', days: '45', revision: '3' };

describe('kept forms', () => {
  it('never keep the token or a confirmation', () => {
    const kept = keepForm('/a', form(sent), false, 0);
    expect(kept.values).toEqual({ decision: 'reject', note: ' two  words ', days: '45', revision: '3' });
  });

  it('belong to one form on one page for a while', () => {
    const kept = keepForm('/a', form(sent), false, 1000);
    expect(isKeptFor(kept, '/a', 'reject', 2000)).toBe(true);
    expect(isKeptFor(kept, '/a', 'remove', 2000)).toBe(false);
    expect(isKeptFor(kept, '/b', 'reject', 2000)).toBe(false);
    expect(isKeptFor(kept, '/a', 'reject', 1000 + KEPT_MS)).toBe(false);
  });

  it('are shown again with the version they were typed on, an emptied field too', () => {
    const kept = keepForm('/a', form({ ...sent, days: '' }), false, 0);
    expect(keptField(kept, 'days', 30)).toEqual({ value: '', typed: null });
    expect(keptField(kept, 'note')).toEqual({ value: ' two  words ', typed: null });
    expect(keptField(kept, 'other', 7)).toEqual({ value: '7', typed: null });
    expect(keptBox(kept, 'open', true)).toEqual({ checked: false, typed: null });
    expect(keptRevision(kept, 5)).toBe('3');
  });

  it('after a conflict stand beside the current values, only where they differ', () => {
    const kept = keepForm('/a', form(sent), true, 0);
    expect(keptField(kept, 'days', 60)).toEqual({ value: '60', typed: '45' });
    expect(keptField(kept, 'days', 45)).toEqual({ value: '45', typed: null });
    expect(keptBox(kept, 'open', true)).toEqual({ checked: true, typed: false });
    expect(keptBox(kept, 'open', false)).toEqual({ checked: false, typed: null });
    expect(keptRevision(kept, 5)).toBe('5');
  });

  it('change nothing when there are none', () => {
    expect(keptField(null, 'days', 30)).toEqual({ value: '30', typed: null });
    expect(keptBox(null, 'open', true)).toEqual({ checked: true, typed: null });
    expect(keptRevision(null, 5)).toBe('5');
  });
});
