// Turns the raw pictures into what Google Play takes: 24-bit PNG without transparency, 9:16, one folder per language.
import { createRequire } from 'node:module';
import { readdirSync } from 'node:fs';
import { join } from 'node:path';

const sharp = createRequire(new URL('../../apps/web/package.json', import.meta.url))('sharp');
const [from, to] = process.argv.slice(2);
const files = readdirSync(from).filter((f) => /-(en|my)\.png$/.test(f));
await Promise.all(files.map(async (file) => {
  const [, name, language] = file.match(/^(.*)-(en|my)\.png$/);
  const target = join(to, language, `${name}.png`);
  await sharp(join(from, file)).flatten({ background: '#ffffff' }).removeAlpha().png({ compressionLevel: 9 }).toFile(target);
  const { width, height, channels, hasAlpha } = await sharp(target).metadata();
  if (width !== 1080 || height !== 1920 || channels !== 3 || hasAlpha) throw new Error(`${target}: ${width} x ${height}, ${channels} channels`);
}));
if (files.length !== 14) throw new Error(`14 pictures expected, ${files.length} found`);
console.log(`${files.length} pictures of 1080 x 1920 in ${to}`);
