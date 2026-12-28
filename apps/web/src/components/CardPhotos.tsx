'use client';

import Link from 'next/link';
import { useRef, useState, useSyncExternalStore } from 'react';

const never = () => () => {};

/**
 * The photos of an ad on its card, to swipe through; each one opens the ad. The strip scrolls by itself, so swiping
 * works without JavaScript; the arrows (for a mouse) and the position need it.
 *
 * Browsers fetch the photos beside the visible one even with loading="lazy", which costs mobile data on a page of ads. So
 * only the cover is there at first, and the next photo comes when somebody touches or points at the strip.
 *
 * Hidden from keyboards and screen readers: they have the title, and the ad itself lists every photo.
 */
export function CardPhotos({ href, photos }: { href: string; photos: string[] }) {
  const strip = useRef<HTMLUListElement>(null);
  const [current, setCurrent] = useState(0);
  /** The last photo to fetch. */
  const [last, setLast] = useState(0);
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

  return (
    <div className="card-photos" aria-hidden="true" onPointerEnter={() => setLast((l) => Math.max(l, 1))}>
      <ul ref={strip} onScroll={follow} tabIndex={-1}>
        {photos.map((src, i) => (
          <li key={src}>
            <Link href={href} tabIndex={-1} draggable={false}>
              {i <= last ? <Photo src={src} /> : <noscript><Photo src={src} /></noscript>}
            </Link>
          </li>
        ))}
      </ul>
      {interactive && photos.length > 1 && (
        <>
          <button type="button" className="previous" tabIndex={-1} disabled={current === 0} onClick={() => show(current - 1)}>
            ‹
          </button>
          <button type="button" className="next" tabIndex={-1} disabled={current === photos.length - 1} onClick={() => show(current + 1)}>
            ›
          </button>
          <span className="position">
            {current + 1} / {photos.length}
          </span>
        </>
      )}
    </div>
  );
}

function Photo({ src }: { src: string }) {
  // eslint-disable-next-line @next/next/no-img-element -- see Photos.tsx
  return <img src={src} alt="" loading="lazy" draggable={false} />;
}
