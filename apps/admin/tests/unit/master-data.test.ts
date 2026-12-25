import { describe, expect, it } from 'vitest';
import { masterDataBody, singaporeToday, stationStatus } from '@/lib/master-data';

const read = (fields: Record<string, string>) => (name: string) => fields[name]?.trim() || null;
const station = { revision: '4000000000', nameEn: 'Alder', latitude: '1.3', longitude: '103.72', openedOn: '1990-03-01', existingRows: '1', lineRows: '3', line0: 'RDL', code0: 'RD2', sequence0: '2' };

describe('master data forms', () => {
  it('sends only the fields of the kind, with the revision when changing and the key when adding', () => {
    expect(masterDataBody('stations', '1', read(station))).toEqual({
      revision: 4000000000, nameEn: 'Alder', nameMy: null, latitude: 1.3, longitude: 103.72, openedOn: '1990-03-01', closedOn: null, lines: [{ lineCode: 'RDL', stationCode: 'RD2', sequence: 2 }],
    });
    expect(masterDataBody('lines', 'new', read({ key: 'BLL', nameEn: 'Blue', transportType: 'mrt', colour: '#0055AA', sortOrder: '0' }))).toEqual({
      code: 'BLL', nameEn: 'Blue', nameMy: null, transportType: 'mrt', colour: '#0055AA', sortOrder: 0,
    });
    expect(masterDataBody('areas', '2', read({ revision: '7', nameEn: 'West', type: 'district' }))).toEqual({ revision: 7, nameEn: 'West', nameMy: null, parentKey: null });
    expect(masterDataBody('amenities', '1', read({ revision: '7', nameEn: 'Fan', categoryKey: 'room', sortOrder: '2' }))).toMatchObject({ isActive: false });
  });

  it('takes a station off a line when its existing row has no line', () => {
    expect(masterDataBody('stations', '1', read({ ...station, line0: '', line1: 'GRL', code1: 'GR1', sequence1: '1' })).lines).toEqual([{ lineCode: 'GRL', stationCode: 'GR1', sequence: 1 }]);
  });

  it.each([
    [{ latitude: '' }, 'Enter a value for “Latitude”.'],
    [{ longitude: '103,72' }, '“Longitude” must be a number.'],
    [{ sequence0: '2.5' }, '“Position on the line” must be a number.'],
    [{ code1: 'GR1' }, 'Choose the line in row 2, or empty its code and position.'],
    [{ revision: '' }, 'The page was too old. Reload it and try again.'],
  ])('refuses %j before calling the API', (change, message) => {
    expect(() => masterDataBody('stations', '1', read({ ...station, ...(change as Record<string, string>) }))).toThrow(message);
  });

  it('knows whether a station is in service on a day in Singapore', () => {
    expect(singaporeToday(new Date('2026-12-24T17:00:00Z'))).toBe('2026-12-25');
    const s = (openedOn: string, closedOn: string | null) => stationStatus({ openedOn, closedOn }, '2026-12-25');
    expect([s('2026-12-25', null), s('2026-12-26', null), s('1990-01-01', '2026-12-25'), s('1990-01-01', '2026-12-26')]).toEqual(['open', 'future', 'closed', 'open']);
  });
});
