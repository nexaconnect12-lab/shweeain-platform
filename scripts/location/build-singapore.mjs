// Builds data/seed/location/singapore-v1.json from the official files (docs/compliance/LOCATION_DATA_SOURCES.md).
//
//   node scripts/location/build-singapore.mjs <folder> <accessed yyyy-mm-dd> <output.json>
//
// The folder holds, unpacked and under these names:
//   codes.xls      LTA DataMall "Train Station Codes and Chinese Names"
//   exits.geojson  data.gov.sg "LTA MRT Station Exit"
//   areas.geojson  data.gov.sg "Master Plan 2025 Planning Area Boundary (No Sea)"
// A station's position is the middle of its exits, because people walk to an exit.
import fs from 'node:fs';
import path from 'node:path';

const [folder, accessed, output] = process.argv.slice(2);
if (!folder || !/^\d{4}-\d\d-\d\d$/.test(accessed ?? '') || !output) {
  console.error('Usage: node scripts/location/build-singapore.mjs <folder> <accessed yyyy-mm-dd> <output.json>');
  process.exit(2);
}

const COUNTRY = 'SG';

// The list's date (27 January 2025) stands for "in service by then": the files carry no opening dates.
const LIST_DATE = '2025-01-27';

// Colours as on LTA's network map. The Changi Airport branch belongs to the East-West Line.
const LINES = [
  ['NSL', 'mrt', '#D42E12', 'North-South Line', ['NS']],
  ['EWL', 'mrt', '#009645', 'East-West Line', ['EW', 'CG']],
  ['NEL', 'mrt', '#9900AA', 'North East Line', ['NE']],
  ['CCL', 'mrt', '#FA9E0D', 'Circle Line', ['CC']],
  ['DTL', 'mrt', '#005EC4', 'Downtown Line', ['DT']],
  ['TEL', 'mrt', '#9D5B25', 'Thomson-East Coast Line', ['TE']],
  ['BPL', 'lrt', '#748477', 'Bukit Panjang LRT', ['BP']],
  ['SKL', 'lrt', '#748477', 'Sengkang LRT', ['STC', 'SE', 'SW']],
  ['PGL', 'lrt', '#748477', 'Punggol LRT', ['PTC', 'PE', 'PW']],
];

// What changed after the list, from LTA's announcements: code, name, opening date.
const LATER = [
  ['CC30', 'Keppel', '2026-07-12'],
  ['CC31', 'Cantonment', '2026-07-12'],
  ['CC32', 'Prince Edward Road', '2026-07-12'],
  ['TE30', 'Bedok South', '2026-12-26'],
  ['TE31', 'Sungei Bedok', '2026-12-26'],
  ['DT36', 'Xilin', '2026-12-26'],
  ['DT37', 'Sungei Bedok', '2026-12-26'],
];
const RECODED = { CE1: 'CC34', CE2: 'CC33' }; // the Circle Line loop, 12 July 2026
const OPENED = { Hume: '2025-02-28' }; // listed in January 2025, a month before it opened

// Some exits carry the station code in place of the name.
const EXIT_NAMES = {
  CC9: 'Paya Lebar', DT4: 'Hume', DT18: 'Telok Ayer', NE18: 'Punggol Coast', CC30: 'Keppel', CC31: 'Cantonment',
  CC32: 'Prince Edward Road', TE30: 'Bedok South', 'DT37 / TE31': 'Sungei Bedok', DT36: 'Xilin',
};
const NOT_OPEN = new Set(['MARINA SOUTH']);

const upper = (name) => name.toUpperCase().replace(/ (MRT|LRT) STATION$/, '').trim();
const round = (value) => Math.round(value * 1e6) / 1e6;
const title = (text) => text.toLowerCase().replace(/(^|[\s-])([a-z])/g, (_, gap, letter) => gap + letter.toUpperCase());
const fail = (message) => {
  throw new Error(message);
};

const stations = new Map();
const add = (code, name, openedOn) => {
  const station = stations.get(upper(name)) ?? { name, openedOn, codes: [] };
  station.codes.push(code);
  stations.set(upper(name), station);
};
for (const [code, name] of readXls(path.join(folder, 'codes.xls')).slice(1)) {
  add(RECODED[code] ?? code, name, OPENED[name] ?? LIST_DATE);
}
for (const [code, name, openedOn] of LATER) {
  add(code, name, openedOn);
}

const exits = new Map();
for (const { properties, geometry } of readJson('exits.geojson').features) {
  const raw = upper(properties.STATION_NA);
  const name = EXIT_NAMES[raw] ? upper(EXIT_NAMES[raw]) : raw;
  if (NOT_OPEN.has(name)) {
    continue;
  }
  if (!stations.has(name)) {
    fail(`Exit of a station that is not in the list: ${raw}`);
  }
  exits.set(name, [...(exits.get(name) ?? []), geometry.coordinates]);
}

const transitStations = [...stations].map(([key, station]) => {
  const points = exits.get(key) ?? fail(`No exits for ${station.name}`);
  const middle = (axis) => round(points.reduce((sum, p) => sum + p[axis], 0) / points.length);
  return {
    key: 'SG-STN-' + key.replace(/[^A-Z0-9]+/g, '-'),
    countryCode: COUNTRY,
    name: { en: station.name, my: null },
    latitude: middle(1),
    longitude: middle(0),
    openedOn: station.openedOn,
    closedOn: null,
    lines: station.codes.map(lineOf),
  };
});

function lineOf(stationCode) {
  const [, letters, digits] = /^([A-Z]+)(\d*)$/.exec(stationCode) ?? fail(`Station code ${stationCode}`);
  const line = LINES.find(([, , , , prefixes]) => prefixes.includes(letters)) ?? fail(`No line for ${stationCode}`);
  // Branches follow the main line: EW1–33 then CG1–2, STC then SE then SW.
  const branch = line[4].indexOf(letters);
  return { lineCode: line[0], stationCode, sequence: branch * 100 + (digits ? Number(digits) : 1) };
}

const planning = readJson('areas.geojson').features;
const regions = new Map(planning.map(({ properties: p }) => [p.REGION_C, p.REGION_N]));
const areas = [
  ...[...regions].sort().map(([code, name]) => area(`SG-REGION-${code}`, 'region', null, name)),
  ...planning
    .sort((a, b) => a.properties.PLN_AREA_N.localeCompare(b.properties.PLN_AREA_N))
    .map(({ properties: p, geometry }) => ({
      ...area(`SG-AREA-${p.PLN_AREA_C}`, 'planning_area', `SG-REGION-${p.REGION_C}`, p.PLN_AREA_N),
      boundary: {
        type: 'MultiPolygon',
        coordinates: (geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates)
          .map((polygon) => polygon.map(simplify).filter((ring) => ring.length >= 4))
          .filter((polygon) => polygon.length > 0),
      },
    })),
];

function area(key, type, parentKey, name) {
  return { key, countryCode: COUNTRY, type, parentKey, name: { en: title(name), my: null } };
}

/** Douglas–Peucker, about 10 metres: enough to tell which town an address is in. */
function simplify(ring) {
  const tolerance = 10 / 111_000;
  const keep = new Set([0, ring.length - 1]);
  // A ring starts and ends at one point, so it is cut at the point farthest from there.
  const far = ring.reduce((best, p, i) => (distance(p, ring[0]) > distance(ring[best], ring[0]) ? i : best), 0);
  keep.add(far);
  const work = [[0, far], [far, ring.length - 1]];
  while (work.length > 0) {
    const [from, to] = work.pop();
    let worst = tolerance;
    let at = -1;
    for (let i = from + 1; i < to; i++) {
      const d = offset(ring[i], ring[from], ring[to]);
      if (d > worst) {
        [worst, at] = [d, i];
      }
    }
    if (at > 0) {
      keep.add(at);
      work.push([from, at], [at, to]);
    }
  }
  const at5 = (value) => Math.round(value * 1e5) / 1e5;
  return ring.filter((_, i) => keep.has(i)).map(([x, y]) => [at5(x), at5(y)]);
}

function distance(a, b) {
  return Math.hypot(a[0] - b[0], a[1] - b[1]);
}

function offset(p, a, b) {
  const [dx, dy] = [b[0] - a[0], b[1] - a[1]];
  const length = dx * dx + dy * dy;
  const t = length === 0 ? 0 : Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / length));
  return distance(p, [a[0] + t * dx, a[1] + t * dy]);
}

const dataset = {
  dataset: 'singapore',
  version: 1,
  synthetic: false,
  source: `LTA (DataMall, data.gov.sg) and URA (data.gov.sg), accessed ${accessed}, Singapore Open Data Licence 1.0 (https://data.gov.sg/open-data-licence)`,
  countries: [
    {
      code: COUNTRY,
      name: { en: 'Singapore', my: 'စင်ကာပူ' },
      currencyCode: 'SGD',
      timeZoneId: 'Asia/Singapore',
      defaultLanguages: ['en', 'my'],
      postalCodePattern: '[0-9]{6}',
      addressFormat: '{block} {street}, {building}, Singapore {postalCode}',
      isActive: true,
    },
  ],
  areas,
  transitLines: LINES.map(([code, transportType, colour, name], i) => ({
    countryCode: COUNTRY, code, transportType, colour, name: { en: name, my: null }, sortOrder: i + 1,
  })),
  transitStations,
  postalAddresses: [],
};

// One record per line keeps the file readable and its changes reviewable.
const body = Object.entries(dataset).map(([key, value]) =>
  Array.isArray(value) && value.length > 0
    ? `  ${JSON.stringify(key)}: [\n${value.map((v) => '    ' + JSON.stringify(v)).join(',\n')}\n  ]`
    : `  ${JSON.stringify(key)}: ${JSON.stringify(value)}`);
fs.writeFileSync(output, `{\n${body.join(',\n')}\n}\n`);
console.log(`${regions.size} regions, ${planning.length} towns, ${LINES.length} lines, ${transitStations.length} stations, ${fs.statSync(output).size} bytes`);

function readJson(name) {
  return JSON.parse(fs.readFileSync(path.join(folder, name), 'utf8'));
}

/** The text cells of the first sheet of an Excel 97–2003 file (compound file with a BIFF8 workbook), row by row. */
function readXls(file) {
  const bytes = fs.readFileSync(file);
  const size = 1 << bytes.readUInt16LE(30);
  const start = (sector) => (sector + 1) * size;
  const next = [];
  for (let i = 0; i < 109; i++) {
    const sector = bytes.readInt32LE(76 + i * 4);
    for (let k = 0; sector >= 0 && k < size / 4; k++) {
      next.push(bytes.readInt32LE(start(sector) + k * 4));
    }
  }
  const chain = (sector) => {
    const parts = [];
    for (; sector >= 0; sector = next[sector]) {
      parts.push(bytes.subarray(start(sector), start(sector) + size));
    }
    return Buffer.concat(parts);
  };
  const directory = chain(bytes.readInt32LE(48));
  let workbook;
  for (let o = 0; o < directory.length; o += 128) {
    if (directory.toString('utf16le', o, o + Math.max(0, directory.readUInt16LE(o + 64) - 2)) === 'Workbook') {
      workbook = chain(directory.readInt32LE(o + 116));
    }
  }
  const records = [];
  for (let o = 0; o + 4 <= (workbook ?? fail('No workbook')).length; ) {
    const [type, length] = [workbook.readUInt16LE(o), workbook.readUInt16LE(o + 2)];
    if (type === 0 && length === 0) {
      break;
    }
    records.push([type, workbook.subarray(o + 4, o + 4 + length)]);
    o += 4 + length;
  }

  // Shared strings (0xFC) run on into CONTINUE records (0x3C); a string cut there repeats its width flag.
  const first = records.findIndex(([type]) => type === 0xfc);
  const parts = [records[first][1]];
  for (let k = first + 1; records[k][0] === 0x3c; k++) {
    parts.push(records[k][1]);
  }
  let part = 0;
  let at = 8;
  const u8 = () => {
    while (at >= parts[part].length) {
      part++;
      at = 0;
    }
    return parts[part][at++];
  };
  const u16 = () => u8() | (u8() << 8);
  const u32 = () => u16() | (u16() << 16);
  const strings = [];
  for (let total = parts[0].readUInt32LE(4); strings.length < total; ) {
    let left = u16();
    let flags = u8();
    const extra = (flags & 8 ? u16() * 4 : 0) + (flags & 4 ? u32() : 0);
    let text = '';
    for (; left > 0; left--) {
      if (at >= parts[part].length) {
        part++;
        at = 0;
        flags = u8();
      }
      text += String.fromCharCode(flags & 1 ? u16() : u8());
    }
    for (let k = 0; k < extra; k++) {
      u8();
    }
    strings.push(text);
  }

  const rows = [];
  for (const [type, data] of records) {
    if (type === 0xfd) {
      (rows[data.readUInt16LE(0)] ??= [])[data.readUInt16LE(2)] = strings[data.readUInt32LE(6)].trim();
    }
  }
  return rows.filter(Boolean);
}
