import type { Metadata } from 'next';
import { CsrfField, ErrorNotice, Field, NoPermission, PageHeader } from '@/components/ui';
import { NUMBER_RULES } from '@/lib/ad-rules';
import type { AdRules, AiSettings } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { aiText, common, masterText, nav, settingsText } from '@/lib/strings';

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

/** AI help with room ads (ADR-0027). */
function AiForm({ ai, token }: { ai: AiSettings; token: string }) {
  const number = (id: string, key: 'monthlyBudgetUsd' | 'requestsPerDay', label: string, hint: string) => (
    <Field id={id} label={label} hint={`${hint} ${settingsText.range(ai.limits[key].min, ai.limits[key].max)}`} required>
      <input id={id} name={id} type="number" min={ai.limits[key].min} max={ai.limits[key].max} step={1} defaultValue={ai[key]} required autoComplete="off" aria-describedby={`${id}-hint`} />
    </Field>
  );
  return (
    <form key={`ai-${ai.revision}`} method="post" action="/settings/ai" className="decision panel">
      <CsrfField token={token} />
      <input type="hidden" name="revision" value={ai.revision} />
      <fieldset>
        <legend>{aiText.title}</legend>
        <p>{aiText.intro}</p>
        <p>{ai.service.sample ? aiText.sample : ai.service.configured ? aiText.model(ai.service.model) : aiText.serviceOff}</p>
        <p>{aiText.usage(ai.thisMonth.requests, ai.thisMonth.costUsd.toFixed(2), ai.monthlyBudgetUsd)}</p>
        <p className="hint">{ai.changedAt ? settingsText.changed(formatDateTime(ai.changedAt), ai.changedBy ?? common.unknown) : aiText.neverChanged}</p>
        <div className="field checkbox">
          <input id="aiEnabled" name="aiEnabled" type="checkbox" value="yes" defaultChecked={ai.enabled} />
          <label htmlFor="aiEnabled">{aiText.enabled}</label>
        </div>
        {number('aiMonthlyBudgetUsd', 'monthlyBudgetUsd', aiText.budget, aiText.budgetHint)}
        {number('aiRequestsPerDay', 'requestsPerDay', aiText.perDay, aiText.perDayHint)}
      </fieldset>
      <div className="actions">
        <button type="submit">{aiText.save}</button>
      </div>
    </form>
  );
}

/** The ad rules administrators can change (ADR-0023), and AI help. */
export default async function SettingsPage() {
  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('settings.manage')) {
    return <NoPermission />;
  }

  let rules: AdRules;
  let ai: AiSettings;
  try {
    [rules, ai] = await Promise.all([adminGet<AdRules>('/admin/v1/settings/ad-rules'), adminGet<AiSettings>('/admin/v1/settings/ai')]);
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
        <p>{settingsText.helpPage}</p>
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
      <AiForm ai={ai} token={session.csrfToken} />
    </>
  );
}
