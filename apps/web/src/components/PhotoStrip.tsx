'use client';

import Link from 'next/link';
import { type ReactNode, useRef, useState, useSyncExternalStore } from 'react';

const never = () => () => {};

/** What a photo opens: a page of this site, or the larger photo itself. */
export interface StripPhoto {
  src: string;
  href: string;
  alt: string;
}

/**
 * Photos beside each other, to swipe through. The strip scrolls by itself, so swiping works without JavaScript; the
 * arrows (for a mouse) and the position need it.
 *
 * On a result card (`card`) it is hidden from keyboards and screen readers: they have the title, and the ad itself lists
 * every photo. There only the cover is fetched at first, and the next photo when somebody touches or points at the strip:
 * browsers fetch the photos beside the visible one even with loading="lazy", which costs mobile data on a page of ads.
 *
 * On the ad's page every photo is a link: the Tab key goes through them, and the strip follows.
 */
export function PhotoStrip({ photos, card = false }: { photos: StripPhoto[]; card?: boolean }) {
  const strip = useRef<HTMLUListElement>(null);
  const [current, setCurrent] = useState(0);
  /** The last photo to fetch. */
  const [last, setLast] = useState(card ? 0 : photos.length);
  const interactive = useSyncExternalStore(never, () => true, () => false);

  function follow() {
    const el = strip.current;
    if (el && el.clientWidth > 0) {
      const index = Math.min(photos.length - 1, Math.max(0, Math.round(el.scrollLeft / el.clientWidth)));
      setCurrent(index);
      setLast((l) => Math.max(l, index + 1));
    }
  }

  function show(index: number) {
    const el = strip.current;
    el?.scrollTo({ left: index * el.clientWidth });
  }

  function link(photo: StripPhoto, content: ReactNode) {
    return card ? (
      <Link href={photo.href} tabIndex={-1} draggable={false}>
        {content}
      </Link>
    ) : (
      <a href={photo.href} draggable={false}>
        {content}
      </a>
    );
  }

  return (
    <div className={card ? 'photo-strip on-card' : 'photo-strip'} aria-hidden={card || undefined} onPointerEnter={() => setLast((l) => Math.max(l, 1))}>
      <ul ref={strip} onScroll={follow} tabIndex={-1}>
        {photos.map((photo, i) => {
          // Not next/image: its optimiser would keep copies long after an ad is removed (FR-WEB-03).
          // eslint-disable-next-line @next/next/no-img-element
          const img = <img src={photo.src} alt={photo.alt} loading={i === 0 && !card ? 'eager' : 'lazy'} draggable={false} />;
          return <li key={photo.src}>{link(photo, i <= last ? img : <noscript>{img}</noscript>)}</li>;
        })}
      </ul>
      {interactive && photos.length > 1 && (
        <div aria-hidden="true">
          <button type="button" className="previous" tabIndex={-1} disabled={current === 0} onClick={() => show(current - 1)}>
            ‹
          </button>
          <button type="button" className="next" tabIndex={-1} disabled={current === photos.length - 1} onClick={() => show(current + 1)}>
            ›
          </button>
          <span className="position">
            {current + 1} / {photos.length}
          </span>
        </div>
      )}
    </div>
  );
}
