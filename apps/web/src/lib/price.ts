import { PRICE_BASES } from './search-params';

/**
 * A price the site may show: monthly, with a known basis and a readable amount. Anything else is not shown, as in
 * the app (K-75): a price always carries its basis, and the site never guesses one.
 */
export function showablePrice(price: { amount: number | string; basis: string; period: string } | null | undefined): boolean {
  if (!price || price.period !== 'monthly' || !(PRICE_BASES as readonly string[]).includes(price.basis)) {
    return false;
  }

  const n = typeof price.amount === 'string' ? Number(price.amount) : price.amount;
  return typeof price.amount !== 'string' || price.amount.trim() !== '' ? Number.isFinite(n) && n >= 0 : false;
}

export function showableItems<T extends { price: { amount: number | string; basis: string; period: string } }>(items: readonly T[]): T[] {
  return items.filter((i) => showablePrice(i.price));
}
