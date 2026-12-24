import { type Dictionary, format } from '@/i18n/dictionary';
import { photoPath } from '@/lib/photos';

/** All photos of an ad, cover first; each opens larger. Works without JavaScript. */
export function Photos({ photos, d }: { photos: { id: string }[]; d: Dictionary }) {
  const shown = photos.flatMap((p) => {
    const medium = photoPath(p.id, 'medium');
    const large = photoPath(p.id, 'large');
    return medium && large ? [{ medium, large }] : [];
  });
  if (shown.length === 0) {
    return null;
  }

  return (
    <section aria-label={d.wizardStepPhotos}>
      <ul className="photos">
        {shown.map((p, i) => (
          <li key={p.medium}>
            <a href={p.large}>
              {/* Not next/image: its optimiser would keep copies long after an ad is removed (FR-WEB-03). */}
              {/* eslint-disable-next-line @next/next/no-img-element */}
              <img src={p.medium} alt={format(d.photoNumber, { number: i + 1 })} loading={i === 0 ? 'eager' : 'lazy'} />
            </a>
          </li>
        ))}
      </ul>
    </section>
  );
}
