import type { Metadata } from 'next';
import { redirect } from 'next/navigation';
import { CsrfField, Field, NoPermission, PageHeader } from '@/components/ui';
import { keptField } from '@/lib/kept';
import { UUID } from '@/lib/server/actions';
import { currentAdmin, takeKept } from '@/lib/server/session';
import { userText } from '@/lib/strings';

export const metadata: Metadata = { title: userText.lookupTitle };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

export default async function UserLookupPage({ searchParams }: Props) {
  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('users.view')) {
    return <NoPermission />;
  }

  const raw = (await searchParams).id;
  const id = typeof raw === 'string' ? raw.trim() : '';
  const valid = UUID.test(id);
  if (valid) {
    redirect(`/users/${id.toLowerCase()}`);
  }

  const invalid = id !== '' && !valid;
  const search = await takeKept('/users/find');
  return (
    <>
      <PageHeader title={userText.lookupTitle} />
      <form method="get" action="/users" className="filters">
        <Field id="user-id" label={userText.lookupLabel} hint={userText.lookupHint} required>
          <input
            id="user-id"
            name="id"
            type="text"
            required
            defaultValue={id}
            autoComplete="off"
            spellCheck={false}
            size={40}
            aria-describedby={invalid ? 'user-id-hint user-id-error' : 'user-id-hint'}
            aria-invalid={invalid || undefined}
          />
        </Field>
        <button type="submit">{userText.lookupButton}</button>
      </form>
      {invalid ? (
        <p id="user-id-error" className="flash flash-error" role="alert">
          {userText.invalidId}
        </p>
      ) : null}
      <form method="post" action="/users/find" className="filters">
        <CsrfField token={session.csrfToken} />
        <Field id="user-email" label={userText.emailLabel} hint={userText.emailHint} required>
          <input id="user-email" name="email" type="text" inputMode="email" required maxLength={254} autoComplete="off" spellCheck={false} size={40} aria-describedby="user-email-hint" defaultValue={keptField(search, 'email').value} />
        </Field>
        <button type="submit">{userText.emailButton}</button>
      </form>
    </>
  );
}
