import { headers } from 'next/headers';
import { EndedListing } from '@/components/EndedListing';
import { NotFoundView } from '@/components/NotFoundView';
import { getListing } from '@/lib/api';
import { isLang } from '@/lib/languages';

export default async function ListingNotFound() {
  // A not-found page gets no params; the proxy says which address was asked for.
  const [, lang, , id] = ((await headers()).get('x-pathname') ?? '').split('/');
  if (isLang(lang) && id) {
    const result = await getListing(id);
    if (!result.ok && result.error === 'gone') {
      return <EndedListing lang={lang} areaId={result.areaId} />;
    }
  }

  return <NotFoundView listing />;
}
