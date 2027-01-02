'use client';

import Link from 'next/link';
import { type KeyboardEvent, type MouseEvent, useEffect, useRef, useState, useSyncExternalStore } from 'react';

const never = () => () => {};

/** Photos beside each other in a list that scrolls by itself, one filling its width. */
function useStrip(count: number, start = 0) {
  const strip = useRef<HTMLUListElement>(null);
  const [current, setCurrent] = useState(start);

  function follow() {
    const el = strip.current;
    if (el && el.clientWidth > 0) {
      setCurrent(Math.min(count - 1, Math.max(0, Math.round(el.scrollLeft / el.clientWidth))));
    }
  }

  function show(index: number, behavior: ScrollBehavior = 'auto') {
    const el = strip.current;
    if (index >= 0 && index < count) {
      el?.scrollTo({ left: index * el.clientWidth, behavior });
    }
  }

  return { strip, current, follow, show };
}

/**
 * The arrows and the position. At an end the arrow stays where it is, pale: were it gone, the next click would land on
 * what lies below it. With `labels` they are for everybody, without only for a mouse.
 */
function Controls({ count, current, show, labels }: { count: number; current: number; show: (index: number) => void; labels?: { previous: string; next: string } }) {
  if (count < 2) {
    return null;
  }

  const arrow = (name: 'previous' | 'next', to: number) => (
    <button
      type="button"
      className={name}
      tabIndex={labels ? undefined : -1}
      aria-label={labels?.[name]}
      aria-disabled={to < 0 || to >= count}
      onClick={() => show(to)}
    >
      {name === 'previous' ? '‹' : '›'}
    </button>
  );
  return (
    <div className="controls" aria-hidden={labels ? undefined : true}>
      {arrow('previous', current - 1)}
      {arrow('next', current + 1)}
      <span className="position">
        {current + 1} / {count}
      </span>
    </div>
  );
}

/**
 * The photos on a result card; each one opens the ad. Swiping works without JavaScript; the arrows and the position
 * need it.
 *
 * Hidden from keyboards and screen readers: they have the title, and the ad itself lists every photo. Only the cover is
 * fetched at first, and the next photo when somebody touches or points at the strip: browsers fetch the photos beside
 * the visible one even with loading="lazy", which costs mobile data on a page of ads.
 */
export function CardPhotos({ href, photos }: { href: string; photos: string[] }) {
  const { strip, current, follow, show } = useStrip(photos.length);
  /** The last photo to fetch. */
  const [last, setLast] = useState(0);
  const interactive = useSyncExternalStore(never, () => true, () => false);
  const reach = (index: number) => setLast((l) => Math.max(l, index));
  if (current + 1 > last && current > 0) {
    setLast(current + 1);
  }

  return (
    <div className="photo-strip on-card" aria-hidden="true" onPointerEnter={() => reach(1)}>
      <ul ref={strip} onScroll={follow} tabIndex={-1}>
        {photos.map((src, i) => {
          // eslint-disable-next-line @next/next/no-img-element -- see AdPhotos
          const img = <img src={src} alt="" loading="lazy" draggable={false} />;
          return (
            <li key={src}>
              <Link href={href} prefetch={false} tabIndex={-1} draggable={false}>
                {i <= last ? img : <noscript>{img}</noscript>}
              </Link>
            </li>
          );
        })}
      </ul>
      {interactive && <Controls count={photos.length} current={current} show={show} />}
    </div>
  );
}

export interface AdPhoto {
  medium: string;
  large: string;
  alt: string;
  /** What the enlarge icon says to screen readers. */
  enlarge: string;
}

export interface ViewerLabels {
  title: string;
  previous: string;
  next: string;
  close: string;
}

/**
 * All photos on the ad's page. Only the icon in the corner enlarges a photo, in a window over the page; without
 * JavaScript it is a link to the larger photo.
 */
export function AdPhotos({ photos, labels }: { photos: AdPhoto[]; labels: ViewerLabels }) {
  const { strip, current, follow, show } = useStrip(photos.length);
  const [opened, setOpened] = useState<number | null>(null);
  const interactive = useSyncExternalStore(never, () => true, () => false);

  function enlarge(event: MouseEvent, index: number) {
    // A new tab or window, if somebody asks for one.
    if (event.ctrlKey || event.metaKey || event.shiftKey) {
      return;
    }

    event.preventDefault();
    setOpened(index);
  }

  return (
    <>
      <div className="photo-strip">
        <ul ref={strip} onScroll={follow} tabIndex={-1}>
          {photos.map((photo, i) => (
            <li key={photo.medium}>
              {/* Not next/image: its optimiser would keep copies long after an ad is removed (FR-WEB-03). */}
              {/* eslint-disable-next-line @next/next/no-img-element */}
              <img src={photo.medium} alt={photo.alt} loading={i === 0 ? 'eager' : 'lazy'} draggable={false} />
              <a className="enlarge" href={photo.large} aria-label={photo.enlarge} onClick={(e) => enlarge(e, i)}>
                <svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true">
                  <path d="M14 4h6v6M20 4l-7 7M10 20H4v-6M4 20l7-7" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" />
                </svg>
              </a>
            </li>
          ))}
        </ul>
        {interactive && <Controls count={photos.length} current={current} show={show} />}
      </div>
      {opened !== null && (
        <Viewer
          photos={photos}
          labels={labels}
          start={opened}
          onClose={(index) => {
            setOpened(null);
            show(index, 'instant');
          }}
        />
      )}
    </>
  );
}

/** The larger photos in a window of a fixed size over the page. Escape, the cross and a click beside it close it. */
function Viewer({ photos, labels, start, onClose }: { photos: AdPhoto[]; labels: ViewerLabels; start: number; onClose: (index: number) => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  const { strip, current, follow, show } = useStrip(photos.length, start);

  useEffect(() => {
    const el = dialog.current;
    if (el && !el.open) {
      el.showModal();
      strip.current?.scrollTo({ left: start * strip.current.clientWidth, behavior: 'instant' });
    }
  }, [start, strip]);

  function keys(event: KeyboardEvent) {
    const step = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (step !== 0) {
      event.preventDefault();
      show(current + step);
    }
  }

  return (
    <dialog
      ref={dialog}
      className="photo-viewer"
      aria-label={labels.title}
      onClose={() => onClose(current)}
      onKeyDown={keys}
      onClick={(e) => e.target === e.currentTarget && e.currentTarget.close()}
    >
      <ul ref={strip} onScroll={follow} tabIndex={0}>
        {photos.map((photo, i) => (
          <li key={photo.large}>
            {/* The large files only when they are next: they are up to 1600 pixels. */}
            {/* eslint-disable-next-line @next/next/no-img-element -- see AdPhotos */}
            {Math.abs(i - current) <= 1 && <img src={photo.large} alt={photo.alt} draggable={false} />}
          </li>
        ))}
      </ul>
      <Controls count={photos.length} current={current} show={show} labels={labels} />
      <button type="button" className="close" aria-label={labels.close} onClick={() => dialog.current?.close()}>
        ×
      </button>
    </dialog>
  );
}
