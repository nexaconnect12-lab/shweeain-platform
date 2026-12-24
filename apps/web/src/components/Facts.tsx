import type { ReactNode } from 'react';

/** Label–value rows. A null value shows "Not stated": unknown is never shown as zero or "no". */
export function Facts({ rows, notStated }: { rows: [label: string, value: ReactNode | null][]; notStated: string }) {
  return (
    <dl className="facts">
      {rows.map(([label, value]) => (
        <div key={label} className="fact">
          <dt>{label}</dt>
          <dd className={value === null ? 'not-stated' : undefined}>{value ?? notStated}</dd>
        </div>
      ))}
    </dl>
  );
}
