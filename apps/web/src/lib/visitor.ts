import { isIP } from 'node:net';
import { headers } from 'next/headers';
import { readConfig } from './config';

/**
 * The visitor's address from `X-Forwarded-For`. Each of the `hops` proxies in front of the site adds the address it was
 * called from at the end, so the visitor is `hops` places from the right; anything further left was written by the
 * visitor and is ignored. Null without a proxy to trust, or when the entry is not an address.
 */
export function visitorAddress(forwardedFor: string | null, hops: number): string | null {
  if (hops <= 0) {
    return null;
  }

  const entries = (forwardedFor ?? '').split(',').map((v) => v.trim());
  const address = (entries[entries.length - hops] ?? '').replace(/^::ffff:(?=\d+\.)/i, '');
  return isIP(address) === 0 ? null : address;
}

/**
 * The header that tells the API which visitor a call is for, so that its limits count each visitor, not the whole site
 * (K-85). The API believes it only from its own network (`Proxy:TrustedNetworks`). Empty when the visitor is not known:
 * the call then counts for the website, as before.
 */
export async function visitorHeaders(): Promise<Record<string, string>> {
  const { trustedProxyHops } = readConfig();
  if (trustedProxyHops === 0) {
    return {};
  }

  const address = visitorAddress((await headers()).get('x-forwarded-for'), trustedProxyHops);
  return address ? { 'X-Forwarded-For': address } : {};
}
