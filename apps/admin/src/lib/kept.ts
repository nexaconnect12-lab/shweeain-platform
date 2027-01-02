import { CSRF_FIELD } from '@/lib/csrf';

/** What a refused form contained, so that its page can show it again (K-187). It waits in the session's memory. */
export interface KeptForm {
  /** Where the form is sent, and which of several forms there it is (`decision` or `action`). */
  action: string;
  part: string | null;
  values: Record<string, string>;
  /** Someone else saved first: the page shows the current values, and what the form said beside them. */
  conflict: boolean;
  at: number;
}

/** After this time the form opens as usual. */
export const KEPT_MS = 15 * 60_000;

/** Never kept: the token, and a confirmation, which is given anew each time. */
const LEFT_OUT = [CSRF_FIELD, 'confirm'];

export function keepForm(action: string, form: FormData, conflict: boolean, now: number): KeptForm {
  const values: Record<string, string> = {};
  for (const [name, value] of form) {
    if (typeof value === 'string' && !LEFT_OUT.includes(name)) {
      values[name] = value;
    }
  }

  return { action, part: values.decision ?? values.action ?? null, values, conflict, at: now };
}

export function isKeptFor(kept: KeptForm, action: string, part: string | null, now: number): boolean {
  return kept.action === action && kept.part === part && now - kept.at < KEPT_MS;
}

/** What a field shows, and after a conflict what the form said there, when it is something else. */
export function keptField(kept: KeptForm | null, name: string, stored?: string | number | null): { value: string; typed: string | null } {
  const current = String(stored ?? '');
  const typed = kept?.values[name]?.trim();
  if (typed === undefined) {
    return { value: current, typed: null };
  }

  return kept?.conflict ? { value: current, typed: typed === current ? null : typed } : { value: kept?.values[name] ?? '', typed: null };
}

/** The same for a checkbox; browsers leave out one that is not ticked. */
export function keptBox(kept: KeptForm | null, name: string, stored: boolean): { checked: boolean; typed: boolean | null } {
  if (!kept) {
    return { checked: stored, typed: null };
  }

  const ticked = kept.values[name] === 'yes';
  return kept.conflict ? { checked: stored, typed: ticked === stored ? null : ticked } : { checked: ticked, typed: null };
}

/** The version the values belong to: the one they were typed on, so a save made in between is still noticed. */
export function keptRevision(kept: KeptForm | null, current: number): string {
  return kept && !kept.conflict ? (kept.values.revision ?? String(current)) : String(current);
}
