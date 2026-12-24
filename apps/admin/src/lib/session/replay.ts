import { sha256 } from '@/lib/crypto';

/**
 * Remembers token IDs (`jti`) for a while so the same token is accepted once only (back-channel logout tokens).
 * Bounded: entries expire after `ttlMs`, and beyond `maxEntries` the oldest is forgotten. In memory, single instance.
 */
export class ReplayGuard {
  private readonly seen = new Map<string, number>();

  constructor(
    private readonly ttlMs: number,
    private readonly maxEntries: number = 10_000,
  ) {}

  get size(): number {
    return this.seen.size;
  }

  /** True the first time an ID is seen within the time window, false for a repeat. */
  firstUse(id: string, now: number): boolean {
    this.sweep(now);
    const key = sha256(id);
    if (this.seen.has(key)) {
      return false;
    }

    while (this.seen.size >= this.maxEntries) {
      const oldest = this.seen.keys().next();
      if (oldest.done) {
        break;
      }

      this.seen.delete(oldest.value);
    }

    this.seen.set(key, now + this.ttlMs);
    return true;
  }

  sweep(now: number): void {
    for (const [key, expiresAt] of this.seen) {
      if (now < expiresAt) {
        break;
      }

      this.seen.delete(key);
    }
  }
}
