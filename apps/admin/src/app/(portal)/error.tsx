'use client';

import { common } from '@/lib/strings';

/** Unexpected failures while rendering a page. No details are shown (they stay in the server log). */
export default function PortalError({ reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return (
    <div role="alert">
      <h1>{common.errorTitle}</h1>
      <p>
        <button type="button" onClick={() => reset()}>
          {common.tryAgain}
        </button>
      </p>
    </div>
  );
}
