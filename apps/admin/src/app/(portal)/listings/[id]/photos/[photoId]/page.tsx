import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { AppLink as Link } from '@/components/AppLink';
import { CodeSelect, CsrfField, ErrorNotice, NoPermission, NoteField, PageHeader } from '@/components/ui';
import { isApiError } from '@/lib/api/client';
import type { ListingModeration } from '@/lib/api/types';
import { UUID } from '@/lib/server/actions';
import { adminGet, currentAdmin, takeKept } from '@/lib/server/session';
import { common, MODERATION_REASONS, moderationText } from '@/lib/strings';

export const metadata: Metadata = { title: moderationText.photoRemoveTitle };

type Props = { params: Promise<{ id: string; photoId: string }> };

/** The confirmation step before one photo is taken out of an ad: the photo itself, a reason and a note. */
export default async function RemovePhotoPage({ params }: Props) {
  const { id, photoId } = await params;
  if (!UUID.test(id) || !UUID.test(photoId)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('listing.moderate')) {
    return <NoPermission />;
  }

  let view: ListingModeration;
  try {
    view = await adminGet<ListingModeration>(`/admin/v1/listings/${id}`);
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      notFound();
    }

    return (
      <>
        <PageHeader title={moderationText.photoRemoveTitle} />
        <ErrorNotice error={error} />
      </>
    );
  }

  const photos = view.listing.photos;
  const index = photos.findIndex((p) => p.id === photoId);
  if (index < 0) {
    notFound();
  }

  const action = `/listings/${id}/photos/${photoId}/remove`;
  const kept = await takeKept(action);
  return (
    <>
      <PageHeader title={moderationText.photoRemoveTitle}>
        <p>{view.listing.title.en ?? view.listing.title.my ?? id}</p>
      </PageHeader>
      <form method="post" action={action} className="decision panel">
        <div className="photos">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src={`/photos/${photoId}/medium`} alt={moderationText.photoAlt(index + 1, photos.length)} />
        </div>
        <p>{moderationText.photoRemoveBody}</p>
        <CsrfField token={session.csrfToken} />
        <CodeSelect id="photo-reason" name="reason" text={common.reason} codes={MODERATION_REASONS} group="moderationReason" kept={kept} />
        <NoteField id="photo-note" kept={kept} />
        <div className="actions">
          <button type="submit" className="button-danger">
            {moderationText.photoRemove}
          </button>
          <Link href={`/listings/${id}`}>{common.back}</Link>
        </div>
      </form>
    </>
  );
}
