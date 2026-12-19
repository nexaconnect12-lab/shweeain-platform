/**
 * A small in-memory cache for API answers on the web server: a hard expiry (never served stale), a bounded number of
 * entries (least recently used dropped first), and concurrent requests for one key share one call. Replaces the
 * Next.js fetch cache, which serves stale entries while revalidating and keeps the last 200 when the API starts
 * answering 404 or 410, so a removed listing would stay on the site (FR-WEB-03, T-53).
 */
export class TtlCache {
  private readonly entries = new Map<string, { expires: number; value: Promise<unknown> }>();

  constructor(
    private readonly maxEntries: number,
    private readonly now: () => number = Date.now,
  ) {}

  get size(): number {
    return this.entries.size;
  }

  /** `keep` decides whether a finished answer stays cached; anything else is dropped as soon as it settles. */
  get<T>(key: string, seconds: number, load: () => Promise<T>, keep: (value: T) => boolean): Promise<T> {
    if (seconds <= 0 || this.maxEntries <= 0) {
      return load();
    }

    const now = this.now();
    const hit = this.entries.get(key);
    if (hit && hit.expires > now) {
      this.entries.delete(key);
      this.entries.set(key, hit);
      return hit.value as Promise<T>;
    }

    const value = load();
    const entry = { expires: now + seconds * 1000, value };
    this.entries.delete(key);
    this.entries.set(key, entry);
    while (this.entries.size > this.maxEntries) {
      this.entries.delete(this.entries.keys().next().value!);
    }

    value.then(
      (result) => {
        if (!keep(result) && this.entries.get(key) === entry) this.entries.delete(key);
      },
      () => {
        if (this.entries.get(key) === entry) this.entries.delete(key);
      },
    );
    return value;
  }
}
