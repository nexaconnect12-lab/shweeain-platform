import sharp from 'sharp';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { GET } from '@/app/photos/[id]/[variant]/route';
import { PhotoMemory } from '@/lib/card-photo';
import { cardPhotos, photoCacheControl, photoPath } from '@/lib/photos';

const ID = '00000000-0000-7000-8000-0000000ff001';
const jpeg = (headers: Record<string, string> = {}) => new Response(new Uint8Array([0xff, 0xd8, 0xff]), { headers: { 'Content-Type': 'image/jpeg', ...headers } });

describe('photo addresses and caching', () => {
  it('builds an address only from a real ID', () => {
    expect(photoPath(ID.toUpperCase(), 'thumb')).toBe(`/photos/${ID}/thumb`);
    for (const id of [null, undefined, '', '../x', `${ID}/..`]) expect(photoPath(id, 'thumb')).toBeNull();
  });

  it('gives a card every photo once, or only the cover from an older search service', () => {
    const other = ID.replace(/1$/, '2');
    const path = (id: string) => `/photos/${id}/card`;
    expect(cardPhotos({ coverPhotoId: ID, photoIds: [ID, other, ID, 'x'] })).toEqual([path(ID), path(other)]);
    for (const photoIds of [undefined, []]) expect(cardPhotos({ coverPhotoId: ID, photoIds })).toEqual([path(ID)]);
    expect(cardPhotos({ coverPhotoId: null })).toEqual([]);
  });

  it('keeps public photos five minutes at most and nothing else', () => {
    expect(photoCacheControl('public, max-age=60')).toBe('public, max-age=60');
    expect(photoCacheControl('public, max-age=86400')).toBe('public, max-age=300');
    for (const value of [null, '', 'public', 'private, no-store', 'private, max-age=60', 'public, no-store, max-age=60']) expect(photoCacheControl(value)).toBe('no-store');
  });
});

describe('GET /photos/{id}/{variant}', () => {
  let answer: () => Response;
  let calls: { url: string; headers: Headers }[];
  const get = (id = ID, variant = 'medium', accept = '*/*') =>
    GET(new Request('http://localhost:3000/photos', { headers: { Accept: accept, Cookie: 'a=b', Authorization: 'Bearer x' } }), { params: Promise.resolve({ id, variant }) });

  beforeEach(() => {
    calls = [];
    answer = () => jpeg({ 'Cache-Control': 'public, max-age=300', 'Set-Cookie': 'x=1' });
    vi.stubEnv('SHWEEAIN_API_URL', 'http://api.test');
    vi.stubGlobal('fetch', async (url: string, init: RequestInit) => {
      calls.push({ url, headers: new Headers(init.headers) });
      return answer();
    });
  });

  afterEach(() => {
    vi.unstubAllEnvs();
    vi.unstubAllGlobals();
  });

  it('asks the API as the public and passes only the photo on', async () => {
    const response = await get();
    expect(response.status).toBe(200);
    expect(response.headers.get('cache-control')).toBe('public, max-age=300');
    expect(response.headers.get('set-cookie')).toBeNull();
    expect((await response.arrayBuffer()).byteLength).toBe(3);
    expect(calls.map((c) => c.url)).toEqual([`http://api.test/media/v1/photos/${ID}/medium`]);
    expect(calls[0]!.headers.has('authorization') || calls[0]!.headers.has('cookie')).toBe(false);
  });

  it('gives a card the medium photo as WebP where the browser takes it, converted once', async () => {
    const photo = await sharp({ create: { width: 800, height: 600, channels: 3, noise: { type: 'gaussian', mean: 128, sigma: 20 }, background: '#888' } }).jpeg({ quality: 82 }).toBuffer();
    answer = () => new Response(new Uint8Array(photo), { headers: { 'Content-Type': 'image/jpeg', 'Cache-Control': 'public, max-age=300' } });
    const other = ID.replace(/1$/, '7');
    const accept = 'image/avif,image/webp,*/*;q=0.8';
    const [first, again] = [await get(other, 'card', accept), await get(other, 'card', accept)];
    expect(first.headers.get('content-type')).toBe('image/webp');
    expect(first.headers.get('vary')).toBe('Accept');
    expect(first.headers.get('cache-control')).toBe('public, max-age=300');
    const body = Buffer.from(await first.arrayBuffer());
    expect(body.length).toBeLessThan(photo.length);
    expect(await sharp(body).metadata()).toMatchObject({ format: 'webp', width: 800, height: 600 });
    expect(Buffer.from(await again.arrayBuffer()).equals(body)).toBe(true);
    // The API is asked every time, so a removed ad's photo is gone at once.
    expect(calls.map((c) => c.url)).toEqual(Array(2).fill(`http://api.test/media/v1/photos/${other}/medium`));
    answer = () => new Response('{}', { status: 404 });
    expect((await get(other, 'card', accept)).status).toBe(404);
  });

  it('sends the JPEG when the browser takes no WebP or the photo cannot be converted', async () => {
    for (const accept of ['*/*', 'image/webp']) {
      const response = await get(ID, 'card', accept);
      expect(response.headers.get('content-type')).toBe('image/jpeg');
      expect(response.headers.get('vary')).toBe('Accept');
      expect((await response.arrayBuffer()).byteLength).toBe(3);
    }
  });

  it('keeps the photos used last, up to a number of bytes', () => {
    const memory = new PhotoMemory(100);
    memory.set('a', Buffer.alloc(40));
    memory.set('b', Buffer.alloc(40));
    memory.set('a', Buffer.alloc(50));
    memory.get('b');
    memory.set('c', Buffer.alloc(40));
    expect(['a', 'b', 'c'].map((id) => memory.get(id)?.length)).toEqual([undefined, 40, 40]);
  });

  it('refuses unknown sizes and IDs without a call', async () => {
    expect((await get(ID, 'original')).status).toBe(404);
    expect((await get('../../admin/v1/me')).status).toBe(404);
    expect(calls).toEqual([]);
  });

  it('refuses other types and hides API errors, never cached', async () => {
    const cases: [() => Response, number][] = [
      [() => new Response('<script>1</script>', { headers: { 'Content-Type': 'text/html' } }), 502],
      [() => new Response('{}', { status: 404 }), 404],
      [() => new Response('{}', { status: 410 }), 404],
      [() => new Response('{}', { status: 429 }), 429],
      [() => new Response('{}', { status: 500 }), 502],
      [() => { throw new TypeError('network'); }, 502],
    ];
    for (const [upstream, status] of cases) {
      answer = upstream;
      const response = await get();
      expect(response.status).toBe(status);
      expect(response.headers.get('cache-control')).toBe('no-store');
      expect(await response.text()).toBe('');
    }

    vi.stubEnv('SHWEEAIN_API_URL', '');
    expect((await get()).status).toBe(503);
  });
});
