'use client';

import { useCallback, useEffect, useState } from 'react';
import type { Lang } from '@/lib/languages';

type Text = Record<
  | 'loading' | 'invalid' | 'failed' | 'retry' | 'until' | 'downloadTitle' | 'downloadText' | 'download' | 'downloading' | 'downloaded' | 'downloadLimit'
  | 'deleteTitle' | 'deleteText' | 'delete' | 'deleteConfirm' | 'back' | 'planned' | 'keep' | 'kept' | 'inProgress',
  string
>;
type Link = { expiresAt: string; deletionScheduledFor: string | null };

const post = (action: string, token: string) =>
  fetch(`/my-data/${action}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ token }) });

const codeOf = async (response: Response) => ((await response.json().catch(() => null)) as { code?: string } | null)?.code;

const when = (value: string, lang: Lang) =>
  new Intl.DateTimeFormat(lang === 'my' ? 'my-MM' : 'en-GB', {
    dateStyle: 'medium',
    timeStyle: 'short',
    timeZone: 'Asia/Singapore',
    hourCycle: 'h23',
    numberingSystem: 'latn',
  }).format(new Date(value));

/** Kept in memory for the language switch, whose address has no `#` part. */
let lastSecret = '';

/** Reads the secret after `#` in the address, which browsers never send to a server by themselves. */
export function MyData({ lang, text }: { lang: Lang; text: Text }) {
  const [token, setToken] = useState('');
  const [link, setLink] = useState<Link | null>(null);
  const [state, setState] = useState<'loading' | 'ready' | 'invalid' | 'failed'>('loading');
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [message, setMessage] = useState<{ text: string; error: boolean } | null>(null);

  const open = useCallback(async () => {
    const secret = window.location.hash.slice(1) || lastSecret;
    lastSecret = secret;
    setState('loading');
    setMessage(null);
    setConfirming(false);
    try {
      const response = await post('check', secret);
      if (response.ok) {
        setToken(secret);
        setLink((await response.json()) as Link);
      }

      setState(response.ok ? 'ready' : response.status === 404 ? 'invalid' : 'failed');
    } catch {
      setState('failed');
    }
  }, []);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- the address after # is known only in the browser
    void open();
    window.addEventListener('hashchange', open);
    return () => window.removeEventListener('hashchange', open);
  }, [open]);

  async function run(action: string, done: (response: Response) => Promise<string | null>) {
    setBusy(true);
    setMessage(action === 'export' ? { text: text.downloading, error: false } : null);
    try {
      const response = await post(action, token);
      if (response.ok) {
        const result = await done(response);
        setMessage(result ? { text: result, error: false } : null);
        setConfirming(false);
        return;
      }

      const code = await codeOf(response);
      if (code === 'data_link.invalid') {
        setState('invalid');
        return;
      }

      setMessage({ text: code === 'data_link.download_limit' ? text.downloadLimit : code === 'profile.deletion_in_progress' ? text.inProgress : text.failed, error: true });
    } catch {
      setMessage({ text: text.failed, error: true }); // also a download that broke off: nothing incomplete is saved
    } finally {
      setBusy(false);
    }
  }

  const download = () =>
    run('export', async (response) => {
      const url = URL.createObjectURL(await response.blob());
      const anchor = document.createElement('a');
      anchor.href = url;
      anchor.download = `toheain-data-${new Date().toISOString().slice(0, 10)}.zip`;
      document.body.append(anchor);
      anchor.click();
      anchor.remove();
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
      return text.downloaded;
    });

  const change = (action: string, done: string | null) =>
    run(action, async (response) => {
      setLink((await response.json()) as Link);
      return done;
    });

  if (state !== 'ready' || !link) {
    return (
      <div role={state === 'loading' ? 'status' : 'alert'}>
        <p>{state === 'invalid' ? text.invalid : state === 'failed' ? text.failed : text.loading}</p>
        {state === 'failed' ? (
          <button type="button" className="button" onClick={open}>
            {text.retry}
          </button>
        ) : null}
      </div>
    );
  }

  return (
    <>
      <p>{text.until.replace('{time}', when(link.expiresAt, lang))}</p>
      <p className={message ? 'notice' : undefined} role={message?.error ? 'alert' : 'status'}>
        {message?.text}
      </p>
      <h2>{text.downloadTitle}</h2>
      <p>{text.downloadText}</p>
      <button type="button" className="button" disabled={busy} onClick={download}>
        {text.download}
      </button>
      <h2>{text.deleteTitle}</h2>
      {link.deletionScheduledFor ? (
        <>
          <p>{text.planned.replace('{time}', when(link.deletionScheduledFor, lang))}</p>
          <button type="button" className="button secondary" disabled={busy} onClick={() => change('deletion/cancel', text.kept)}>
            {text.keep}
          </button>
        </>
      ) : (
        <>
          <p>{text.deleteText}</p>
          {confirming ? (
            <p className="button-row">
              <button type="button" className="button" disabled={busy} onClick={() => change('deletion', null)}>
                {text.deleteConfirm}
              </button>{' '}
              <button type="button" className="button secondary" disabled={busy} onClick={() => setConfirming(false)}>
                {text.back}
              </button>
            </p>
          ) : (
            <button type="button" className="button secondary" disabled={busy} onClick={() => setConfirming(true)}>
              {text.delete}
            </button>
          )}
        </>
      )}
    </>
  );
}
