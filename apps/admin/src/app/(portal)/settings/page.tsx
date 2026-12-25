import type { Metadata } from 'next';
import { CsrfField, ErrorNotice, Field, NoPermission, PageHeader } from '@/components/ui';
import { NUMBER_RULES } from '@/lib/ad-rules';
import type { AdRules } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, masterText, nav, settingsText } from '@/lib/strings';

export const metadata: Metadata = { title: nav.settings };

function Review({ id, value }: { id: string; value: string }) {
  const known = value in settingsText.reviews;
  return (
    <Field id={id} label={settingsText.review} hint={known ? settingsText.reviewHint : settingsText.reviewOff} required>
      <select id={id} name={id} defaultValue={known ? value : ''} required aria-describedby={`${id}-hint`}>
        {known ? null : (
          <option value="" disabled>
            {common.chooseOne}
          </option>
        )}
        {Object.entries(settingsText.reviews).map(([code, text]) => (
          <option key={code} value={code}>
            {text}
          </option>
        ))}
      </select>
    </Field>
  );
}

/** The ad rules administrators can change (ADR-0023). */
export default async function SettingsPage() {
  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('settings.manage')) {
    return <NoPermission />;
  }

  let rules: AdRules;
  try {
    rules = await adminGet<AdRules>('/admin/v1/settings/ad-rules');
  } catch (error) {
    return <ErrorNotice error={error} />;
  }

  const numbers = (part: 'listing' | 'wanted') =>
    NUMBER_RULES.filter((r) => r.part === part).map(({ name, key }) => {
      const limit = rules.limits[key];
      return (
        <Field key={name} id={name} label={settingsText.fields[name]} hint={`${settingsText.hints[name]} ${settingsText.range(limit.min, limit.max)}`} required>
          <input id={name} name={name} type="number" min={limit.min} max={limit.max} step={1} defaultValue={Number(rules[part][key])} required autoComplete="off" aria-describedby={`${name}-hint`} />
        </Field>
      );
    });

  return (
    <>
      <PageHeader title={nav.settings}>
        <p>{settingsText.intro}</p>
        <p className="hint">{rules.changedAt ? settingsText.changed(formatDateTime(rules.changedAt), rules.changedBy ?? common.unknown) : settingsText.neverChanged}</p>
      </PageHeader>
      {/* A new revision remounts the form, so it shows the saved values. */}
      <form key={rules.revision} method="post" action="/settings/save" className="decision panel">
        <CsrfField token={session.csrfToken} />
        <input type="hidden" name="revision" value={rules.revision} />
        <fieldset>
          <legend>{settingsText.listing}</legend>
          {numbers('listing')}
          <Review id="listingReview" value={rules.listing.review} />
          <div className="field checkbox">
            <input id="listingReviewFirstAd" name="listingReviewFirstAd" type="checkbox" value="yes" defaultChecked={rules.listing.reviewFirstAd} />
            <label htmlFor="listingReviewFirstAd">{settingsText.reviewFirstAd}</label>
          </div>
        </fieldset>
        <fieldset>
          <legend>{settingsText.wanted}</legend>
          {numbers('wanted')}
          <Review id="wantedReview" value={rules.wanted.review} />
        </fieldset>
        <div className="actions">
          <button type="submit">{masterText.save}</button>
        </div>
      </form>
    </>
  );
}
