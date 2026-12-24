import type { Metadata } from 'next';
import { redirect } from 'next/navigation';
import { Field, NoPermission, PageHeader } from '@/components/ui';
import { UUID } from '@/lib/server/actions';
import { can } from '@/lib/server/session';
import { userText } from '@/lib/strings';

export const metadata: Metadata = { title: userText.lookupTitle };

type Props = { searchParams: Promise<Record<string, string | string[] | undefined>> };

export default async function UserLookupPage({ searchParams }: Props) {
  if (!(await can('users.view'))) {
    return <NoPermission />;
  }

  const raw = (await searchParams).id;
  const id = typeof raw === 'string' ? raw.trim() : '';
  const valid = UUID.test(id);
  if (valid) {
    redirect(`/users/${id.toLowerCase()}`);
  }

  const invalid = id !== '' && !valid;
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
    </>
  );
}
