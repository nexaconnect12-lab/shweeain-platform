import { ActionInputError } from '@/lib/server/actions';
import { aiText, masterText, settingsText } from '@/lib/strings';

/** The number fields of the settings form: form name, part and property in the API, and which limit applies. */
export const NUMBER_RULES = [
  { name: 'listingValidityDays', part: 'listing', key: 'validityDays' },
  { name: 'listingDaysAfterMoveIn', part: 'listing', key: 'daysAfterMoveIn' },
  { name: 'listingMaxDays', part: 'listing', key: 'maxDays' },
  { name: 'listingCheckDays', part: 'listing', key: 'checkDays' },
  { name: 'listingAnswerDays', part: 'listing', key: 'answerDays' },
  { name: 'listingRepostHours', part: 'listing', key: 'repostHours' },
  { name: 'listingReminderDays', part: 'listing', key: 'reminderDays' },
  { name: 'listingMaxDrafts', part: 'listing', key: 'maxDrafts' },
  { name: 'listingMaxPhotos', part: 'listing', key: 'maxPhotos' },
  { name: 'wantedValidityDays', part: 'wanted', key: 'validityDays' },
  { name: 'wantedDaysAfterMoveIn', part: 'wanted', key: 'daysAfterMoveIn' },
  { name: 'wantedMaxDays', part: 'wanted', key: 'maxDays' },
  { name: 'wantedRepostHours', part: 'wanted', key: 'repostHours' },
  { name: 'wantedMaxOpenAds', part: 'wanted', key: 'maxOpenAds' },
] as const;

type Read = (name: string) => string | null;

/** The API body from the form. An empty or odd value is refused here, never sent as 0. */
export function adRulesBody(read: Read) {
  const revision = revisionOf(read);
  const parts: Record<'listing' | 'wanted', Record<string, unknown>> = { listing: { reviewFirstAd: read('listingReviewFirstAd') === 'yes' }, wanted: {} };
  for (const { name, part, key } of NUMBER_RULES) {
    parts[part][key] = numberOf(read, name, settingsText.fields[name]);
  }

  for (const part of ['listing', 'wanted'] as const) {
    const review = read(`${part}Review`);
    if (review !== 'flagged' && review !== 'all') {
      throw new ActionInputError(masterText.fieldRequired(settingsText.review));
    }

    parts[part].review = review;
  }

  return { revision, ...parts };
}

/** The AI help form (ADR-0027), read as strictly. */
export function aiSettingsBody(read: Read) {
  return {
    revision: revisionOf(read),
    enabled: read('aiEnabled') === 'yes',
    monthlyBudgetUsd: numberOf(read, 'aiMonthlyBudgetUsd', aiText.budget),
    requestsPerDay: numberOf(read, 'aiRequestsPerDay', aiText.perDay),
  };
}

function revisionOf(read: Read): number {
  const revision = read('revision');
  if (revision === null || !/^\d{1,15}$/.test(revision)) {
    throw new ActionInputError(masterText.reload);
  }

  return Number(revision);
}

function numberOf(read: Read, name: string, label: string): number {
  const value = read(name);
  if (value === null) {
    throw new ActionInputError(masterText.fieldRequired(label));
  }

  if (!/^\d{1,4}$/.test(value)) {
    throw new ActionInputError(masterText.numberInvalid(label));
  }

  return Number(value);
}
