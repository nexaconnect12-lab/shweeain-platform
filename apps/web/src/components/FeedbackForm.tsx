'use client';

import { type FormEvent, type ReactNode, useEffect, useRef, useState } from 'react';
import type { FeedbackTexts } from '@/i18n/feedback';
import { feedbackError, MAX_FEEDBACK_TEXT, MAX_SCREENSHOT_BYTES } from '@/lib/feedback';
import type { Lang } from '@/lib/languages';

type Props = { lang: Lang; t: FeedbackTexts; sent: boolean; error: string | null; children: ReactNode };

/** An ordinary form that works without JavaScript; with it, what was typed stays after an error. */
export function FeedbackForm({ lang, t, sent, error, children }: Props) {
  const [state, setState] = useState({ sent, error, busy: false });
  const message = useRef<HTMLDivElement>(null);
  const answered = useRef(false);

  // Read out and brought into view after sending, not on the first look at the page.
  useEffect(() => {
    if (answered.current && !state.busy) message.current?.focus();
  }, [state]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (state.busy) return;
    answered.current = true;
    const body = new FormData(event.currentTarget);
    const file = body.get('screenshot');
    if (file instanceof File && file.size > MAX_SCREENSHOT_BYTES) {
      setState({ sent: false, error: t.errorImageSize, busy: false });
      return;
    }

    setState({ sent: false, error: null, busy: true });
    try {
      const response = await fetch('/feedback/send', { method: 'POST', headers: { Accept: 'application/json' }, body });
      const code = response.ok ? undefined : ((await response.json().catch(() => null)) as { code?: string } | null)?.code;
      const failed = response.ok ? null : t[feedbackError(code ?? (response.status === 429 ? 'rate_limited' : undefined))];
      setState({ sent: response.ok, error: failed, busy: false });
    } catch {
      setState({ sent: false, error: t.errorFailed, busy: false });
    }
  }

  if (state.sent) {
    return (
      <div className="notice" role="status" tabIndex={-1} ref={message}>
        <h2>{t.sentTitle}</h2>
        <p>{t.sentText}</p>
        <p>
          <a href={`/${lang}/feedback`}>{t.again}</a>
        </p>
      </div>
    );
  }

  return (
    <>
      {children}
      {state.error && (
        <div className="notice error" role="alert" tabIndex={-1} ref={message}>
          {state.error}
        </div>
      )}
      <form className="feedback" method="post" action="/feedback/send" encType="multipart/form-data" onSubmit={submit}>
        <input type="hidden" name="language" value={lang} />
        <fieldset className="choices">
          <legend>{t.topic}</legend>
          {([['problem', t.topicProblem], ['idea', t.topicIdea], ['other', t.topicOther]] as const).map(([value, label]) => (
            <label key={value}>
              <input type="radio" name="topic" value={value} required /> {label}
            </label>
          ))}
        </fieldset>
        <div className="field">
          <label htmlFor="feedback-text">{t.text}</label>
          <textarea id="feedback-text" name="text" rows={6} maxLength={MAX_FEEDBACK_TEXT} required aria-describedby="feedback-text-hint" />
          <small id="feedback-text-hint">{t.textHint}</small>
        </div>
        <div className="field">
          <label htmlFor="feedback-screenshot">{t.screenshot}</label>
          <input id="feedback-screenshot" type="file" name="screenshot" accept="image/jpeg,image/png,image/webp" aria-describedby="feedback-screenshot-hint" />
          <small id="feedback-screenshot-hint">{t.screenshotHint}</small>
        </div>
        <div className="field">
          <label htmlFor="feedback-email">{t.email}</label>
          <input id="feedback-email" type="email" name="email" maxLength={254} autoComplete="email" aria-describedby="feedback-email-hint" />
          <small id="feedback-email-hint">{t.emailHint}</small>
        </div>
        <div className="trap" aria-hidden="true">
          <label htmlFor="feedback-website">{t.trap}</label>
          <input id="feedback-website" type="text" name="website" tabIndex={-1} autoComplete="off" />
        </div>
        <button type="submit" className="button" aria-disabled={state.busy}>
          {state.busy ? t.sending : t.send}
        </button>
      </form>
    </>
  );
}
