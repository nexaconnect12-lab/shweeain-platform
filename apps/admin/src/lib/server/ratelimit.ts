import { isIP } from 'node:net';

/**
 * The request header that carries the TCP peer address. It is written by {@link stampPeerAddress} (installed by
 * src/instrumentation.ts) on every incoming request, replacing any value a client sent; it is trusted only while that
 * hook is installed.
 */
export const PEER_HEADER = 'x-shweeain-peer-address';

const STAMPING = Symbol.for('shweeain.admin.peer-stamping');
type Holder = typeof globalThis & { [STAMPING]?: boolean };

interface PeerRequest {
  headers: Record<string, string | string[] | undefined>;
  socket?: { remoteAddress?: string };
}

interface Emitter {
  emit(event: string | symbol, ...args: unknown[]): boolean;
}

/**
 * Makes every request received by servers of this class carry its TCP peer address in {@link PEER_HEADER}, replacing
 * whatever a client sent. Next.js gives route handlers no access to the socket, and it fills `X-Forwarded-For` only
 * when the client did not send one, so that header cannot tell the peer apart from a forged value.
 */
export function stampPeerAddress(serverPrototype: Emitter): void {
  const holder = globalThis as Holder;
  if (holder[STAMPING]) {
    return;
  }

  const original = serverPrototype.emit;
  serverPrototype.emit = function emit(this: Emitter, event: string | symbol, ...args: unknown[]): boolean {
    if (event === 'request') {
      const request = args[0] as PeerRequest | undefined;
      if (request?.headers) {
        const address = request.socket?.remoteAddress;
        if (address) {
          request.headers[PEER_HEADER] = address;
        } else {
          delete request.headers[PEER_HEADER];
        }
      }
    }

    return original.call(this, event, ...args);
  };
  holder[STAMPING] = true;
}

/** Whether {@link stampPeerAddress} is installed in this process. */
export function peerStampingActive(): boolean {
  return (globalThis as Holder)[STAMPING] === true;
}

/** An address as a rate-limit key: IPv4-mapped IPv6 as IPv4, other IPv6 by /64 (one host usually holds a whole /64). */
export function normaliseAddress(value: string | null | undefined): string | null {
  if (!value) {
    return null;
  }

  let address = value.trim();
  if (address.startsWith('[') && address.includes(']')) {
    address = address.slice(1, address.indexOf(']'));
  }

  const zone = address.indexOf('%');
  if (zone >= 0) {
    address = address.slice(0, zone);
  }

  const mapped = /^::ffff:(\d{1,3}(?:\.\d{1,3}){3})$/i.exec(address);
  if (mapped) {
    address = mapped[1] as string;
  }

  const family = isIP(address);
  if (family === 4) {
    return address;
  }

  if (family !== 6) {
    return null;
  }

  // Expand "::" to find the first four groups.
  const [head = '', tail = ''] = address.toLowerCase().split('::') as [string?, string?];
  const left = head ? head.split(':') : [];
  const right = address.includes('::') ? (tail ? tail.split(':') : []) : [];
  const groups = address.includes('::') ? [...left, ...Array<string>(Math.max(0, 8 - left.length - right.length)).fill('0'), ...right] : left;
  return `${groups
    .slice(0, 4)
    .map((g) => g.replace(/^0+(?=.)/, ''))
    .join(':')}::/64`;
}

/**
 * The client address for rate limiting. With no trusted proxy (`hops` = 0) only the TCP peer counts. Behind `hops`
 * proxies that each append the address they received from to `X-Forwarded-For`, the client is the entry `hops` places
 * from the right (entries further left were written by the client and are ignored). Unknown: one shared key, so an
 * unidentifiable client is still limited.
 */
export function clientAddress(headers: Headers, hops: number): string {
  const peer = peerStampingActive() ? normaliseAddress(headers.get(PEER_HEADER)) : null;
  if (hops > 0) {
    const forwarded = (headers.get('x-forwarded-for') ?? '')
      .split(',')
      .map((v) => v.trim())
      .filter((v) => v !== '');
    if (forwarded.length >= hops) {
      const fromProxy = normaliseAddress(forwarded[forwarded.length - hops]);
      if (fromProxy) {
        return fromProxy;
      }
    }
  }

  return peer ?? 'unknown';
}

/**
 * A fixed-window counter per key (one minute by default). Bounded: at most `maxKeys` keys are tracked; when full,
 * expired windows are removed and any remaining new key shares one overflow window, so a flood of addresses cannot
 * grow memory or escape the limit.
 */
export class RateLimiter {
  private readonly windows = new Map<string, { count: number; resetAt: number }>();

  constructor(
    private readonly limit: number,
    private readonly windowMs: number = 60_000,
    private readonly maxKeys: number = 10_000,
  ) {}

  get size(): number {
    return this.windows.size;
  }

  /** Counts one request; returns the seconds to wait when the key is over its limit, otherwise 0. */
  hit(key: string, now: number): number {
    let id = key;
    if (!this.windows.has(id) && this.windows.size >= this.maxKeys) {
      this.sweep(now);
      if (this.windows.size >= this.maxKeys) {
        id = '__overflow__';
      }
    }

    let window = this.windows.get(id);
    if (!window || now >= window.resetAt) {
      window = { count: 0, resetAt: now + this.windowMs };
      this.windows.set(id, window);
    }

    window.count += 1;
    return window.count > this.limit ? Math.max(1, Math.ceil((window.resetAt - now) / 1000)) : 0;
  }

  sweep(now: number): void {
    for (const [key, window] of this.windows) {
      if (now >= window.resetAt) {
        this.windows.delete(key);
      }
    }
  }
}
