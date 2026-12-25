import { describe, expect, it } from 'vitest';
import { chosenIds, rejectedMessage } from '@/lib/bulk';

const A = '00000000-0000-7000-8000-000000000001';
const B = '00000000-0000-7000-8000-00000000000b';

describe('several ads at once', () => {
  it('keeps each ticked ad once and ignores what is not an ID', () => {
    expect(chosenIds(undefined)).toEqual([]);
    expect(chosenIds(A)).toEqual([A]);
    expect(chosenIds([A, 'x', B.toUpperCase(), A, '../users', new File([], 'a')])).toEqual([A, B]);
  });

  it('says how many were rejected and why the others were not', () => {
    expect(rejectedMessage([{ id: A, code: null }])).toEqual({ kind: 'success', message: '1 ad rejected.' });
    expect(
      rejectedMessage([
        { id: A, code: null },
        { id: B, code: 'listing.own_listing' },
        { id: B, code: 'listing.own_listing' },
        { id: B, code: 'something.new' },
      ]),
    ).toEqual({ kind: 'error', message: '1 ad rejected. 2 not rejected: You cannot moderate your own listing. 1 not rejected: Something went wrong. Try again.' });
  });
});
