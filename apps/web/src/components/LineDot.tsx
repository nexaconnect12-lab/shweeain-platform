import { safeColour } from '@/lib/format';

/** A line's colour as a small dot. An SVG fill, not a style attribute, so the CSP needs no 'unsafe-inline'. */
export function LineDot({ colour }: { colour: string | null | undefined }) {
  const fill = safeColour(colour);
  return (
    <svg className="line-dot" width="12" height="12" viewBox="0 0 12 12" aria-hidden="true" focusable="false">
      <circle cx="6" cy="6" r="6" fill={fill ?? 'currentColor'} />
    </svg>
  );
}
