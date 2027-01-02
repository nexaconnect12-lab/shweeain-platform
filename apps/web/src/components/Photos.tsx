import { type Dictionary, format } from '@/i18n/dictionary';
import { photoPath } from '@/lib/photos';
import { NoPhoto } from './NoPhoto';
import { AdPhotos } from './PhotoStrip';

/** All photos of an ad to swipe through, cover first; an icon enlarges each. */
export function Photos({ photos, d }: { photos: { id: string }[]; d: Dictionary }) {
  const shown = photos.flatMap((p, i) => {
    const medium = photoPath(p.id, 'medium');
    const large = photoPath(p.id, 'large');
    const number = i + 1;
    return medium && large ? [{ medium, large, alt: format(d.photoNumber, { number }), enlarge: format(d.photoEnlarge, { number }) }] : [];
  });
  if (shown.length === 0) return <NoPhoto d={d} />;
  return (
    <section aria-label={d.wizardStepPhotos} className="photos">
      <AdPhotos photos={shown} labels={{ title: d.wizardStepPhotos, previous: d.photoPrevious, next: d.photoNext, close: d.photoClose }} />
    </section>
  );
}
