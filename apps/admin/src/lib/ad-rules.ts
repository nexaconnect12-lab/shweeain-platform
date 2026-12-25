import { ActionInputError } from '@/lib/server/actions';
import { masterText, settingsText } from '@/lib/strings';

/** The number fields of the settings form: form name, part and property in the API, and which limit applies. */
export const NUMBER_RULES = [
  { name: 'listingValidityDays', part: 'listing', key: 'validityDays' },
  { name: 'listingRepostHours', part: 'listing', key: 'repostHours' },
  { name: 'listingReminderDays', part: 'listing', key: 'reminderDays' },
  { name: 'listingMaxDrafts', part: 'listing', key: 'maxDrafts' },
  { name: 'listingMaxPhotos', part: 'listing', key: 'maxPhotos' },
  { name: 'wantedValidityDays', part: 'wanted', key: 'validityDays' },
  { name: 'wantedRepostHours', part: 'wanted', key: 'repostHours' },
  { name: 'wantedMaxOpenAds', part: 'wanted', key: 'maxOpenAds' },
] as const;

type Read = (name: string) => string | null;

/** The API body from the form. An empty or odd value is refused here, never sent as 0. */
export function adRulesBody(read: Read) {
  const revision = read('revision');
  if (revision === null || !/^\d{1,15}$/.test(revision)) {
    throw new ActionInputError(masterText.reload);
  }

  const parts: Record<'listing' | 'wanted', Record<string, unknown>> = { listing: { reviewFirstAd: read('listingReviewFirstAd') === 'yes' }, wanted: {} };
  for (const { name, part, key } of NUMBER_RULES) {
    const label = settingsText.fields[name];
    const value = read(name);
    if (value === null) {
      throw new ActionInputError(masterText.fieldRequired(label));
    }

    if (!/^\d{1,4}$/.test(value)) {
      throw new ActionInputError(masterText.numberInvalid(label));
    }

    parts[part][key] = Number(value);
  }

  for (const part of ['listing', 'wanted'] as const) {
    const review = read(`${part}Review`);
    if (review !== 'flagged' && review !== 'all') {
      throw new ActionInputError(masterText.fieldRequired(settingsText.review));
    }

    parts[part].review = review;
  }

  return { revision: Number(revision), ...parts };
}
