import { AppLink as Link } from '@/components/AppLink';
import type { ReactNode } from 'react';
import { errorMessage } from '@/lib/api/client';
import type { LocalText } from '@/lib/api/types';
import { CSRF_FIELD } from '@/lib/csrf';
import { type KeptForm, keptField } from '@/lib/kept';
import type { Flash } from '@/lib/session/store';
import { common, label } from '@/lib/strings';

export function CsrfField({ token }: { token: string }) {
  return <input type="hidden" name={CSRF_FIELD} value={token} />;
}

/** The result of the last action. Errors are announced at once; successes politely. */
export function FlashMessage({ flash }: { flash: Flash | null }) {
  if (!flash) {
    return null;
  }

  return flash.kind === 'error' ? (
    <p className="flash flash-error" role="alert">
      {flash.message}
    </p>
  ) : (
    <p className="flash flash-success" role="status">
      {flash.message}
    </p>
  );
}

/** A failed API call on a page, as a readable message. */
export function ErrorNotice({ error }: { error: unknown }) {
  return (
    <div className="flash flash-error" role="alert">
      <p>{errorMessage(error)}</p>
    </div>
  );
}

export function Facts({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="facts">
      {items.map(([term, value]) => (
        <div key={term}>
          <dt>{term}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  );
}

export function Badge({ tone, children }: { tone: 'urgent' | 'overdue' | 'neutral' | 'ok'; children: ReactNode }) {
  return <span className={`badge badge-${tone}`}>{children}</span>;
}

/** Myanmar and English text from the API, each marked with its language. */
export function LocalTextView({ text }: { text: LocalText | null | undefined }) {
  if (!text || (!text.en && !text.my)) {
    return <span>{common.none}</span>;
  }

  return (
    <div className="local-text">
      {text.en ? (
        <div>
          <span className="lang-tag">{common.english}</span>
          <p lang="en">{text.en}</p>
        </div>
      ) : null}
      {text.my ? (
        <div>
          <span className="lang-tag">{common.myanmar}</span>
          <p lang="my">{text.my}</p>
        </div>
      ) : null}
    </div>
  );
}

export function StateLabel({ state }: { state: string }) {
  return <span className={`state state-${state.replace(/[^a-z_]/g, '')}`}>{label('state', state)}</span>;
}

/** The actor of automatic decisions (ADR-0019); it has no account page. */
const SYSTEM_ACTOR = '00000000-0000-0000-0000-000000000001';

export function IdLink({ href, id }: { href: string; id: string }) {
  if (id === SYSTEM_ACTOR) {
    return <span>{common.system}</span>;
  }

  return (
    <Link href={href} className="mono">
      {id}
    </Link>
  );
}

/** The IDs of the texts that explain a field. */
export function describedBy(id: string, hint?: string | null, typed?: string | null): string | undefined {
  return [hint ? `${id}-hint` : '', typed != null ? `${id}-typed` : ''].filter(Boolean).join(' ') || undefined;
}

/** After a conflict: what the refused form said where the current value is another one. */
export function Typed({ id, text }: { id: string; text?: string | null }) {
  return text == null ? null : (
    <p className="typed" id={`${id}-typed`}>
      {common.formSaid(text)}
    </p>
  );
}

export function Field({ id, label: text, hint, children, required, typed }: { id: string; label: string; hint?: string; children: ReactNode; required?: boolean; typed?: string | null }) {
  return (
    <div className="field">
      <label htmlFor={id}>
        {text}
        {required ? <span className="required"> {common.required}</span> : null}
      </label>
      {hint ? (
        <p className="hint" id={`${id}-hint`}>
          {hint}
        </p>
      ) : null}
      {children}
      <Typed id={id} text={typed} />
    </div>
  );
}

export function NoteField({ id, required = false, kept = null }: { id: string; required?: boolean; kept?: KeptForm | null }) {
  return (
    <Field id={id} label={common.note} hint={common.noteHint} required={required}>
      <textarea id={id} name="note" rows={3} maxLength={1000} aria-describedby={`${id}-hint`} required={required} defaultValue={keptField(kept, 'note').value} />
    </Field>
  );
}

export function CodeSelect({ id, name, text, codes, group, kept = null }: { id: string; name: string; text: string; codes: readonly string[]; group: string; kept?: KeptForm | null }) {
  return (
    <Field id={id} label={text} required>
      <select id={id} name={name} required defaultValue={keptField(kept, name).value}>
        <option value="" disabled>
          {common.chooseOne}
        </option>
        {codes.map((code) => (
          <option key={code} value={code}>
            {label(group, code)}
          </option>
        ))}
      </select>
    </Field>
  );
}

export function PageHeader({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <header className="page-header">
      <h1>{title}</h1>
      {children}
    </header>
  );
}

export function NoPermission() {
  return (
    <p className="flash flash-error" role="alert">
      {common.noPermission}
    </p>
  );
}

/** A table that scrolls sideways in its own box when the screen is narrow or zoomed; the box is reachable by keyboard. */
export function TableScroll({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="table-scroll" role="region" aria-label={label} tabIndex={0}>
      {children}
    </div>
  );
}
