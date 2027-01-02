// How many visitors at once a server takes (K-184). infrastructure/server/load-test.sh runs it once per step.
// A visitor does something every 10 seconds; half of them use the app (searches, counts, station suggestions of
// search-load.js), half the website (search page, home page, MRT list). Opening an ad, photos, chat and posting are not
// part of it. Env: BASE_URL (gateway), WEB_URL (several with commas), DATA (bench-data.json), VISITORS, DURATION.
import http from 'k6/http';
import { check } from 'k6';
import { autocomplete, count, search } from './search-load.js';

const WEB = __ENV.WEB_URL.split(',');   // one address for each copy of the website
const VISITORS = parseInt(__ENV.VISITORS, 10);
const DURATION = __ENV.DURATION || '45s';
const data = JSON.parse(open(__ENV.DATA));
// The title of the notice in both languages (errorServerTitle in apps/web/src/i18n/shared.ts).
const FAILED = /<h2>(Something went wrong|တစ်ခုခု မှားယွင်းနေပါသည်)/;
const pick = (a) => a[Math.floor(Math.random() * a.length)];

const half = (fn) => ({
  executor: 'constant-arrival-rate',
  exec: fn,
  rate: Math.max(1, Math.round(VISITORS / 2)),
  timeUnit: '10s',
  duration: DURATION,
  preAllocatedVUs: 20,
  maxVUs: 200,
  gracefulStop: '10s',
});

// Thresholds that cannot fail: they only make k6 report these parts separately.
const parts = ['endpoint:search', 'endpoint:count', 'endpoint:autocomplete', 'endpoint:page'];
export const options = {
  scenarios: { app: half('app'), web: half('web') },
  summaryTrendStats: ['med', 'p(95)', 'max', 'count'],
  thresholds: Object.fromEntries(parts.map((p) => [`http_req_duration{${p}}`, ['p(95)<100000000']])),
};

export function app() {
  const r = Math.random();
  if (r < 0.5) search();
  else if (r < 0.7) count();
  else autocomplete();
}

export function web() {
  const lang = pick(['en', 'my']);
  const r = Math.random();
  let path = `/${lang}`;
  if (r < 0.7) {
    const max = 700 + Math.floor(Math.random() * 20) * 50;
    path += `/search?station=${pick(data.stations)}&distance=${pick([500, 1000])}&basis=per_room&max=${max}`;
  } else if (r < 0.85) path += '/mrt';
  const res = http.get(`${pick(WEB)}${path}`, { headers: { 'Accept-Encoding': 'gzip' }, tags: { name: 'page', endpoint: 'page' } });
  // The search page answers 200 with a message when the search behind it fails.
  check(res, { 'page 200': (x) => x.status === 200, 'page shows results': (x) => r >= 0.7 || !FAILED.test(x.body) });
}

/** One line for load-test.sh: search p95 and median, page p95 and median, failed %, not started %, requests. */
export function handleSummary({ metrics }) {
  const p = (part, stat) => Math.round(metrics[`http_req_duration{endpoint:${part}}`]?.values[stat] ?? 0);
  const checks = metrics.checks?.values ?? { passes: 0, fails: 1 };
  const dropped = metrics.dropped_iterations?.values.count ?? 0;
  const done = metrics.iterations?.values.count ?? 0;
  const share = (part, all) => ((100 * part) / Math.max(1, all)).toFixed(1);
  return {
    stdout: `RESULT ${p('search', 'p(95)')} ${p('search', 'med')} ${p('page', 'p(95)')} ${p('page', 'med')} ${share(checks.fails, checks.fails + checks.passes)} ${share(dropped, dropped + done)} ${metrics.http_reqs?.values.count ?? 0}\n`,
  };
}
