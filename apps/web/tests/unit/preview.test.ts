import sharp from 'sharp';
import { describe, expect, it } from 'vitest';
import { drawPreview, Places } from '@/lib/preview';

const photo = (width: number, height: number) => sharp({ create: { width, height, channels: 3, background: '#ffffff' } }).jpeg().toBuffer();

describe('the picture for shared links', () => {
  it('is a 1200 x 630 JPEG that messengers accept, for any photo shape and for none', async () => {
    for (const cover of [await photo(1600, 900), await photo(300, 1600), null]) {
      const picture = await drawPreview({ brand: 'တို့အိမ်', headline: 'တစ်လလျှင် S$650', detail: 'တစ်ဦးချင်း', line: 'အနီးဆုံး MRT - Serangoon', photo: cover });
      expect(await sharp(picture).metadata()).toMatchObject({ format: 'jpeg', width: 1200, height: 630 });
      expect(picture.length).toBeLessThan(300_000);
    }
  });

  it('draws the text, fits long text and takes markup as text', async () => {
    const base = { brand: 'TohEain', headline: 'S$650 / month' };
    const plain = await drawPreview(base);
    expect(plain.equals(await drawPreview({ ...base, headline: 'S$750 / month' }))).toBe(false);
    const long = await drawPreview({ ...base, headline: '<b>&"'.repeat(60), line: 'x'.repeat(300) });
    expect((await sharp(long).metadata()).width).toBe(1200);
  });
});

describe('places to draw', () => {
  it('runs one at a time in order, turns away who finds no place, and goes on after an error', async () => {
    const places = new Places(1, 2);
    const order: string[] = [];
    let end: () => void = () => {};
    const first = places.run(() => new Promise<string>((resolve, reject) => { end = () => reject(new Error('broken')); void resolve; }));
    const second = places.run(async () => order.push('second'));
    const third = places.run(async () => order.push('third'));
    expect(places.full).toBe(true);
    expect(await places.run(async () => order.push('fourth'))).toBeNull();
    expect(order).toEqual([]);
    end();
    await expect(first).rejects.toThrow('broken');
    await Promise.all([second, third]);
    expect(order).toEqual(['second', 'third']);
    expect(places.full).toBe(false);
    expect(await places.run(async () => 'again')).toBe('again');
  });
});
