'use client';

import { useState } from 'react';

/** Shares the page with the system share sheet, or copies its link where there is none. */
export function ShareButton({ url, title, label, copied }: { url: string; title: string; label: string; copied: string }) {
  const [done, setDone] = useState(false);
  async function share() {
    try {
      if (navigator.share) {
        await navigator.share({ url, title });
        return;
      }

      await navigator.clipboard.writeText(url);
      setDone(true);
    } catch {
      // Cancelled or not allowed: nothing to do.
    }
  }

  return (
    <button type="button" className="button secondary" onClick={share}>
      {label}
      <span role="status" className="share-status">
        {done ? ` · ${copied}` : ''}
      </span>
    </button>
  );
}
