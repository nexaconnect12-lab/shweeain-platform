import type { FeedbackTexts } from '@/i18n/feedback';

/** As Core.Api's Feedback section. */
export const MAX_FEEDBACK_TEXT = 2000;
export const MAX_SCREENSHOT_BYTES = 8 * 1024 * 1024;

export const FEEDBACK_TOPICS = ['problem', 'idea', 'other'] as const;

/** What the form says for an error code of the API (or of the route in between). */
export function feedbackError(code: string | undefined): keyof FeedbackTexts {
  switch (code) {
    case 'incomplete':
    case 'feedback.text_required':
      return 'errorIncomplete';
    case 'feedback.text_too_long':
      return 'errorTooLong';
    case 'feedback.text_invalid_characters':
      return 'errorCharacters';
    case 'feedback.email_invalid':
    case 'feedback.email_too_long':
    case 'feedback.email_invalid_characters':
      return 'errorEmail';
    case 'media.unsupported_image':
      return 'errorImage';
    case 'media.image_too_large':
    case 'media.image_too_small':
    case 'feedback.screenshot_too_large':
      return 'errorImageSize';
    case 'feedback.screenshot_limit':
      return 'errorNoScreenshots';
    case 'feedback.daily_limit':
      return 'errorLimit';
    case 'rate_limited':
      return 'errorWait';
    default:
      return 'errorFailed';
  }
}
