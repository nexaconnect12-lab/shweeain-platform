// Draws the invented room pictures of the store screenshots: no real home, no photo rights.
//   node scripts/store/room-pictures.mjs <folder>      (uses sharp from apps/web)
import { createRequire } from 'node:module';
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';

const sharp = createRequire(new URL('../../apps/web/package.json', import.meta.url))('sharp');
const folder = process.argv[2];
if (!folder) throw new Error('Usage: node scripts/store/room-pictures.mjs <folder>');
mkdirSync(folder, { recursive: true });

const window_ = (x, y, w, h, sky, curtain) => `
  <rect x="${x - 14}" y="${y - 14}" width="${w + 28}" height="${h + 28}" rx="6" fill="#fff"/>
  <rect x="${x}" y="${y}" width="${w}" height="${h}" fill="${sky}"/>
  <g fill="#fff" opacity=".55"><rect x="${x + w * 0.08}" y="${y + h * 0.5}" width="${w * 0.17}" height="${h * 0.5}"/>
  <rect x="${x + w * 0.3}" y="${y + h * 0.32}" width="${w * 0.15}" height="${h * 0.68}"/><rect x="${x + w * 0.55}" y="${y + h * 0.42}" width="${w * 0.14}" height="${h * 0.58}"/>
  <rect x="${x + w * 0.74}" y="${y + h * 0.6}" width="${w * 0.2}" height="${h * 0.4}"/></g>
  <rect x="${x + w / 2 - 5}" y="${y}" width="10" height="${h}" fill="#fff"/>
  <rect x="${x - 60}" y="${y - 44}" width="${w + 120}" height="12" rx="6" fill="#8a6f57"/>
  <path d="M${x - 46} ${y - 32} h${w * 0.3} q-10 ${h * 0.6} -${w * 0.12} ${h + 90} h-${w * 0.18} z" fill="${curtain}"/>
  <path d="M${x + w + 46} ${y - 32} h-${w * 0.3} q10 ${h * 0.6} ${w * 0.12} ${h + 90} h${w * 0.18} z" fill="${curtain}"/>`;

const bed = (x, y, w, cover, wood) => `
  <ellipse cx="${x + w / 2}" cy="${y + 262}" rx="${w * 0.56}" ry="22" fill="#000" opacity=".12"/>
  <rect x="${x - 18}" y="${y - 110}" width="30" height="360" rx="12" fill="${wood}"/>
  <rect x="${x}" y="${y + 130}" width="${w}" height="70" fill="${wood}"/>
  <rect x="${x + 24}" y="${y + 200}" width="26" height="60" fill="${wood}"/><rect x="${x + w - 50}" y="${y + 200}" width="26" height="60" fill="${wood}"/>
  <rect x="${x + 6}" y="${y + 60}" width="${w - 12}" height="80" rx="22" fill="#fbfaf7"/>
  <rect x="${x + 22}" y="${y + 8}" width="${w * 0.24}" height="68" rx="26" fill="#fff"/><rect x="${x + 22}" y="${y + 52}" width="${w * 0.24}" height="24" rx="12" fill="#e9e5dc"/>
  <path d="M${x + w * 0.34} ${y + 44} h${w * 0.6} q34 0 34 34 v104 h-${w * 0.7} q14 -70 0 -138 z" fill="${cover}"/>
  <path d="M${x + w * 0.34} ${y + 44} h${w * 0.1} q14 70 0 138 h-${w * 0.1} q14 -70 0 -138 z" fill="#fff" opacity=".45"/>`;

const plant = (x, y) => `
  <path d="M${x} ${y} q-70 -90 -40 -170 q50 60 40 170 M${x} ${y} q70 -80 60 -190 q-62 70 -60 190 M${x} ${y} q-10 -130 10 -230 q36 110 -10 230" fill="#5b8c5a"/>
  <path d="M${x - 46} ${y - 6} h92 l-14 96 h-64 z" fill="#d9825b"/>`;

const desk = (x, y, wood) => `
  <rect x="${x}" y="${y}" width="330" height="22" rx="6" fill="${wood}"/><rect x="${x + 14}" y="${y + 22}" width="16" height="190" fill="${wood}"/><rect x="${x + 300}" y="${y + 22}" width="16" height="190" fill="${wood}"/>
  <rect x="${x + 196}" y="${y + 22}" width="104" height="74" fill="${wood}"/><circle cx="${x + 248}" cy="${y + 58}" r="6" fill="#fff"/>
  <rect x="${x + 90}" y="${y - 84}" width="120" height="78" rx="6" fill="#3d4854"/><rect x="${x + 98}" y="${y - 76}" width="104" height="62" fill="#a9cfe0"/>
  <path d="M${x + 266} ${y} v-90 l-34 -30" stroke="#444" stroke-width="7" fill="none"/><path d="M${x + 252} ${y - 142} l-52 26 l34 34 z" fill="#f2b84b"/>`;

const wardrobe = (x, y, colour) => `
  <rect x="${x}" y="${y}" width="250" height="520" rx="8" fill="${colour}"/><rect x="${x + 123}" y="${y + 14}" width="4" height="492" fill="#000" opacity=".18"/>
  <rect x="${x + 104}" y="${y + 230}" width="8" height="60" rx="4" fill="#fff"/><rect x="${x + 138}" y="${y + 230}" width="8" height="60" rx="4" fill="#fff"/>`;

const frame = (x, y, a, b) => `<rect x="${x}" y="${y}" width="130" height="160" rx="4" fill="#fff"/><rect x="${x + 14}" y="${y + 14}" width="102" height="132" fill="${a}"/><circle cx="${x + 65}" cy="${y + 66}" r="28" fill="${b}"/>`;
const aircon = (x, y) => `<rect x="${x}" y="${y}" width="270" height="76" rx="14" fill="#fff"/><rect x="${x + 20}" y="${y + 52}" width="230" height="8" rx="4" fill="#cfd6da"/>`;
const rug = (colour) => `<ellipse cx="640" cy="872" rx="380" ry="50" fill="${colour}"/>`;

const room = (wall, floor, content) => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1280 960" width="1280" height="960">
  <defs><linearGradient id="l" x1="0" x2="1" y1="0" y2="1"><stop offset="0" stop-color="#fff" stop-opacity=".35"/><stop offset="1" stop-color="#000" stop-opacity=".07"/></linearGradient></defs>
  <rect width="1280" height="960" fill="${wall}"/><rect y="730" width="1280" height="230" fill="${floor}"/><rect y="716" width="1280" height="18" fill="#fff"/>
  <g stroke="#000" stroke-opacity=".08" stroke-width="3"><path d="M0 790H1280M0 850H1280M0 912H1280"/></g>${content}<rect width="1280" height="960" fill="url(#l)"/></svg>`;

const rooms = [
  room('#dfe9e4', '#c79f73', rug('#f3e7d2') + window_(500, 170, 300, 290, '#a8d4ea', '#f3c98b') + aircon(80, 90) + bed(130, 560, 620, '#4f8a8b', '#8a5f3c') + plant(930, 730) + frame(1000, 220, '#f7d9c4', '#d9825b')),
  room('#f3e4d3', '#b98a5e', rug('#dfe6ea') + window_(820, 180, 280, 280, '#bfe0ee', '#9db8a5') + wardrobe(80, 232, '#a87c54') + bed(420, 570, 560, '#d9825b', '#7a5232') + frame(470, 220, '#cfe3dc', '#4f8a8b')),
  room('#e3e6f0', '#c9ab86', rug('#f6efe2') + window_(160, 180, 290, 280, '#b5dcf0', '#c3c9e6') + desk(840, 560, '#a87c54') + bed(150, 580, 560, '#5b6fa8', '#8a5f3c') + aircon(840, 100)),
  room('#efe9dc', '#a9805a', rug('#e8d3c5') + window_(480, 170, 320, 300, '#aedbe8', '#e6b7a4') + bed(60, 590, 460, '#7fa68a', '#7a5232') + bed(740, 590, 460, '#e0a458', '#7a5232') + frame(150, 210, '#dfe6f2', '#5b6fa8') + frame(1000, 210, '#f7e3c4', '#e0a458')),
  room('#dcebf0', '#bf9468', rug('#f3e9dc') + window_(180, 180, 300, 280, '#c2e6f2', '#8fb9c6') + wardrobe(960, 232, '#d8c3a5') + bed(240, 570, 600, '#c96f5a', '#8a5f3c') + frame(620, 210, '#f1ead8', '#5b8c5a')),
];
await Promise.all(rooms.map((svg, i) => sharp(Buffer.from(svg)).resize(1000, 750).jpeg({ quality: 88 }).toFile(join(folder, `room-${i + 1}.jpg`))));
console.log(`${rooms.length} pictures in ${folder}`);
