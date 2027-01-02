// Draws the picture files of the TohEain mark from apps/mobile/assets/icon/app_icon.svg: the icon of older Android
// phones, the tab icon of the sign-in page, the pictures for Google Play and for Google's sign-in page.
// Needs `npm ci` in apps/web (for sharp). Run from the root of the repository: node scripts/brand/make-pictures.mjs
// The iPhone has its own script (scripts/ios/make-icons.swift).
import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';

const sharp = createRequire(path.resolve('apps/web/package.json'))('sharp');
const design = readFileSync('apps/mobile/assets/icon/app_icon.svg', 'utf8');
const homes = design.slice(design.indexOf('<path'), design.lastIndexOf('</svg>'));
const font = path.resolve('apps/mobile/assets/fonts/noto_sans_myanmar/NotoSansMyanmar.ttf');

/** The mark as PNG. `inset` and `radius` are parts of the size; a rounded icon is transparent around its corners. */
async function icon(size, { inset = 0, radius = 0 } = {}) {
  const inner = Math.round(size * (1 - 2 * inset));
  const gap = Math.round((size - inner) / 2);
  const mask = `<svg xmlns="http://www.w3.org/2000/svg" width="${inner}" height="${inner}"><rect width="${inner}" height="${inner}" rx="${inner * radius}"/></svg>`;
  const picture = sharp(Buffer.from(design), { density: 300 }).resize(inner, inner);
  if (radius === 0 && inset === 0) {
    return picture.flatten({ background: '#0A4549' }).png({ compressionLevel: 9 }).toBuffer();
  }

  const rounded = await picture.ensureAlpha().composite([{ input: Buffer.from(mask), blend: 'dest-in' }]).png().toBuffer();
  return sharp(rounded)
    .extend({ top: gap, left: gap, bottom: size - inner - gap, right: size - inner - gap, background: '#0000' })
    .png({ compressionLevel: 9 })
    .toBuffer();
}

for (const [name, size] of Object.entries({ mdpi: 48, hdpi: 72, xhdpi: 96, xxhdpi: 144, xxxhdpi: 192 })) {
  writeFileSync(`apps/mobile/android/app/src/main/res/mipmap-${name}/ic_launcher.png`, await icon(size, { inset: 1 / 24, radius: 2 / 9 }));
}

// An .ico file holding PNG pictures: a header, one entry of 16 bytes for each size, then the pictures.
const sizes = [16, 32, 48];
const pictures = await Promise.all(sizes.map((size) => icon(size, { inset: 0.0001, radius: 2 / 9 })));
const header = Buffer.alloc(6 + 16 * sizes.length);
header.writeUInt16LE(1, 2);
header.writeUInt16LE(sizes.length, 4);
let at = header.length;
sizes.forEach((size, i) => {
  const entry = 6 + 16 * i;
  header.writeUInt8(size, entry);
  header.writeUInt8(size, entry + 1);
  header.writeUInt16LE(1, entry + 4);
  header.writeUInt16LE(32, entry + 6);
  header.writeUInt32LE(pictures[i].length, entry + 8);
  header.writeUInt32LE(at, entry + 12);
  at += pictures[i].length;
});
writeFileSync('infrastructure/keycloak-themes/shweeain/login/resources/img/favicon-2.ico', Buffer.concat([header, ...pictures]));

writeFileSync('docs/store/google-play/icon-512.png', await icon(512));
writeFileSync('docs/store/google-sign-in-logo-120.png', await icon(120));

const text = (words, points, colour, weight) =>
  sharp({ text: { text: `<span size="${points}pt" foreground="${colour}">${words}</span>`, font: `Noto Sans Myanmar ${weight}`, fontfile: font, rgba: true, dpi: 72 } })
    .png()
    .toBuffer();
const green = `<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="500"><defs><linearGradient id="b" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#14757B"/><stop offset="1" stop-color="#0A4549"/></linearGradient></defs><rect width="1024" height="500" fill="url(#b)"/><svg x="110" y="130" width="240" height="240" viewBox="146 144 730 730">${homes}</svg></svg>`;
await sharp(Buffer.from(green))
  .composite([
    { input: await text('TohEain', 78, '#FFFFFF', 'Bold'), left: 410, top: 142 },
    { input: await text('တို့အိမ်', 50, '#F2C14E', 'Bold'), left: 410, top: 222 },
    { input: await text('Rooms for rent in Singapore', 30, '#FFFFFF', 'Regular'), left: 410, top: 330 },
  ])
  .removeAlpha() // Google Play refuses transparency
  .png({ compressionLevel: 9 })
  .toFile('docs/store/google-play/feature-graphic.png');
console.log('Pictures of the mark are drawn.');
