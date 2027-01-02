import { type Dictionary, format } from '@/i18n/dictionary';
import { localized } from '@/lib/format';
import * as L from '@/lib/labels';
import type { Lang } from '@/lib/languages';
import type { SearchItem } from '@/lib/types';
import { LineDot } from './LineDot';

/** "Nearest MRT: … · about 400 m", on the cards and on the ad's page; without the distance when the ad names only the town. */
export function NearestStation({ station, lang, d }: { station: NonNullable<SearchItem['nearestStation']>; lang: Lang; d: Dictionary }) {
  return (
    <p className="station">
      {station.lineColours.map((c, i) => (
        <LineDot key={i} colour={c} />
      ))}{' '}
      {format(d.nearestStation, { station: localized(station.name, lang) ?? station.codes.join(' / ') })}
      {typeof station.distanceM === 'number' && ` · ${L.distance(d, station.distanceM)}`}
    </p>
  );
}
