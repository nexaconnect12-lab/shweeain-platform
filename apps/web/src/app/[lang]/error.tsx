'use client';

import { useParams } from 'next/navigation';
import { dictionary } from '@/i18n/dictionary';
import { DEFAULT_LANG, isLang } from '@/lib/languages';

export default function ErrorPage({ reset }: { error: Error & { digest?: string }; reset: () => void }) {
  const params = useParams<{ lang?: string }>();
  const d = dictionary(isLang(params?.lang) ? params.lang : DEFAULT_LANG);
  return (
    <div className="container narrow" role="alert">
      <h1>{d.errorServerTitle}</h1>
      <p>{d.errorServerMessage}</p>
      <button type="button" className="button" onClick={reset}>
        {d.searchAgain}
      </button>
    </div>
  );
}
