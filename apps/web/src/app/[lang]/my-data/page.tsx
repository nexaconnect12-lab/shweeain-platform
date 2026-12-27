import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { MyData } from '@/components/MyData';
import { dictionary, format } from '@/i18n/dictionary';
import { readConfig } from '@/lib/config';
import { isLang } from '@/lib/languages';

type Props = { params: Promise<{ lang: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { lang } = await params;
  return isLang(lang) ? { title: dictionary(lang).myDataTitle, robots: { index: false, follow: false } } : {};
}

/** Where the link in the e-mail to a suspended account leads: download or delete the data (ADR-0032). Linked from nowhere. */
export default async function MyDataPage({ params }: Props) {
  const { lang } = await params;
  if (!isLang(lang)) notFound();
  const d = dictionary(lang);
  const config = readConfig();
  return (
    <div className="container">
      <h1>{d.myDataTitle}</h1>
      <MyData
        lang={lang}
        text={{
          loading: d.myDataLoading,
          invalid: d.myDataInvalid,
          failed: d.myDataFailed,
          retry: d.myDataRetry,
          until: d.myDataUntil,
          downloadTitle: d.myDataDownloadTitle,
          downloadText: d.myDataDownloadText,
          download: d.myDataDownload,
          downloading: d.myDataDownloading,
          downloaded: d.myDataDownloaded,
          downloadLimit: d.myDataDownloadLimit,
          deleteTitle: d.myDataDeleteTitle,
          deleteText: format(d.myDataDeleteText, { days: config.deletionGraceDays, max: config.deletionMaxDays }),
          delete: d.myDataDelete,
          deleteConfirm: d.myDataDeleteConfirm,
          back: d.myDataBack,
          planned: d.myDataPlanned,
          keep: d.myDataKeep,
          kept: d.myDataKept,
          inProgress: d.myDataInProgress,
        }}
      />
    </div>
  );
}
