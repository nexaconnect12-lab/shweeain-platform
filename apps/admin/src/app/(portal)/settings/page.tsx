import type { Metadata } from 'next';
import { CsrfField, describedBy, ErrorNotice, Field, NoPermission, PageHeader, Typed } from '@/components/ui';
import { NUMBER_RULES } from '@/lib/ad-rules';
import type { AdRules, AiSettings } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { adminGet, currentAdmin, takeKept } from '@/lib/server/session';
import { keptBox, keptField, keptRevision, type KeptForm } from '@/lib/kept';
import { aiText, common, masterText, nav, settingsText } from '@/lib/strings';

export const metadata: Metadata = { title: nav.settings };

function Review({ id, stored, kept }: { id: string; stored: string; kept: KeptForm | null }) {
  const known = stored in settingsText.reviews;
  const { value, typed } = keptField(kept, id, stored);
  const said = typed === null ? null : ((settingsText.reviews as Record<string, string>)[typed] ?? common.none);
  return (
    <Field id={id} label={settingsText.review} hint={known ? settingsText.reviewHint : settingsText.reviewOff} typed={said} required>
      <select id={id} name={id} defaultValue={value in settingsText.reviews ? value : ''} required aria-describedby={describedBy(id, 'hint', said)}>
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

/** What the refused form said at a checkbox, in words. */
const ticked = (typed: boolean | null) => (typed === null ? null : typed ? common.ticked : common.notTicked);

/** AI help with room ads (ADR-0027). */
function AiForm({ ai, token, kept }: { ai: AiSettings; token: string; kept: KeptForm | null }) {
  const enabled = keptBox(kept, 'aiEnabled', ai.enabled);
  const number = (id: string, key: 'monthlyBudgetUsd' | 'requestsPerDay', label: string, hint: string) => {
    const { value, typed } = keptField(kept, id, ai[key]);
    return (
      <Field id={id} label={label} hint={`${hint} ${settingsText.range(ai.limits[key].min, ai.limits[key].max)}`} typed={typed} required>
        <input id={id} name={id} type="number" min={ai.limits[key].min} max={ai.limits[key].max} step={1} defaultValue={value} required autoComplete="off" aria-describedby={describedBy(id, 'hint', typed)} />
      </Field>
    );
  };
  return (
    <form key={`ai-${ai.revision}`} method="post" action="/settings/ai" className="decision panel">
      <CsrfField token={token} />
      <input type="hidden" name="revision" value={keptRevision(kept, ai.revision)} />
      <fieldset>
        <legend>{aiText.title}</legend>
        <p>{aiText.intro}</p>
        <p>{ai.service.sample ? aiText.sample : ai.service.configured ? aiText.model(ai.service.model) : aiText.serviceOff}</p>
        <p>{aiText.usage(ai.thisMonth.requests, ai.thisMonth.costUsd.toFixed(2), ai.monthlyBudgetUsd)}</p>
        <p className="hint">{ai.changedAt ? settingsText.changed(formatDateTime(ai.changedAt), ai.changedBy ?? common.unknown) : aiText.neverChanged}</p>
        <div className="field checkbox">
          <input id="aiEnabled" name="aiEnabled" type="checkbox" value="yes" defaultChecked={enabled.checked} aria-describedby={describedBy('aiEnabled', null, ticked(enabled.typed))} />
          <label htmlFor="aiEnabled">{aiText.enabled}</label>
        </div>
        <Typed id="aiEnabled" text={ticked(enabled.typed)} />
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

  const kept = await takeKept('/settings/save');
  const keptAi = await takeKept('/settings/ai');
  const firstAd = keptBox(kept, 'listingReviewFirstAd', rules.listing.reviewFirstAd);
  const numbers = (part: 'listing' | 'wanted') =>
    NUMBER_RULES.filter((r) => r.part === part).map(({ name, key }) => {
      const limit = rules.limits[key];
      const { value, typed } = keptField(kept, name, Number(rules[part][key]));
      return (
        <Field key={name} id={name} label={settingsText.fields[name]} hint={`${settingsText.hints[name]} ${settingsText.range(limit.min, limit.max)}`} typed={typed} required>
          <input id={name} name={name} type="number" min={limit.min} max={limit.max} step={1} defaultValue={value} required autoComplete="off" aria-describedby={describedBy(name, 'hint', typed)} />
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
        <input type="hidden" name="revision" value={keptRevision(kept, rules.revision)} />
        <fieldset>
          <legend>{settingsText.listing}</legend>
          {numbers('listing')}
          <Review id="listingReview" stored={rules.listing.review} kept={kept} />
          <div className="field checkbox">
            <input id="listingReviewFirstAd" name="listingReviewFirstAd" type="checkbox" value="yes" defaultChecked={firstAd.checked} aria-describedby={describedBy('listingReviewFirstAd', null, ticked(firstAd.typed))} />
            <label htmlFor="listingReviewFirstAd">{settingsText.reviewFirstAd}</label>
          </div>
          <Typed id="listingReviewFirstAd" text={ticked(firstAd.typed)} />
        </fieldset>
        <fieldset>
          <legend>{settingsText.wanted}</legend>
          {numbers('wanted')}
          <Review id="wantedReview" stored={rules.wanted.review} kept={kept} />
        </fieldset>
        <div className="actions">
          <button type="submit">{masterText.save}</button>
        </div>
      </form>
      <AiForm ai={ai} token={session.csrfToken} kept={keptAi} />
    </>
  );
}
