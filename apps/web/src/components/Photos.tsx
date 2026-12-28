import { type Dictionary, format } from '@/i18n/dictionary';
import { photoPath } from '@/lib/photos';
import { PhotoStrip } from './PhotoStrip';

/** All photos of an ad to swipe through, cover first; each opens larger. */
export function Photos({ photos, d }: { photos: { id: string }[]; d: Dictionary }) {
  const shown = photos.flatMap((p, i) => {
    const src = photoPath(p.id, 'medium');
    const href = photoPath(p.id, 'large');
    return src && href ? [{ src, href, alt: format(d.photoNumber, { number: i + 1 }) }] : [];
  });
  return (
    shown.length > 0 && (
      <section aria-label={d.wizardStepPhotos} className="photos">
        <PhotoStrip photos={shown} />
      </section>
    )
  );
}
