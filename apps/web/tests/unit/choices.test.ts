import { describe, expect, it } from 'vitest';
import { dictionary } from '@/i18n/dictionary';
import { areaOptions, stationOptions } from '@/lib/choices';
import type { Area, Station } from '@/lib/types';

const en = dictionary('en');
const my = dictionary('my');
const station = (stationId: number, name: string, code?: string) =>
  ({ stationId, name: { en: name, my: null }, lines: code ? [{ stationCode: code }] : [] }) as unknown as Station;
const area = (areaId: number, name: string, parentId: number | null) => ({ areaId, name: { en: name, my: null }, parentId }) as unknown as Area;

describe('choices of the search form', () => {
  it('lists stations by name with their codes and marks the chosen one only', () => {
    const list = [station(2, 'Synthetic B', 'S2'), station(12, 'Synthetic A', 'S1')];
    expect(stationOptions(list, 'en', en, 2)).toBe(
      `<option value="">${en.formStationAny}</option><option value="12">Synthetic A (S1)</option><option value="2" selected>Synthetic B (S2)</option>`,
    );
    // The remembered list is not changed by a choice.
    expect(stationOptions(list, 'en', en)).not.toContain('selected');
    expect(stationOptions(list, 'my', my)).toContain(my.formStationAny);
  });

  it('never lets a name become markup', () => {
    const html = stationOptions([station(1, '</option><script>"&\'')], 'en', en);
    expect(html).toContain('<option value="1">&#60;/option&#62;&#60;script&#62;&#34;&#38;&#39;</option>');
    expect(areaOptions([area(1, '"><b>', null)], 'en', en)).toContain('<optgroup label="&#34;&#62;&#60;b&#62;">');
  });

  it('puts towns under their region and keeps a chosen area the list lacks', () => {
    const list = [area(3, 'Town B', 1), area(1, 'Region', null), area(2, 'Town A', 1)];
    const html = areaOptions(list, 'en', en, 3);
    expect(html).toMatch(/<optgroup label="Region"><option value="1">[^<]*Region[^<]*<\/option><option value="2">Town A<\/option><option value="3" selected>Town B<\/option><\/optgroup>$/);
    expect(areaOptions(list, 'en', en, 99)).toContain('<option value="99" selected>#99</option>');
  });
});
