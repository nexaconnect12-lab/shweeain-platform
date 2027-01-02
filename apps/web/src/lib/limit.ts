import { dictionary } from '@/i18n/dictionary';
import type { SiteConfig } from './config';
import { isLang, pickLanguage } from './languages';
import { visitorAddress } from './visitor';

const WINDOW_MS = 60_000;

/**
 * Counts requests per key in windows of one minute. All keys share the window, so forgetting them is one step. When
 * `maxKeys` are known, new ones are let through uncounted: memory stays bounded, and a flood from very many addresses
 * (which no limit per address can stop) does not shut out the visitors after it.
 */
export class WindowCounter {
  private readonly counts = new Map<string, number>();
  private resetAt = 0;

  constructor(private readonly maxKeys = 50_000) {}

  /** Counts one request. Returns the seconds to wait when the key is over the limit, otherwise 0. */
  hit(key: string, limit: number, now: number): number {
    if (now >= this.resetAt || now < this.resetAt - WINDOW_MS) {
      this.counts.clear();
      this.resetAt = now + WINDOW_MS;
    }

    const count = (this.counts.get(key) ?? 0) + 1;
    if (count === 1 && this.counts.size >= this.maxKeys) {
      return 0;
    }

    this.counts.set(key, count);
    return count > limit ? Math.max(1, Math.ceil((this.resetAt - now) / 1000)) : 0;
  }
}

/** An IPv6 visitor usually holds a whole /64 network and could change address at will, so the network counts. */
export function visitorKey(address: string): string {
  if (!address.includes(':')) {
    return address;
  }

  const [head = '', tail] = address.toLowerCase().replace(/%.*$/, '').split('::');
  const left = head ? head.split(':') : [];
  const right = tail ? tail.split(':') : [];
  // An IPv4 address at the end takes the place of two groups.
  const missing = 8 - left.length - right.length - (address.includes('.') ? 1 : 0);
  const groups = tail === undefined ? left : [...left, ...Array<string>(Math.max(0, missing)).fill('0'), ...right];
  return `${groups.slice(0, 4).map((g) => g.replace(/^0+(?=.)/, '')).join(':')}::/64`;
}

/**
 * Photos, and what a page asks for by itself (Next.js loads linked pages ahead). One page view makes many of these, so
 * they have a limit of their own; whoever claims to be one gets no further than that limit. Preview pictures are not
 * among them: no page loads one, and drawing one costs far more than reading a photo.
 */
function isBackground(pathname: string, headers: Headers): boolean {
  return !pathname.startsWith('/previews/') && (pathname.startsWith('/photos/') || headers.get('sec-fetch-dest') === 'empty');
}

/** Small and fixed; search engines read "too many requests" for robots.txt as "stay away from the whole site". */
const isFree = (pathname: string) => pathname === '/robots.txt' || pathname.startsWith('/.well-known/');

const counter = new WindowCounter();

type Limits = Pick<SiteConfig, 'trustedProxyHops' | 'pagesPerMinute' | 'backgroundPerMinute'>;

/**
 * The limit per visitor in front of the whole site (K-85): the API's limits do not see pages answered from the cache.
 * Null when the request may go on. Without a trusted proxy visitors are not known, so nothing is limited.
 */
export function overLimit(pathname: string, headers: Headers, config: Limits, now = Date.now()): { wait: number; page: boolean } | null {
  if (config.trustedProxyHops === 0 || isFree(pathname)) {
    return null;
  }

  const background = isBackground(pathname, headers);
  const limit = background ? config.backgroundPerMinute : config.pagesPerMinute;
  if (limit === 0) {
    return null;
  }

  const address = visitorAddress(headers.get('x-forwarded-for'), config.trustedProxyHops);
  const wait = counter.hit(`${background ? 'b' : 'p'} ${address ? visitorKey(address) : 'unknown'}`, limit, now);
  return wait > 0 ? { wait, page: !background } : null;
}

/** The page for a visitor over the limit: fixed text, so that it costs next to nothing. It asks for nothing else. */
export function waitPage(pathname: string, acceptLanguage: string | null, nonce: string): string {
  const first = pathname.split('/')[1];
  const lang = isLang(first) ? first : pickLanguage(acceptLanguage);
  const d = dictionary(lang);
  return `<!DOCTYPE html>
<html lang="${lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>${d.tooManyTitle} · ${d.appTitle}</title>
<style nonce="${nonce}">
:root { color-scheme: light dark; --bg: #f8faf9; --text: #191c1c; --brand: #0f5e63; --on-brand: #fff; }
@media (prefers-color-scheme: dark) { :root { --bg: #101415; --text: #e0e3e3; --brand: #82d3d0; --on-brand: #003739; } }
body { margin: 0; background: var(--bg); color: var(--text); font: 1rem/1.9 system-ui, -apple-system, 'Segoe UI', Roboto, 'Noto Sans Myanmar', 'Myanmar Text', sans-serif; }
main { max-width: 40rem; margin: 0 auto; padding: 2rem 1rem; }
h1 { font-size: 1.6rem; line-height: 1.5; }
a { display: inline-flex; align-items: center; min-height: 44px; padding: 0 1.25rem; border-radius: 999px; background: var(--brand); color: var(--on-brand); font-weight: 600; text-decoration: none; }
a:focus-visible { outline: 3px solid var(--text); outline-offset: 2px; }
</style>
</head>
<body>
<main>
<h1>${d.tooManyTitle}</h1>
<p>${d.tooManyMessage}</p>
<p><a href="">${d.myDataRetry}</a></p>
</main>
</body>
</html>
`;
}
