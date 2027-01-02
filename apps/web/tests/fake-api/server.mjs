// A fake ShweEain API for the website's end-to-end tests: the gateway routes the site calls, with synthetic data only
// (no real listings or people). GET /__stats returns request counts; GET /__searches returns every search received.
import { createServer } from 'node:http';

const port = Number(process.env.FAKE_API_PORT ?? 5199);

export const lines = [
  { code: 'SNL', transportType: 'mrt', colour: '#D42E12', name: { en: 'Synthetic North Line', my: 'ဆင်သက်တစ် မြောက်လိုင်း' } },
  { code: 'SEL', transportType: 'mrt', colour: '#009645', name: { en: 'Synthetic East Line', my: 'ဆင်သက်တစ် အရှေ့လိုင်း' } },
  { code: 'SLR', transportType: 'lrt', colour: '#748477', name: { en: 'Synthetic Light Rail', my: 'ဆင်သက်တစ် ရထားပေါ့' } },
];

const line = (lineCode, stationCode) => ({ lineCode, stationCode, colour: lines.find((l) => l.code === lineCode).colour });
export const stations = [
  { stationId: 101, name: { en: 'Synthetic Harbourside', my: 'ဆင်သက်တစ် ဆိပ်ကမ်းဘေး' }, lines: [line('SNL', 'SN1'), line('SEL', 'SE4')], interchange: true },
  { stationId: 102, name: { en: 'Synthetic Garden', my: 'ဆင်သက်တစ် ဥယျာဉ်' }, lines: [line('SNL', 'SN2')], interchange: false },
  { stationId: 103, name: { en: 'Synthetic Garden', my: 'ဆင်သက်တစ် ဥယျာဉ် (အရှေ့)' }, lines: [line('SEL', 'SE2')], interchange: false },
  { stationId: 104, name: { en: 'Synthetic Hill', my: 'ဆင်သက်တစ် တောင်ကုန်း' }, lines: [line('SLR', 'SL1')], interchange: false },
  { stationId: 105, name: { en: 'Synthetic Quiet', my: 'ဆင်သက်တစ် တိတ်ဆိတ်' }, lines: [line('SNL', 'SN10')], interchange: false },
  { stationId: 106, name: { en: 'Synthetic Busy', my: 'ဆင်သက်တစ် လူစည်' }, lines: [line('SEL', 'SE6')], interchange: false },
];

/** A region with two towns, and a region without any. */
const areas = [
  { areaId: 1, type: 'region', parentId: null, name: { en: 'Synthetic Central', my: 'ဆင်သက်တစ် အလယ်ပိုင်း' } },
  { areaId: 2, type: 'planning_area', parentId: 1, name: { en: 'Central Town', my: 'အလယ်မြို့' } },
  { areaId: 3, type: 'planning_area', parentId: 1, name: { en: 'Harbour Town', my: null } },
  { areaId: 4, type: 'region', parentId: null, name: { en: 'Synthetic East', my: 'ဆင်သက်တစ် အရှေ့ပိုင်း' } },
];

export const listingId = (n) => `00000000-0000-7000-8000-${String(n).padStart(12, '0')}`;
export const GONE_ID = listingId(900);
export const HIDDEN_ID = listingId(901);
const FAILING_ID = listingId(902);
const NO_BASIS_ID = listingId(903);
/** Listings removed during a test run (POST /__remove/{id}). */
const removed = new Set();
const TOTAL = 25;

/** A tiny synthetic JPEG (1x1). */
const JPEG = Buffer.from('/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD8qqKKKAP/2Q==', 'base64');
/** Listing 3 has three photos; the others have none. */
export const photoId = (n) => `00000000-0000-7000-8000-0000000ff${String(n).padStart(3, '0')}`;
const photosOf = (n) => (n === 3 ? [photoId(1), photoId(2), photoId(3)] : []);

/** Listing 1 states Wi-Fi and one that is no longer offered. */
const amenityGroups = [
  { key: 'room', name: { en: 'In the room', my: 'အခန်းတွင်း' }, amenities: [{ id: 1, name: { en: 'Air conditioning', my: 'အဲကွန်း' }, active: true }, { id: 2, name: { en: 'Fan', my: null }, active: true }] },
  { key: 'home', name: { en: 'In the home', my: 'အိမ်တွင်း' }, amenities: [{ id: 6, name: { en: 'Wi-Fi', my: 'ဝိုင်ဖိုင် (Wi-Fi)' }, active: true }, { id: 9, name: { en: 'Old cooker', my: null }, active: false }] },
];

function item(n) {
  return {
    listingId: listingId(n),
    title: { en: `Synthetic room ${n}`, my: `ဆင်သက်တစ် အခန်း ${n}` },
    propertyType: 'hdb',
    flatType: 'four_room',
    arrangement: 'whole_room',
    roomTypes: ['common'],
    bathroomTypes: ['shared'],
    furnishing: ['full'],
    bedTypes: ['single'],
    // Item 25 has no known basis: the site must not show it (K-75).
    price: { amount: `${800 + n}.00`, currency: 'SGD', basis: n === 25 ? 'unknown' : 'per_room', period: 'monthly' },
    deposit: { status: 'required', amount: { amount: '800.00', currency: 'SGD' }, amountDerived: false },
    agentFee: { status: 'none', amount: null },
    utilities: 'included',
    costEstimate: { monthly: null, moveIn: null, complete: false },
    occupancy: { max: 2, current: 1, availableSpaces: 1 },
    houseRules: { ownerStaying: 'yes', cooking: 'light', smoking: 'not_allowed', visitors: 'unknown', pets: 'unknown', forGender: ['unknown', 'female', 'male', 'both'][n] ?? 'unknown' },
    lease: { availableFrom: n === 2 ? '2026-01-15' : '2040-01-15', minMonths: 6, maxMonths: null, termsStated: true },
    amenityIds: [],
    advertiserType: n % 3 === 0 ? 'agent' : 'owner',
    contactVerified: n % 2 === 0,
    photoCount: photosOf(n).length,
    coverPhotoId: photosOf(n)[0] ?? null,
    photoIds: photosOf(n),
    listedAt: '2026-12-01T00:00:00Z',
    updatedAt: '2026-12-01T00:00:00Z',
    availabilityConfirmedAt: null,
    score: '0.5000',
    nearestStation: { stationId: 101, name: stations[0].name, codes: ['SN1', 'SE4'], lineColours: ['#D42E12', '#009645'], distanceM: n === 7 ? null : 400 + n * 10, straightLine: true },
  };
}

function detail(n) {
  return {
    id: listingId(n),
    number: 100000 + n,
    views: n === 3 ? 25 : null,
    countryCode: 'SG',
    state: 'active',
    title: { en: `Synthetic room ${n}`, my: `ဆင်သက်တစ် အခန်း ${n}` },
    description: { en: 'A synthetic description.\nSecond line <script>window.__xss = 1</script>', my: null },
    propertyType: n === 7 ? 'landed' : 'hdb',
    flatType: n === 7 ? 'not_applicable' : 'four_room',
    floorAreaSqm: 90.5,
    ...(n === 1 && { floorLevel: 'high' }),
    ownerStaying: 'yes',
    arrangement: 'whole_room',
    rooms: [{ roomType: 'common', bathroomType: 'shared', bedType: 'single', furnishing: 'full', maxOccupancy: 1 }],
    price: { amount: 800 + n, currency: 'SGD', basis: 'per_room', period: 'monthly' },
    deposit: { status: 'required', amount: null, months: 1 },
    agentFee: { status: 'unknown', amount: null },
    utilities: { status: 'separate', amount: 60 },
    occupancy: { max: 3, current: 2, available: 1 },
    lease: { availableFrom: n === 2 ? '2026-01-15' : '2040-01-15', minMonths: 6, maxMonths: 12 },
    houseRules: { cooking: 'light', smoking: 'not_allowed', visitors: 'unknown', pets: 'not_allowed', forGender: n === 1 ? 'female' : 'unknown', ...(n === 1 && { couples: 'yes', aircon: 'limited_hours' }) },
    amenityIds: n === 1 ? [6, 9] : [],
    // Item 7 is a landed house: the API gives only its town.
    address: n === 7 ? { street: null, building: null, town: { en: 'Synthetic Town', my: 'ဆင်သက်တစ် မြို့' } } : { street: 'Synthetic Avenue 1', building: 'Synthetic Court', town: null },
    contactChannels: n === 3 ? ['in_app_chat', 'whatsapp'] : ['in_app_chat'],
    photos: photosOf(n).map((id) => ({ id })),
    advertiser: { type: 'agent', ceaNumber: 'R000000Z', ceaNumberStatus: 'declared', contactVerified: true, ...(n === 3 && { contacts: ['whatsapp'] }) },
    publishedAt: '2026-12-01T00:00:00Z',
    repostedAt: null,
    expiresAt: '2027-01-01T00:00:00Z',
    availabilityConfirmedAt: null,
  };
}

const stats = {};
const searches = [];

function send(res, status, body, headers = {}) {
  res.writeHead(status, { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json', ...headers });
  res.end(body === undefined ? '' : JSON.stringify(body));
}

const problem = (status, code) => ({ type: 'about:blank', status, code, title: code });

/** Who each call was made for: the X-Forwarded-For the website sent, or null. */
const visitors = [];
/** What the feedback form sent. */
const feedback = [];

const server = createServer((req, res) => {
  const url = new URL(req.url ?? '/', `http://localhost:${port}`);
  const key = `${req.method} ${url.pathname}`;
  stats[key] = (stats[key] ?? 0) + 1;
  const visitor = req.headers['x-forwarded-for'] ?? null;
  if (!url.pathname.startsWith('/__')) visitors.push([key, visitor]);
  let body = '';
  req.on('data', (chunk) => (body += chunk));
  req.on('end', () => {
    if (key === 'GET /__stats') return send(res, 200, stats);
    if (key === 'GET /__visitors') return send(res, 200, visitors);
    // A visitor who has used up the limit.
    if (visitor === '203.0.113.99') return setTimeout(() => send(res, 429, problem(429, 'rate_limited')), 1000);
    if (key === 'GET /__searches') return send(res, 200, searches);
    if (key === 'POST /feedback/v1') {
      const field = (name) => new RegExp(`name="${name}"(?:; filename="([^"]*)")?[^\\r]*(?:\\r\\n[^\\r]+)*\\r\\n\\r\\n([\\s\\S]*?)\\r\\n--`).exec(body);
      const text = field('text')?.[2];
      if (text === 'fail') return send(res, 429, problem(429, 'feedback.daily_limit'));
      feedback.push({ topic: field('topic')?.[2], text, email: field('email')?.[2], language: field('language')?.[2], screenshot: field('screenshot')?.[1] ?? null, website: field('website') !== null });
      return send(res, 201, {});
    }
    if (key === 'GET /__feedback') return send(res, 200, feedback);
    const remove = /^\/__remove\/([0-9a-f-]{36})$/.exec(url.pathname);
    if (req.method === 'POST' && remove) {
      removed.add(remove[1]);
      return send(res, 200, { removed: remove[1] });
    }
    if (key === 'GET /search/v1/transit/directory') return url.searchParams.get('country') === 'SG' ? send(res, 200, { items: stations }) : send(res, 400, problem(400, 'search.invalid_query'));
    if (key === 'GET /search/v1/areas') return send(res, 200, { items: areas });
    if (key === 'GET /listings/v1/amenities') return send(res, 200, { groups: amenityGroups });
    if (key === 'POST /location/v1/search-points') {
      const { postalCode } = JSON.parse(body);
      if (postalCode === '999999') return send(res, 404, problem(404, 'location.postal_code_not_found'));
      if (postalCode === '888888') return send(res, 503, problem(503, 'location.address_service_unavailable'));
      return send(res, 200, { countryCode: 'SG', postalCode, latitude: 1.301, longitude: 103.812 });
    }
    if (key === 'GET /search/v1/transit/lines') return send(res, 200, { items: lines });
    if (key === 'GET /search/v1/sitemap/listings') {
      const page = Number(url.searchParams.get('page') ?? 0);
      if (!Number.isInteger(page) || page < 0) return send(res, 400, problem(400, 'search.invalid_query'));
      const items = page === 0 ? Array.from({ length: TOTAL }, (_, i) => ({ listingId: listingId(i + 1), updatedAt: '2026-12-01T00:00:00Z' })) : [];
      return send(res, 200, { items, page, pageCount: 1, pageSize: 10000 });
    }

    const card = /^\/search\/v1\/listings\/00000000-0000-7000-8000-0*(\d+)$/.exec(url.pathname);
    if (req.method === 'GET' && card) return send(res, 200, item(Number(card[1])));

    if (key === 'POST /search/v1/listings') {
      let filter;
      try {
        filter = JSON.parse(body);
      } catch {
        return send(res, 400, problem(400, 'search.invalid_filter'));
      }

      searches.push({ filter, query: Object.fromEntries(url.searchParams), language: req.headers['accept-language'] ?? null });
      const cursor = url.searchParams.get('cursor');
      if (cursor === 'stale') return send(res, 409, problem(409, 'search.stale_cursor'));
      if (cursor === 'forged') return send(res, 400, problem(400, 'search.invalid_cursor'));
      if (filter?.location?.stations?.includes(105)) return send(res, 200, { items: [], nextCursor: null, sort: filter.sort, asOf: '2026-12-20T00:00:00Z', suggestions: [] });
      if (filter?.location?.stations?.includes(106)) return send(res, 429, problem(429, 'rate_limited'));
      const from = cursor === 'c2' ? 20 : 0;
      const items = Array.from({ length: Math.min(20, TOTAL - from) }, (_, i) => ({
        ...item(from + i + 1),
        distanceFromPointM: filter?.location?.point ? 900 + (from + i) * 100 : null,
      }));
      return send(res, 200, { items, nextCursor: cursor === 'c2' ? null : 'c2', sort: filter.sort, asOf: '2026-12-20T00:00:00Z', suggestions: [] });
    }

    const photo = /^\/media\/v1\/photos\/([0-9a-f-]{36})\/(thumb|medium|large)$/.exec(url.pathname);
    if (req.method === 'GET' && photo) {
      // As the API: public only while a live listing shows it.
      if (!photosOf(3).includes(photo[1]) || removed.has(listingId(3))) return send(res, 404, problem(404, 'media.not_found'));
      res.writeHead(200, { 'Content-Type': 'image/jpeg', 'Cache-Control': 'public, max-age=300' });
      return res.end(JPEG);
    }

    const m = /^\/listings\/v1\/listings\/([0-9a-f-]{36})$/.exec(url.pathname);
    if (req.method === 'GET' && m) {
      if (m[1] === GONE_ID || removed.has(m[1])) return send(res, 410, { ...problem(410, 'listing.no_longer_available'), ...(m[1] === GONE_ID && { areaId: 3 }) });
      if (m[1] === FAILING_ID) return send(res, 503, problem(503, 'unavailable'));
      if (m[1] === NO_BASIS_ID) return send(res, 200, { ...detail(3), id: NO_BASIS_ID, price: { amount: 900, currency: 'SGD', basis: 'unknown', period: 'monthly' } });
      const n = Number(m[1].slice(-12));
      return n >= 1 && n <= TOTAL ? send(res, 200, detail(n)) : send(res, 404, problem(404, 'listing.not_found'));
    }

    // The link of a suspended person (ADR-0032): one letter 43 times is a link, "b" fails while downloading.
    const link = /^\/profile\/v1\/data-link\/(check|export|deletion|deletion\/cancel)$/.exec(url.pathname);
    if (req.method === 'POST' && link) {
      const token = JSON.parse(body).token;
      const good = token === 'a'.repeat(43);
      if (!good && token !== 'b'.repeat(43)) return send(res, 404, problem(404, 'data_link.invalid'));
      if (link[1] === 'export') {
        if (!good) return send(res, 429, problem(429, 'data_link.download_limit'));
        res.writeHead(200, { 'Content-Type': 'application/zip' });
        return res.end('synthetic zip');
      }
      return send(res, 200, { expiresAt: '2026-12-30T04:00:00Z', deletionScheduledFor: link[1] === 'deletion' ? '2027-01-10T04:00:00Z' : null });
    }

    send(res, 404, problem(404, 'not_found'));
  });
});

server.listen(port, '127.0.0.1', () => console.log(`fake API on http://127.0.0.1:${port}`));
