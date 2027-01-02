// Collects every Myanmar text of ShweEain next to its English text in one Excel file for the native-speaker review
// (D-20, K-61). Usage: node scripts/myanmar-review.mjs <folder>  ->  artifacts/myanmar-review/ShweEain-Myanmar-review.xlsx
// <folder> holds login.properties and email.properties: Keycloak's own messages_en.properties from its themes archive
// (infrastructure/docker/README.md). Needs Node 24 only (no packages). The file is not committed: run the script again after texts change.
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const read = (file) => fs.readFileSync(path.resolve(root, file), 'utf8').replaceAll('\r\n', '\n');
const isMyanmar = (text) => /[\u1000-\u109F]/.test(text);

/** One area of the product: its rows are { key, en, my, note }. */
const areas = [];

// 1. App. Texts of the design gallery are for developers only and are left out.
const en = JSON.parse(read('apps/mobile/lib/l10n/app_en.arb'));
const my = JSON.parse(read('apps/mobile/lib/l10n/app_my.arb'));
areas.push({
  name: 'App',
  rows: Object.keys(en)
    .filter((k) => !k.startsWith('@') && !/^(gallery|sample|language(English|Myanmar)$)/.test(k))
    .map((k) => ({ key: k, en: en[k], my: my[k], note: en[`@${k}`]?.description ?? '' })),
});

// 2. Website: only its own texts, the others come from the app.
const web = {};
for (const [file, name] of [['dictionary', 'webEn'], ['dictionary', 'webMy'], ['privacy', 'privacyEn'], ['privacy', 'privacyMy'], ['terms', 'termsEn'], ['terms', 'termsMy'], ['help', 'helpEn'], ['help', 'helpMy'], ['feedback', 'feedbackEn'], ['feedback', 'feedbackMy']]) {
  const block = read(`apps/web/src/i18n/${file}.ts`).match(new RegExp(`const ${name}[^=]*= (\\{[\\s\\S]*?\\n\\});`))[1];
  web[name] = (await import(`data:text/javascript,${encodeURIComponent(`export default ${block}`)}`)).default;
}
areas.push({
  name: 'Website',
  rows: Object.keys(web.webEn)
    .filter((k) => k !== 'navLanguageOther')
    .map((k) => ({ key: k, en: web.webEn[k], my: web.webMy[k], note: '' })),
});

areas.push({
  name: 'Privacy notice',
  rows: Object.keys(web.privacyEn).map((k) => ({ key: k, en: web.privacyEn[k], my: web.privacyMy[k], note: 'Legal text: the meaning must stay the same' })),
});

areas.push({
  name: 'Terms of use',
  rows: Object.keys(web.termsEn).map((k) => ({ key: k, en: web.termsEn[k], my: web.termsMy[k], note: 'Legal text: the meaning must stay the same' })),
});

areas.push({
  name: 'Help page',
  rows: Object.keys(web.helpEn).map((k) => ({ key: k, en: web.helpEn[k], my: web.helpMy[k], note: '' })),
});

areas.push({
  name: 'Feedback form',
  rows: Object.keys(web.feedbackEn).map((k) => ({ key: k, en: web.feedbackEn[k], my: web.feedbackMy[k], note: '' })),
});

// 3. Sign-in pages and account e-mails. The English text is Keycloak's own; the translation file names the keys.
const properties = (file) =>
  read(file)
    .split('\n')
    .filter((l) => l.includes('=') && !l.startsWith('#'))
    .map((l) => [l.slice(0, l.indexOf('=')), l.slice(l.indexOf('=') + 1)]);
const theme = 'infrastructure/keycloak-themes/shweeain';
const standard = process.argv[2];
if (!standard) {
  console.error('Give the folder with Keycloak\'s English texts (login.properties, email.properties).');
  process.exit(1);
}

for (const [name, kind] of [['Sign-in pages', 'login'], ['E-mails', 'email']]) {
  const english = Object.fromEntries(
    properties(path.resolve(standard, `${kind}.properties`)),
  );
  const clean = (t) => (t ?? '').replaceAll("''", "'").replaceAll('\\n', '\n');
  areas.push({
    name,
    rows: properties(`${theme}/${kind}/messages/messages_my.properties`)
      .filter(([k]) => !k.startsWith('locale_') && !k.endsWith('BodyHtml')) // the HTML body repeats the text body
      .map(([k, v]) => ({ key: k, en: clean(english[k]) || (k === 'languages' ? 'Languages' : ''), my: clean(v), note: '' })),
  });
}

// 4. Push notifications: Myanmar and English literals of each case stand in the same order.
const push = read('src/Services/Core/Modules/Notification/ShweEain.Notification.Application/PushTemplates.cs');
const pushRows = [];
for (const part of push.slice(0, push.indexOf('What the app needs')).split(/case NotificationKind\.|One push for/).slice(1)) {
  const name = part.match(/^\w+/)?.[0] ?? 'Digest';
  const literals = [...part.matchAll(/"((?:[^"\\]|\\.)*)"/g)].map((m) => m[1]).filter((t) => t.includes(' ') || isMyanmar(t));
  const mine = literals.filter(isMyanmar);
  const theirs = literals.filter((t) => !isMyanmar(t) && !t.startsWith('1 new room'));
  if (mine.length !== theirs.length) throw new Error(`Push texts of ${name}: ${mine.length} Myanmar, ${theirs.length} English`);
  mine.forEach((t, i) => pushRows.push({ key: `${name}.${i + 1}`, en: theirs[i], my: t, note: 'Shown on the lock screen' }));
}
areas.push({ name: 'Push messages', rows: pushRows });

// 5. Advertiser declarations (legal wording, D-19).
const declarations = JSON.parse(read('src/Services/Core/Modules/Profile/ShweEain.Profile.Infrastructure/Declarations/advertiser-declarations.json'));
areas.push({
  name: 'Declarations',
  rows: declarations.versions.at(-1).items.map((i) => ({ key: i.id, en: i.en, my: i.my, note: 'Advertisers must accept this. Also needs a legal review' })),
});

// 6. The explanation inside the data export.
const readme = read('src/Services/Core/ShweEain.Core.Api/Export/DataExport.cs').match(/"""\n([\s\S]*?)\n\s*"""/g).map((b) => b.split('\n').slice(1, -1).map((l) => l.trim()).join('\n')).find(isMyanmar);
const lines = readme.split('\n');
const start = lines.findIndex(isMyanmar);
const first = isMyanmar(lines[0]);
const change = first ? lines.findIndex((l) => /[a-z]{4}/.test(l) && !isMyanmar(l)) : start;
const [top, bottom] = [lines.slice(0, change).join('\n').trim(), lines.slice(change).join('\n').trim()];
areas.push({ name: 'Data export', rows: [{ key: 'README', en: first ? bottom : top, my: first ? top : bottom, note: 'Text file inside the downloaded copy of the data' }] });

for (const area of areas) {
  for (const row of area.rows) {
    if (!row.my || !row.en) throw new Error(`${area.name}: ${row.key} is incomplete`);
  }
}

// ---- Excel file ----
const xml = (t) => String(t).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
const styles = { text: 1, head: 2, myanmar: 3, input: 4, small: 5, title: 6, example: 7 };
const cell = (column, row, value, style) => `<c r="${column}${row}" s="${styles[style]}" t="inlineStr"><is><t xml:space="preserve">${xml(value)}</t></is></c>`;
const height = (cells) => Math.min(400, Math.max(24, 22 * Math.max(...cells.map(([t, width]) => t.split('\n').reduce((n, l) => n + Math.max(1, Math.ceil(l.length / width)), 0))) + 4));

const columns = [['No.', 6], ['English', 48], ['Myanmar (draft)', 56], ['OK?', 10], ['Your correction', 56], ['Comment', 30], ['Note', 28], ['Key (do not change)', 30]];
const sheet = (area) => {
  const rows = [columns.map(([title], i) => cell('ABCDEFGH'[i], 1, title, 'head')).join('')];
  const out = [`<row r="1" ht="24" customHeight="1">${rows[0]}</row>`];
  area.rows.forEach((r, i) => {
    const n = i + 2;
    out.push(`<row r="${n}" ht="${height([[r.en, 46], [r.my, 52], [r.note, 24]])}" customHeight="1"><c r="A${n}" s="${styles.small}"><v>${i + 1}</v></c>${cell('B', n, r.en, 'text')}${cell('C', n, r.my, 'myanmar')}<c r="D${n}" s="${styles.input}"/><c r="E${n}" s="${styles.input}"/><c r="F${n}" s="${styles.input}"/>${cell('G', n, r.note, 'small')}${cell('H', n, r.key, 'small')}</row>`);
  });
  const last = area.rows.length + 1;
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews><cols>${columns.map(([, w], i) => `<col min="${i + 1}" max="${i + 1}" width="${w}" customWidth="1"/>`).join('')}</cols><sheetData>${out.join('')}</sheetData><autoFilter ref="A1:H${last}"/><dataValidations count="1"><dataValidation type="list" allowBlank="1" sqref="D2:D${last}"><formula1>"OK,Change"</formula1></dataValidation></dataValidations></worksheet>`;
};

const total = areas.reduce((n, a) => n + a.rows.length, 0);
const guide = [
  ['title', 'TohEain: review of the Myanmar texts'],
  ['text', `All ${total} texts are drafts. Each tab is one part of the product: ${areas.map((a) => `${a.name} (${a.rows.length})`).join(', ')}.`],
  ['head', 'What to do'],
  ['text', '1. Read the Myanmar text next to the English one.'],
  ['text', '2. In the yellow column "OK?", choose OK or Change.'],
  ['text', '3. For Change, write the better text in the yellow column "Your correction". "Comment" is optional.'],
  ['text', 'You can stop at any time, save the file and continue later. Rows you leave empty stay drafts.'],
  ['head', 'Please keep'],
  ['text', 'Words in curly brackets such as {name} or {0}: the app puts a name or number there. You may move them within the sentence.'],
  ['text', 'Myanmar Unicode only (no Zawgyi), and Latin digits (0-9), unless you decide otherwise in question 1.'],
  ['head', 'Example'],
  ['example', 'English: Show {count} rooms   |   OK?: Change   |   Your correction: အခန်း {count} ခန်း ပြရန်'],
  ['head', 'Questions that apply to many texts (write your answer in column B)'],
  ['ask', '1. Digits: the app writes 10. The sign-in page writes ၁၀ in a few messages. Is 10 right for prices, distances and dates?'],
  ['ask', '2. Name: the website and the title of the app say တို့အိမ်; other app texts, sign-in pages and e-mails say TohEain. Which one should Myanmar texts use?'],
  ['ask', '3. Sign in: most texts say အကောင့်ဝင်, a few in the app say ဝင်ရောက်. Should all say အကောင့်ဝင်?'],
  ['ask', '4. Names: the registration form asks for a first and a last name. Many Myanmar names have neither. Are အမည်၏ ပထမပိုင်း and အမည်၏ နောက်ဆုံးပိုင်း clear?'],
];
const guideSheet = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cols><col min="1" max="1" width="95" customWidth="1"/><col min="2" max="2" width="45" customWidth="1"/></cols><sheetData>${guide
  .map(([style, text], i) => `<row r="${i + 1}" ht="${style === 'title' ? 32 : height([[text, 100]])}" customHeight="1">${cell('A', i + 1, text, style === 'ask' ? 'text' : style)}${style === 'ask' ? `<c r="B${i + 1}" s="${styles.input}"/>` : ''}</row>`)
  .join('')}</sheetData></worksheet>`;

const font = (name, size, extra = '') => `<font>${extra}<sz val="${size}"/><name val="${name}"/></font>`;
const wrap = '<alignment vertical="top" wrapText="1"/>';
const xf = (f, fill, border) => `<xf numFmtId="0" fontId="${f}" fillId="${fill}" borderId="${border}" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1">${wrap}</xf>`;
const solid = (rgb) => `<fill><patternFill patternType="solid"><fgColor rgb="${rgb}"/></patternFill></fill>`;
const side = (s) => `<${s} style="thin"><color rgb="FFD0D0D0"/></${s}>`;
const styleSheet = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="5">${font('Arial', 10)}${font('Arial', 10, '<b/>')}${font('Myanmar Text', 11)}${font('Arial', 9)}${font('Arial', 16, '<b/>')}</fonts><fills count="5"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>${solid('FFE8E8E8')}${solid('FFFFF9D6')}${solid('FFF3F3F3')}</fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border>${['left', 'right', 'top', 'bottom'].map(side).join('')}<diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="8"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>${xf(0, 0, 1)}${xf(1, 2, 1)}${xf(2, 0, 1)}${xf(2, 3, 1)}${xf(3, 0, 1)}${xf(4, 0, 0)}${xf(2, 4, 1)}</cellXfs></styleSheet>`;

const names = ['Read me first', ...areas.map((a) => a.name)];
const relation = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
const files = {
  '[Content_Types].xml': `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>${names.map((_, i) => `<Override PartName="/xl/worksheets/sheet${i + 1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>`).join('')}</Types>`,
  '_rels/.rels': `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="${relation}/officeDocument" Target="xl/workbook.xml"/></Relationships>`,
  'xl/workbook.xml': `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="${relation}"><sheets>${names.map((n, i) => `<sheet name="${xml(n)}" sheetId="${i + 1}" r:id="rId${i + 1}"/>`).join('')}</sheets><definedNames>${areas.map((a, i) => `<definedName name="_xlnm._FilterDatabase" localSheetId="${i + 1}" hidden="1">'${a.name}'!$A$1:$H$${a.rows.length + 1}</definedName>`).join('')}</definedNames></workbook>`,
  'xl/_rels/workbook.xml.rels': `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">${names.map((_, i) => `<Relationship Id="rId${i + 1}" Type="${relation}/worksheet" Target="worksheets/sheet${i + 1}.xml"/>`).join('')}<Relationship Id="rId${names.length + 1}" Type="${relation}/styles" Target="styles.xml"/></Relationships>`,
  'xl/styles.xml': styleSheet,
  'xl/worksheets/sheet1.xml': guideSheet,
};
areas.forEach((a, i) => (files[`xl/worksheets/sheet${i + 2}.xml`] = sheet(a)));

/** A plain ZIP archive (deflate), which is what an .xlsx file is. */
function zip(entries) {
  const parts = [];
  const directory = [];
  let offset = 0;
  for (const [name, text] of Object.entries(entries)) {
    const raw = Buffer.from(text, 'utf8');
    const data = zlib.deflateRawSync(raw);
    const file = Buffer.from(name);
    const common = Buffer.alloc(26);
    common.writeUInt16LE(20, 0);
    common.writeUInt16LE(0x0800, 2);
    common.writeUInt16LE(8, 4);
    common.writeUInt16LE(0x5c21, 8); // 2026-01-01: a fixed date
    common.writeUInt32LE(zlib.crc32(raw), 10);
    common.writeUInt32LE(data.length, 14);
    common.writeUInt32LE(raw.length, 18);
    common.writeUInt16LE(file.length, 22);
    parts.push(Buffer.from('PK\x03\x04', 'latin1'), common, file, data);
    const tail = Buffer.alloc(14);
    tail.writeUInt32LE(offset, 10);
    directory.push(Buffer.from('PK\x01\x02', 'latin1'), Buffer.from([20, 0]), common, tail, file);
    offset += 30 + file.length + data.length;
  }
  const central = Buffer.concat(directory);
  const end = Buffer.alloc(18);
  end.writeUInt16LE(Object.keys(entries).length, 4);
  end.writeUInt16LE(Object.keys(entries).length, 6);
  end.writeUInt32LE(central.length, 8);
  end.writeUInt32LE(offset, 12);
  return Buffer.concat([...parts, central, Buffer.from('PK\x05\x06', 'latin1'), end]);
}

const target = path.join(root, 'artifacts', 'myanmar-review', 'ShweEain-Myanmar-review.xlsx');
if (fs.existsSync(target)) {
  console.error('The review file exists already and may hold corrections. Rename or move it first.');
  process.exit(1);
}

fs.mkdirSync(path.dirname(target), { recursive: true });
fs.writeFileSync(target, zip(files));
console.log(`${total} texts: ${areas.map((a) => `${a.name} ${a.rows.length}`).join(', ')}\n${path.relative(root, target)}`);
