import { describe, expect, it } from 'vitest';
import { adRulesBody, aiSettingsBody } from '@/lib/ad-rules';

const form = {
  revision: '0', listingValidityDays: '30', listingRepostHours: '24', listingReminderDays: '0', listingMaxDrafts: '10', listingMaxPhotos: '12', listingDaysAfterMoveIn: '7', listingMaxDays: '90', listingCheckDays: '0', listingAnswerDays: '7', listingReview: 'flagged', listingReviewFirstAd: 'yes',
  wantedValidityDays: '30', wantedRepostHours: '24', wantedMaxOpenAds: '3', wantedDaysAfterMoveIn: '7', wantedMaxDays: '90', wantedReview: 'all',
};
const read = (fields: Record<string, string>) => (name: string) => fields[name]?.trim() || null;

describe('the AI help form', () => {
  const ai = { revision: '2', aiEnabled: 'yes', aiMonthlyBudgetUsd: '8', aiRequestsPerDay: '3' };

  it('sends every setting; an unticked box means off', () => {
    expect(aiSettingsBody(read(ai))).toEqual({ revision: 2, enabled: true, monthlyBudgetUsd: 8, requestsPerDay: 3 });
    expect(aiSettingsBody(read({ ...ai, aiEnabled: '' })).enabled).toBe(false);
  });

  it('never sends an empty or odd number', () => {
    expect(() => aiSettingsBody(read({ ...ai, aiMonthlyBudgetUsd: '' }))).toThrow('Enter a value for “Budget per month in US$”.');
    expect(() => aiSettingsBody(read({ ...ai, aiRequestsPerDay: '1.5' }))).toThrow('must be a number');
  });
});

describe('the settings form', () => {
  it('sends every rule with the revision it was based on', () => {
    expect(adRulesBody(read(form))).toEqual({
      revision: 0,
      listing: { validityDays: 30, repostHours: 24, reminderDays: 0, maxDrafts: 10, maxPhotos: 12, daysAfterMoveIn: 7, maxDays: 90, checkDays: 0, answerDays: 7, review: 'flagged', reviewFirstAd: true },
      wanted: { validityDays: 30, repostHours: 24, maxOpenAds: 3, daysAfterMoveIn: 7, maxDays: 90, review: 'all' },
    });
    expect(adRulesBody(read({ ...form, listingReviewFirstAd: '' })).listing).toMatchObject({ reviewFirstAd: false });
  });

  it.each([
    [{ listingMaxPhotos: '' }, 'Enter a value for “Photos per ad”.'],
    [{ wantedMaxOpenAds: '2.5' }, '“Open ads per person” must be a number.'],
    [{ listingCheckDays: '' }, 'Enter a value for “Days before we ask again”.'],
    [{ listingReview: 'off' }, 'Enter a value for “Ads a moderator checks”.'],
    [{ revision: '' }, 'The page was too old. Reload it and try again.'],
  ])('refuses %j before calling the API', (change, message) => {
    expect(() => adRulesBody(read({ ...form, ...(change as Record<string, string>) }))).toThrow(message);
  });
});
