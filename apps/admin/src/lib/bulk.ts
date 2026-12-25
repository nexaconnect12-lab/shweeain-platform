import type { BulkRejectResult } from '@/lib/api/types';
import type { Flash } from '@/lib/session/store';
import { bulkText, errorText } from '@/lib/strings';

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

/** The ads ticked in a queue, each once; anything that is not an ID is ignored. */
export function chosenIds(value: unknown): string[] {
  const values: unknown[] = Array.isArray(value) ? value : [value];
  return [...new Set(values.filter((v): v is string => typeof v === 'string').map((v) => v.toLowerCase()))].filter((v) => UUID.test(v));
}

/** What happened to the ads: how many were rejected and, for the others, why not. */
export function rejectedMessage(results: BulkRejectResult[]): Flash {
  const reasons = new Map<string, number>();
  for (const { code } of results) {
    if (code !== null) {
      const text = errorText.codes[code] ?? errorText.unexpected;
      reasons.set(text, (reasons.get(text) ?? 0) + 1);
    }
  }

  const rejected = results.filter((r) => r.code === null).length;
  return {
    kind: reasons.size === 0 ? 'success' : 'error',
    message: [bulkText.rejected(rejected), ...[...reasons].map(([text, count]) => bulkText.notRejected(count, text))].join(' '),
  };
}
