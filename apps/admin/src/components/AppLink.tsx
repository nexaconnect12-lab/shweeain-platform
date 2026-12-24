import type { AnchorHTMLAttributes } from 'react';

/**
 * A plain link (full page load). The portal does not prefetch or navigate client-side: a prefetch would call the admin
 * API (and record "viewed" audit entries) for pages nobody opened, and full loads keep the header and messages current.
 */
export function AppLink({ href, ...rest }: AnchorHTMLAttributes<HTMLAnchorElement> & { href: string }) {
  return <a href={href} {...rest} />;
}
