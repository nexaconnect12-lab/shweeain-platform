// Search load test (SEARCH_PERFORMANCE_PLAN.md §3-4). Run through scripts/bench/run-search-bench.ps1, which seeds the
// benchmark database and starts Search.Api; k6 runs in Docker:
//   docker run --rm -v <this dir>:/scripts -v <out>:/out -e BASE_URL=http://host.docker.internal:5199 grafana/k6 run /scripts/search-load.js
// Env: BASE_URL, DATA (bench-data.json written by the seeder), RATE (searches/s, default 50), WARMUP (default 1m),
// DURATION (default 10m), SEED (default 20261217), MODE (load | explain). Counts run at 1:1 with searches, station
// autocomplete at 3:1, and a worst-case scenario at RATE/10 (search review H6). Every search is tagged with its shape and
// page (first / next) so the summary reports p95 per shape. MODE=explain sends one fixed query per shape, 3 s apart,
// and prints "EXPLAIN <shape> <time>" so auto_explain plans in the server log can be matched to shapes.
import http from 'k6/http';
import exec from 'k6/execution';
import { check, fail, sleep } from 'k6';
import { Counter } from 'k6/metrics';

const BASE = __ENV.BASE_URL || 'http://host.docker.internal:5199';
const RATE = parseInt(__ENV.RATE || '50', 10);
const WARMUP = __ENV.WARMUP || '1m';
const DURATION = __ENV.DURATION || '10m';
const SEED = parseInt(__ENV.SEED || '20261217', 10);
const MODE = __ENV.MODE || 'load';
const WORST_RATE = Math.max(1, Math.round(RATE / 10));
const data = JSON.parse(open(__ENV.DATA || '/out/bench-data.json'));
const SHAPES = ['stations', 'line', 'area', 'viewport', 'no_location', 'deep_paging'];
const WORST = ['best_match_no_location', 'best_match_no_location_page10', 'max_viewport', 'three_lines', 'thirty_stations_nearest', 'keyword_common', 'keyword_rare'];
const duplicates = new Counter('duplicate_results');

function scenario(fn, rate, phase) {
  return {
    executor: 'constant-arrival-rate',
    exec: fn,
    rate,
    timeUnit: '1s',
    duration: phase === 'warmup' ? WARMUP : DURATION,
    startTime: phase === 'warmup' ? '0s' : WARMUP,
    preAllocatedVUs: Math.max(20, rate * 2),
    maxVUs: rate * 10,
    tags: { phase },
  };
}

// Report-only thresholds (never fail) make k6 export a submetric per shape and page.
const breakdown = {};
for (const shape of SHAPES) breakdown[`http_req_duration{endpoint:search,phase:measure,shape:${shape}}`] = ['p(95)<1000000'];
for (const page of ['first', 'next']) breakdown[`http_req_duration{endpoint:search,phase:measure,page:${page}}`] = ['p(95)<1000000'];
for (const shape of WORST) breakdown[`http_req_duration{endpoint:worst,phase:measure,shape:${shape}}`] = ['p(95)<1000000'];
for (const status of ['0', '200', '400', '409', '429', '500', '503']) breakdown[`http_reqs{phase:measure,status:${status}}`] = ['count>=0'];

export const options = MODE === 'explain'
  ? {
    scenarios: { explain: { executor: 'per-vu-iterations', exec: 'explain', vus: 1, iterations: 1, maxDuration: '5m' } },
  }
  : {
    discardResponseBodies: false,
    summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max', 'count'],
    scenarios: {
      search_warmup: scenario('search', RATE, 'warmup'),
      count_warmup: scenario('count', RATE, 'warmup'),
      autocomplete_warmup: scenario('autocomplete', RATE * 3, 'warmup'),
      search: scenario('search', RATE, 'measure'),
      count: scenario('count', RATE, 'measure'),
      autocomplete: scenario('autocomplete', RATE * 3, 'measure'),
      worst: scenario('worst', WORST_RATE, 'measure'),
    },
    thresholds: {
      'http_req_duration{endpoint:search,phase:measure}': ['p(95)<300'],
      'http_req_duration{endpoint:count,phase:measure}': ['p(95)<500'],
      'http_req_duration{endpoint:autocomplete,phase:measure}': ['p(95)<200'],
      'http_req_failed{phase:measure}': ['rate<0.001'],
      'duplicate_results': ['count==0'],
      ...breakdown,
    },
  };

const pick = (a) => a[Math.floor(Math.random() * a.length)];
const sample = (a, n) => { const c = a.slice(); const r = []; while (r.length < n && c.length) r.push(c.splice(Math.floor(Math.random() * c.length), 1)[0]); return r; };
const SORTS_LOCATION = ['best_match', 'best_match', 'nearest_mrt', 'price_asc', 'latest'];
const SORTS_ANY = ['price_asc', 'price_desc', 'latest', 'lowest_move_in'];

/** Optional non-location filters, 1–3 of them (§3). */
function extras() {
  const options = [
    (f) => { f.price = { basis: pick(['per_room', 'per_person']), max: 800 + Math.floor(Math.random() * 15) * 100 }; },
    (f) => { f.roomTypes = sample(['master', 'common', 'junior', 'studio'], 1 + Math.floor(Math.random() * 2)); },
    (f) => { f.noAgentFee = true; },
    (f) => { f.cooking = ['full', 'light']; },
    (f) => { f.furnishing = ['full']; },
    (f) => { f.contactVerified = true; },
    (f) => { f.pets = ['allowed']; },
    (f) => { f.forGender = pick(['male', 'female']); },
    (f) => { f.couplesWelcome = true; },
  ];
  const f = {};
  sample(options, 1 + Math.floor(Math.random() * 3)).forEach((o) => o(f));
  return f;
}

/** A filter of the given shape and its sort. Price sorts need a price basis (SEARCH_FILTER_SPECIFICATION §5). */
function filterFor(shape) {
  const f = baseFilter(shape);
  if (f.sort.startsWith('price_') && !(f.price && f.price.basis)) f.price = { ...(f.price || {}), basis: pick(['per_room', 'per_person']) };
  return f;
}

function baseFilter(shape) {
  const base = { filterVersion: 1, country: 'SG' };
  switch (shape) {
    case 'stations':
      return { ...base, ...extras(), location: { stations: sample(data.stations, 1 + Math.floor(Math.random() * 3)), maxDistanceM: pick([500, 1000, 1000, 2000]) }, price: { basis: pick(['per_room', 'per_person']), min: 300, max: 900 + Math.floor(Math.random() * 20) * 100 }, sort: pick(SORTS_LOCATION) };
    case 'line':
      return { ...base, location: { lines: [pick(data.lines)], maxDistanceM: pick([500, 1000]) }, price: { basis: 'per_room', max: 1000 + Math.floor(Math.random() * 15) * 100 }, sort: pick(SORTS_LOCATION) };
    case 'area':
      return Math.random() < 0.5
        ? { ...base, location: { areas: [pick(data.areas)] }, roomTypes: [pick(['master', 'common'])], sort: pick(SORTS_ANY) }
        : { ...base, location: { postalCode: pick(data.postalCodes) }, roomTypes: [pick(['master', 'common'])], sort: pick(['best_match', 'price_asc']) };
    case 'viewport': {
      const south = 1.26 + Math.random() * 0.15; const west = 103.65 + Math.random() * 0.28; const span = 0.01 + Math.random() * 0.04;
      return { ...base, ...extras(), location: { viewport: { south, west, north: south + span, east: west + span } }, sort: pick(SORTS_ANY) };
    }
    case 'no_location':
      return { ...base, ...extras(), sort: pick(['price_asc', 'price_desc']) };
    default:
      return { ...base, location: { stations: [pick(data.stations)], maxDistanceM: 2000 }, sort: pick(['best_match', 'price_asc', 'latest']) };
  }
}

function pickShape() {
  const r = Math.random();
  if (r < 0.40) return 'stations';
  if (r < 0.55) return 'line';
  if (r < 0.70) return 'area';
  if (r < 0.80) return 'viewport';
  if (r < 0.90) return 'no_location';
  return 'deep_paging';
}

/** Worst cases (search review H6): the heaviest plans the API accepts. */
function worstFilter(shape) {
  const base = { filterVersion: 1, country: 'SG' };
  switch (shape) {
    case 'best_match_no_location':
    case 'best_match_no_location_page10':
      return { ...base, sort: 'best_match' };
    case 'max_viewport':
      return { ...base, location: { viewport: { south: 1.22, west: 103.6, north: 1.47, east: 104.05 } }, sort: 'latest' };
    case 'three_lines':
      return { ...base, location: { lines: sample(data.lines, 3), maxDistanceM: 2000 }, sort: 'best_match' };
    case 'thirty_stations_nearest':
      return { ...base, location: { stations: sample(data.stations, 30), maxDistanceM: 2000 }, sort: 'nearest_mrt' };
    case 'keyword_common':
      return { ...base, keywords: 'room', sort: 'best_match' };
    default:
      return { ...base, keywords: pick(data.stationNames), sort: 'best_match' };
  }
}

// As the app and browsers do; only the gateway compresses.
const headers = { 'Content-Type': 'application/json', 'Accept-Encoding': 'gzip' };
const phase = () => (exec.scenario.name.endsWith('_warmup') ? 'warmup' : 'measure');

/** Runs a search over up to <pages> pages; returns false on a failure. */
function run(endpoint, shape, filter, pages) {
  const body = JSON.stringify(filter);
  const seen = new Set();
  let cursor = null;
  for (let page = 1; page <= pages; page++) {
    const url = `${BASE}/search/v1/listings/${cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''}`;
    // A fixed name tag: cursor URLs would otherwise make one metric series per request.
    const res = http.post(url, body, { headers, tags: { name: `${endpoint}-${page > 1 ? 'next' : 'first'}`, endpoint, shape, phase: phase(), page: page > 1 ? 'next' : 'first' } });
    if (!check(res, { [`${endpoint} 200`]: (r) => r.status === 200 })) {
      if (res.status === 400) fail(`invalid filter ${body}: ${res.body}`);
      return false;
    }
    const json = res.json();
    for (const item of json.items) {
      if (seen.has(item.listingId)) duplicates.add(1, { shape });
      seen.add(item.listingId);
    }
    cursor = json.nextCursor;
    if (!cursor) break;
  }
  return true;
}

export function search() {
  const shape = pickShape();
  run('search', shape, filterFor(shape), shape === 'deep_paging' ? 2 + Math.floor(Math.random() * 9) : 1);
}

export function worst() {
  const shape = pick(WORST);
  run('worst', shape, worstFilter(shape), shape.endsWith('page10') ? 10 : 1);
}

/** One fixed query per shape, apart in time, for auto_explain. */
export function explain() {
  const fixed = [
    ['stations', { filterVersion: 1, country: 'SG', location: { stations: data.stations.slice(0, 2), maxDistanceM: 1000 }, price: { basis: 'per_room', min: 300, max: 1500 }, sort: 'best_match' }],
    ['stations_nearest', { filterVersion: 1, country: 'SG', location: { stations: data.stations.slice(0, 3), maxDistanceM: 2000 }, sort: 'nearest_mrt' }],
    ['line', { filterVersion: 1, country: 'SG', location: { lines: [data.lines[0]], maxDistanceM: 1000 }, price: { basis: 'per_room', max: 1500 }, sort: 'best_match' }],
    ['area', { filterVersion: 1, country: 'SG', location: { areas: [data.areas[0]] }, roomTypes: ['master'], sort: 'latest' }],
    ['postal', { filterVersion: 1, country: 'SG', location: { postalCode: data.postalCodes[0] }, roomTypes: ['common'], sort: 'best_match' }],
    ['viewport', { filterVersion: 1, country: 'SG', location: { viewport: { south: 1.3, west: 103.8, north: 1.33, east: 103.83 } }, sort: 'price_asc', price: { basis: 'per_room' } }],
    ['no_location_price', { filterVersion: 1, country: 'SG', noAgentFee: true, sort: 'price_asc', price: { basis: 'per_room' } }],
    ...WORST.filter((s) => !s.endsWith('page10')).map((s) => [`worst_${s}`, worstFilter(s)]),
  ];
  for (const [shape, filter] of fixed) {
    sleep(3);
    console.log(`EXPLAIN ${shape} ${new Date().toISOString()}`);
    run('explain', shape, filter, 1);
    const res = http.post(`${BASE}/search/v1/listings/count`, JSON.stringify(filter), { headers, tags: { endpoint: 'explain_count', shape } });
    check(res, { 'count 200': (r) => r.status === 200 });
  }
}

export function count() {
  const shape = pickShape();
  const res = http.post(`${BASE}/search/v1/listings/count`, JSON.stringify(filterFor(shape === 'deep_paging' ? 'stations' : shape)), { headers, tags: { name: 'count', endpoint: 'count', shape, phase: phase() } });
  check(res, { 'count 200': (r) => r.status === 200 });
}

export function autocomplete() {
  // Someone typing a station name: a prefix of 2–9 characters of a (synthetic, distinct) name, sometimes lower case.
  const word = pick(data.stationNames);
  let q = word.substring(0, 2 + Math.floor(Math.random() * Math.min(8, word.length - 1)));
  if (Math.random() < 0.5) q = q.toLowerCase();
  const res = http.get(`${BASE}/search/v1/transit/stations?q=${encodeURIComponent(q)}&limit=10`, { tags: { name: 'autocomplete', endpoint: 'autocomplete', phase: phase() } });
  check(res, { 'autocomplete 200': (r) => r.status === 200 });
}

export function handleSummary(summary) {
  if (MODE === 'explain') return { stdout: '\nexplain capture done\n' };
  return {
    '/out/summary.json': JSON.stringify(summary, null, 2),
    stdout: `\nchecks: ${JSON.stringify(summary.metrics.checks ? summary.metrics.checks.values : {})}\n`,
  };
}
