// Packs a TrueType font as WOFF2 (https://www.w3.org/TR/WOFF2/) with Node's own Brotli, without the optional glyph
// transform. In a variable font, the outlines' variations that this site never draws are left out: anything but the
// normal width, and weights below regular. Regular to black look exactly as with the original file.
//   node scripts/pack-font.mjs ../mobile/assets/fonts/noto_sans_myanmar/NotoSansMyanmar.ttf src/app/fonts/NotoSansMyanmar.woff2
import { readFileSync, writeFileSync } from 'node:fs';
import { brotliCompressSync, constants } from 'node:zlib';

// The "known table tags" of the specification, in index order.
const KNOWN = ['cmap', 'head', 'hhea', 'hmtx', 'maxp', 'name', 'OS/2', 'post', 'cvt ', 'fpgm', 'glyf', 'loca', 'prep', 'CFF ', 'VORG', 'EBDT', 'EBLC', 'gasp', 'hdmx', 'kern', 'LTSH', 'PCLT', 'VDMX', 'vhea', 'vmtx', 'BASE', 'GDEF', 'GPOS', 'GSUB', 'EBSC', 'JSTF', 'MATH', 'CBDT', 'CBLC', 'COLR', 'CPAL', 'SVG ', 'sbix', 'acnt', 'avar', 'bdat', 'bloc', 'bsln', 'cvar', 'fdsc', 'feat', 'fmtx', 'fvar', 'gvar', 'hsty', 'just', 'lcar', 'mort', 'morx', 'opbd', 'prop', 'trak', 'Zapf', 'Silf', 'Glat', 'Gloc', 'Feat', 'Sill'];
const ARBITRARY = 63;
const NULL_TRANSFORM = 3 << 6; // for glyf and loca, version 3 means "not transformed"; for other tables it is 0

function base128(value) {
  const bytes = [value & 0x7f];
  for (let rest = Math.floor(value / 128); rest > 0; rest = Math.floor(rest / 128)) {
    bytes.unshift((rest & 0x7f) | 0x80);
  }
  return Buffer.from(bytes);
}

function axisTags(fvar) {
  const first = fvar.readUInt16BE(4);
  const size = fvar.readUInt16BE(10);
  return Array.from({ length: fvar.readUInt16BE(8) }, (_, i) => fvar.toString('latin1', first + i * size, first + i * size + 4));
}

/** Length of the packed point numbers at the offset (OpenType, "Packed point numbers"). */
function packedPointsLength(data, offset) {
  let at = offset;
  let count = data[at++];
  if (count & 0x80) {
    count = ((count & 0x7f) << 8) | data[at++];
  }
  for (let read = 0; read < count; ) {
    const control = data[at++];
    const run = (control & 0x7f) + 1;
    at += run * (control & 0x80 ? 2 : 1);
    read += run;
  }
  return at - offset;
}

/**
 * Removes the tuple variations that have no effect at normal width and regular or heavier weight: a tuple applies only
 * on its peak's side of every axis, so one with a width peak, or a peak on the light side, adds nothing there.
 */
function trimVariations(gvar, axes) {
  const [width, weight] = [axes.indexOf('wdth'), axes.indexOf('wght')];
  const tuple = axes.length * 2;
  const shared = gvar.readUInt32BE(8);
  const glyphs = gvar.readUInt16BE(12);
  const long = (gvar.readUInt16BE(14) & 1) === 1;
  const dataStart = gvar.readUInt32BE(16);
  const glyphOffset = (i) => dataStart + (long ? gvar.readUInt32BE(20 + i * 4) : gvar.readUInt16BE(20 + i * 2) * 2);
  const unused = (peak) => (width >= 0 && gvar.readInt16BE(peak + width * 2) !== 0) || (weight >= 0 && gvar.readInt16BE(peak + weight * 2) < 0);

  const trimmed = Array.from({ length: glyphs }, (_, i) => {
    const start = glyphOffset(i);
    if (glyphOffset(i + 1) === start) {
      return Buffer.alloc(0);
    }
    const countAndFlags = gvar.readUInt16BE(start);
    let data = start + gvar.readUInt16BE(start + 2);
    const pointsLength = countAndFlags & 0x8000 ? packedPointsLength(gvar, data) : 0;
    const points = gvar.subarray(data, data + pointsLength);
    data += pointsLength;
    let header = start + 4;
    const kept = [];
    for (let n = countAndFlags & 0x0fff; n > 0; n--) {
      const size = gvar.readUInt16BE(header);
      const index = gvar.readUInt16BE(header + 2);
      const peak = index & 0x8000 ? header + 4 : shared + (index & 0x0fff) * tuple;
      const headerLength = 4 + (index & 0x8000 ? tuple : 0) + (index & 0x4000 ? tuple * 2 : 0);
      if (!unused(peak)) {
        kept.push({ header: gvar.subarray(header, header + headerLength), data: gvar.subarray(data, data + size) });
      }
      header += headerLength;
      data += size;
    }
    if (kept.length === 0) {
      return Buffer.alloc(0);
    }
    const intro = Buffer.alloc(4);
    intro.writeUInt16BE((countAndFlags & 0xf000) | kept.length, 0);
    intro.writeUInt16BE(4 + kept.reduce((sum, k) => sum + k.header.length, 0), 2);
    const glyph = Buffer.concat([intro, ...kept.map((k) => k.header), points, ...kept.map((k) => k.data)]);
    return glyph.length % 2 ? Buffer.concat([glyph, Buffer.alloc(1)]) : glyph;
  });

  const offsets = Buffer.alloc((glyphs + 1) * 4);
  trimmed.reduce((sum, glyph, i) => {
    offsets.writeUInt32BE(sum + glyph.length, (i + 1) * 4);
    return sum + glyph.length;
  }, 0);
  const tuples = gvar.subarray(shared, shared + gvar.readUInt16BE(6) * tuple);
  const header = Buffer.from(gvar.subarray(0, 20));
  header.writeUInt32BE(20 + offsets.length, 8);
  header.writeUInt16BE(gvar.readUInt16BE(14) | 1, 14);
  header.writeUInt32BE(20 + offsets.length + tuples.length, 16);
  return Buffer.concat([header, offsets, tuples, ...trimmed]);
}

export function packWoff2(font) {
  const tables = Array.from({ length: font.readUInt16BE(4) }, (_, i) => {
    const entry = 12 + i * 16;
    const start = font.readUInt32BE(entry + 8);
    return { tag: font.toString('latin1', entry, entry + 4), data: Buffer.from(font.subarray(start, start + font.readUInt32BE(entry + 12))) };
  });
  const [fvar, gvar] = ['fvar', 'gvar'].map((tag) => tables.find((t) => t.tag === tag));
  if (fvar && gvar) {
    gvar.data = trimVariations(gvar.data, axisTags(fvar.data));
  }
  const head = tables.find((t) => t.tag === 'head').data;
  head.writeUInt16BE(head.readUInt16BE(16) | (1 << 11), 16); // "font converted", required by the specification

  const directory = tables.map(({ tag, data }) => {
    const index = KNOWN.indexOf(tag);
    const flags = (index < 0 ? ARBITRARY : index) | (tag === 'glyf' || tag === 'loca' ? NULL_TRANSFORM : 0);
    return Buffer.concat([Buffer.from([flags]), index < 0 ? Buffer.from(tag, 'latin1') : Buffer.alloc(0), base128(data.length)]);
  });
  const raw = Buffer.concat(tables.map((t) => t.data));
  const body = brotliCompressSync(raw, {
    params: { [constants.BROTLI_PARAM_MODE]: constants.BROTLI_MODE_FONT, [constants.BROTLI_PARAM_QUALITY]: 11, [constants.BROTLI_PARAM_LGWIN]: 24, [constants.BROTLI_PARAM_SIZE_HINT]: raw.length },
  });

  const header = Buffer.alloc(48);
  const unpadded = 48 + directory.reduce((sum, d) => sum + d.length, 0) + body.length;
  const length = (unpadded + 3) & ~3;
  header.write('wOF2', 0, 'latin1');
  header.writeUInt32BE(font.readUInt32BE(0), 4);
  header.writeUInt32BE(length, 8);
  header.writeUInt16BE(tables.length, 12);
  header.writeUInt32BE(12 + tables.length * 16 + tables.reduce((sum, t) => sum + ((t.data.length + 3) & ~3), 0), 16);
  header.writeUInt32BE(body.length, 20);
  return Buffer.concat([header, ...directory, body, Buffer.alloc(length - unpadded)]);
}

const [source, target] = process.argv.slice(2);
if (!source || !target) {
  console.error('Usage: node scripts/pack-font.mjs <font.ttf> <font.woff2>');
  process.exit(2);
}
const packed = packWoff2(readFileSync(source));
writeFileSync(target, packed);
console.log(`${target}: ${packed.length} bytes`);
