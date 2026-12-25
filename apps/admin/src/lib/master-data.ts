import { ActionInputError } from '@/lib/server/actions';
import { masterText } from '@/lib/strings';

/** The four kinds of master data the portal edits (ADR-0022), as used in page addresses and in the admin API. */
export const MASTER_KINDS = ['stations', 'lines', 'areas', 'amenities'] as const;
export type MasterKind = (typeof MASTER_KINDS)[number];

export function isMasterKind(value: string): value is MasterKind {
  return (MASTER_KINDS as readonly string[]).includes(value);
}

/** `new`, or the numeric ID of an existing record. */
export const MASTER_ID = /^(new|[1-9]\d{0,8})$/;

/** Today's date in Singapore as YYYY-MM-DD. */
export function singaporeToday(now = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Singapore', year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
}

/** Whether a station is in service: the closing date is the first day it is no longer in service. */
export function stationStatus(station: { openedOn: string; closedOn: string | null }, today: string): 'open' | 'future' | 'closed' {
  if (station.closedOn !== null && station.closedOn <= today) {
    return 'closed';
  }

  return station.openedOn > today ? 'future' : 'open';
}

type Read = (name: string) => string | null;

function required(read: Read, name: string, label: string): string {
  const value = read(name);
  if (value === null) {
    throw new ActionInputError(masterText.fieldRequired(label));
  }

  return value;
}

/** A number typed by a person: never an empty field read as 0. */
function number(read: Read, name: string, label: string, whole: boolean): number {
  const value = required(read, name, label);
  if (!(whole ? /^\d{1,6}$/ : /^-?\d{1,3}(\.\d{1,12})?$/).test(value)) {
    throw new ActionInputError(masterText.numberInvalid(label));
  }

  return Number(value);
}

/** The station's lines from the numbered rows of the form; rows without a line are left out. */
function stationLines(read: Read) {
  const count = Math.min(Number(read('lineRows') ?? '0') || 0, 12);
  // Rows the station already had: choosing no line there takes the station off it.
  const existing = Number(read('existingRows') ?? '0') || 0;
  const lines: { lineCode: string; stationCode: string; sequence: number }[] = [];
  for (let i = 0; i < count; i += 1) {
    const lineCode = read(`line${i}`);
    if (lineCode !== null) {
      lines.push({
        lineCode,
        stationCode: required(read, `code${i}`, masterText.stationCode),
        sequence: number(read, `sequence${i}`, masterText.sequence, true),
      });
    } else if (i >= existing && (read(`code${i}`) !== null || read(`sequence${i}`) !== null)) {
      throw new ActionInputError(masterText.lineMissing(i + 1));
    }
  }

  return lines;
}

/** The admin API body for a submitted form. Throws {@link ActionInputError} for a value the API would not accept. */
export function masterDataBody(kind: MasterKind, id: string, read: Read): Record<string, unknown> {
  const creating = id === 'new';
  const names = { nameEn: required(read, 'nameEn', masterText.nameEn), nameMy: read('nameMy') };
  const base = (field: 'key' | 'code', label: string) => {
    if (creating) {
      return { [field]: required(read, 'key', label), ...names };
    }

    const revision = read('revision');
    if (revision === null || !/^\d{1,12}$/.test(revision)) {
      throw new ActionInputError(masterText.reload);
    }

    return { revision: Number(revision), ...names };
  };

  switch (kind) {
    case 'stations':
      return {
        ...base('key', masterText.key),
        latitude: number(read, 'latitude', masterText.latitude, false),
        longitude: number(read, 'longitude', masterText.longitude, false),
        openedOn: required(read, 'openedOn', masterText.openedOn),
        closedOn: read('closedOn'),
        lines: stationLines(read),
      };
    case 'lines':
      return {
        ...base('code', masterText.lineCode),
        transportType: required(read, 'transportType', masterText.transportType),
        colour: required(read, 'colour', masterText.colour),
        sortOrder: number(read, 'sortOrder', masterText.sortOrder, true),
      };
    case 'areas':
      return {
        ...base('key', masterText.key),
        ...(creating ? { type: required(read, 'type', masterText.areaType) } : {}),
        parentKey: read('parentKey'),
      };
    case 'amenities':
      return {
        ...base('key', masterText.key),
        categoryKey: required(read, 'categoryKey', masterText.category),
        isActive: read('isActive') === 'yes',
        sortOrder: number(read, 'sortOrder', masterText.sortOrder, true),
      };
  }
}
