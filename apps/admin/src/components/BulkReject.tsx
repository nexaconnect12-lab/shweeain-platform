import type { ReactNode } from 'react';
import { AppLink as Link } from '@/components/AppLink';
import { CodeSelect, CsrfField, NoteField, PageHeader } from '@/components/ui';
import { chosenIds } from '@/lib/bulk';
import { takeKept } from '@/lib/server/session';
import { bulkText, common, MODERATION_REASONS, moderationText } from '@/lib/strings';

type Kind = 'listings' | 'wanted';

/** An ad waiting for review, as the confirmation page names it. */
export interface WaitingAd {
  id: string;
  title: string;
  lang: 'en' | 'my';
  why: string;
}

/** Around a review queue: the ticked ads go to the confirmation page. Nothing changes yet, so it is a plain GET form. */
export function ChooseForm({ kind, limit, children }: { kind: Kind; limit: number; children: ReactNode }) {
  return (
    <form method="get" action={`/${kind}/reject`}>
      <p className="hint">{bulkText.chooseHint(limit)}</p>
      {children}
      <div className="actions">
        <button type="submit" className="button-danger">
          {bulkText.continue}
        </button>
      </div>
    </form>
  );
}

export function ChooseCell({ id, title }: { id: string; title: string }) {
  return (
    <td className="choose">
      <input type="checkbox" name="id" value={id} aria-label={bulkText.choose(title)} />
    </td>
  );
}

/** The confirmation step: which ads, one reason, and an explicit confirmation. */
export async function RejectSeveral({ kind, waiting, limit, query, csrf }: { kind: Kind; waiting: WaitingAd[]; limit: number; query: string | string[] | undefined; csrf: string }) {
  const ids = chosenIds(query);
  const ads = waiting.filter((ad) => ids.includes(ad.id));
  const gone = ids.length - ads.length;
  const problem = ids.length === 0 ? bulkText.noneChosen : ids.length > limit ? bulkText.tooMany(limit) : ads.length === 0 ? bulkText.allGone : null;
  if (problem) {
    return (
      <>
        <PageHeader title={bulkText.title} />
        <p className="flash flash-error" role="alert">
          {problem}
        </p>
        <p>
          <Link href={`/${kind}`}>{common.back}</Link>
        </p>
      </>
    );
  }

  const kept = await takeKept(`/${kind}/reject/submit`);
  return (
    <>
      <PageHeader title={bulkText.title} />
      <form method="post" action={`/${kind}/reject/submit`} className="decision panel">
        <h2>{bulkText.chosen(ads.length)}</h2>
        {gone > 0 ? <p>{bulkText.gone(gone)}</p> : null}
        <p className="hint">{bulkText.checkHint}</p>
        <ul>
          {ads.map((ad) => (
            <li key={ad.id}>
              <input type="hidden" name="id" value={ad.id} />
              <a href={`/${kind}/${ad.id}`} target="_blank" rel="noopener noreferrer" lang={ad.lang}>
                {ad.title}
              </a>
              <span className="secondary">{ad.why}</span>
            </li>
          ))}
        </ul>
        <CsrfField token={csrf} />
        <CodeSelect id="bulk-reason" name="reason" text={common.reason} codes={MODERATION_REASONS} group="moderationReason" kept={kept} />
        <NoteField id="bulk-note" kept={kept} />
        <p className="hint">{moderationText.rejectHint}</p>
        <div className="field checkbox">
          <input id="confirm" name="confirm" type="checkbox" value="yes" required />
          <label htmlFor="confirm">{bulkText.confirm}</label>
        </div>
        <div className="actions">
          <button type="submit" className="button-danger">
            {bulkText.reject(ads.length)}
          </button>
          <Link href={`/${kind}`}>{common.back}</Link>
        </div>
      </form>
    </>
  );
}
