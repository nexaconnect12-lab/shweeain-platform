// A fake Core.Api admin API for the admin portal's end-to-end tests, following the contract in
// src/Services/Core/ShweEain.Core.Api/Admin/AdminEndpoints.cs (and the listing and wanted moderation groups). Synthetic
// data only. It checks that a bearer token is present, issued to the admin client with acr = mfa (it does not verify
// signatures: the portal does, and the real API does again). Test controls: GET /__requests, POST /__reset,
// POST /__seed-audit {"count"} (adds synthetic audit entries to page through).
// Modelled refusals: own ad, own case (admin.own_case), protected staff, a stale cursor (admin.invalid_cursor), the
// identity provider failing during a suspension (502 admin.enforcement_failed) and note codes (admin.note_*).
import { createServer } from 'node:http';

const port = Number(process.env.FAKE_API_PORT ?? 5197);
/** Audit entries per page (the real API: Admin:AuditPageSize); small so the tests can page. */
const auditPageSize = Number(process.env.FAKE_API_AUDIT_PAGE_SIZE ?? 20);
export const ADMIN = '00000000-0000-4000-8000-0000000000a1';
export const NO_ACCESS = '00000000-0000-4000-8000-0000000000c3';
const id = (prefix, n) => `${prefix}-0000-7000-8000-${String(n).padStart(12, '0')}`;
export const LISTING = id('00000000', 1);
export const LISTING_2 = id('00000000', 2);
export const LISTING_ACTIVE = id('00000000', 3);
export const LISTING_OWN = id('00000000', 4);
export const LISTING_PAUSED = id('00000000', 5);
export const WANTED = id('00000001', 1);
export const CASE_LISTING = id('00000002', 1);
export const CASE_CONVERSATION = id('00000002', 2);
export const CASE_CLOSED = id('00000002', 3);
export const CASE_OWN = id('00000002', 4);
export const USER = id('00000003', 1);
export const REPORTER = id('00000003', 2);
export const STAFF = id('00000003', 3);
/** Suspending this account fails at the identity provider after the suspension was recorded. */
export const USER_IDP_FAILS = id('00000003', 4);
export const SUSPENDED_ADMIN = '00000000-0000-4000-8000-0000000000a9';
let verifications = [];

/** May look at master data but not change it (a moderator). */
export const VIEWER = '00000000-0000-4000-8000-0000000000b2';
const PERMISSIONS = ['admin.access', 'audit.view', 'listing.moderate', 'masterdata.manage', 'masterdata.view', 'reports.handle', 'reports.view', 'settings.manage', 'statistics.view', 'users.suspend', 'users.view', 'wanted.moderate'];
let state;
let master;

const text = (en, my = null) => ({ en, my });
function masterSeed() {
  const base = { editedAt: null, revision: 700 };
  return {
    lines: [
      { ...base, id: 1, code: 'RDL', transportType: 'mrt', colour: '#D42E12', name: text('Synthetic Red Line'), sortOrder: 1 },
      { ...base, id: 2, code: 'GRL', transportType: 'mrt', colour: '#009645', name: text('Synthetic Green Line'), sortOrder: 2 },
    ],
    stations: [
      { ...base, id: 1, key: 'SYN-STN-ALDER', name: text('Alder', 'အယ်ဒါ'), latitude: 1.3, longitude: 103.72, openedOn: '1990-03-01', closedOn: null, lines: [{ lineCode: 'RDL', stationCode: 'RD2', sequence: 2 }] },
      { ...base, id: 2, key: 'SYN-STN-BIRCH', name: text('Birch'), latitude: 1.3, longitude: 103.74, openedOn: '2090-01-01', closedOn: null, lines: [{ lineCode: 'GRL', stationCode: 'GR1', sequence: 1 }] },
      { ...base, id: 3, key: 'SYN-STN-CEDAR', name: text('Cedar'), latitude: 1.3, longitude: 103.76, openedOn: '1990-03-01', closedOn: '2020-01-01', lines: [{ lineCode: 'RDL', stationCode: 'RD3', sequence: 3 }] },
    ],
    areas: [
      { ...base, id: 1, key: 'SYN-WEST', type: 'region', name: text('Synthetic West Region'), parentKey: null },
      { ...base, id: 2, key: 'SYN-WESTGATE', type: 'planning_area', name: text('Synthetic Westgate'), parentKey: 'SYN-WEST' },
    ],
    amenities: [{ ...base, id: 1, key: 'aircon', categoryKey: 'room', name: text('Air conditioning'), isActive: true, sortOrder: 1 }],
  };
}

/** Several ads of a review queue (BulkRejection.cs): each is decided on its own and reported with its own code. */
const BULK_LIMIT = 20;
function rejectSeveral(res, isListing, body, who, corr) {
  const ids = [...new Set(Array.isArray(body?.ids) ? body.ids : [])];
  if (ids.length === 0 || ids.length > BULK_LIMIT) return send(res, 400, { title: 'One or more validation errors occurred.', status: 400, errors: { ids: [`ids has 1 to ${BULK_LIMIT} ads.`] } });
  if (!MODERATION_REASONS.includes(body.reason)) return send(res, 400, { title: 'One or more validation errors occurred.', status: 400, errors: { reason: ['reason is misleading, prohibited, …'] } });
  const results = ids.map((id) => {
    const item = (isListing ? state.listings : state.wanted).get(id);
    if (!item) return { id, code: isListing ? 'listing.not_found' : 'wanted.not_found' };
    if ((isListing ? item.advertiserId : item.ownerId) === who.sub) return { id, code: isListing ? 'listing.own_listing' : 'wanted.own_ad' };
    if ((isListing ? item.state : item.request.state) !== 'pending_review') return { id, code: isListing ? 'listing.invalid_state' : 'wanted.invalid_state' };
    if (isListing) item.state = item.listing.state = 'rejected';
    else item.request.state = 'rejected';
    audit(who.sub, isListing ? 'listing.rejected' : 'wanted.rejected', isListing ? 'listing' : 'wanted_request', id, body.reason, body.note ?? null, corr);
    return { id, code: null };
  });
  return send(res, 200, { results });
}

/** The staff lists of all ads (AdSearchQuery.cs): newest first; an ID in the text finds an ad in any state, or an account's. */
const ADS_PAGE = 2;
function searchAds(res, isListing, query) {
  const q = (query.get('q') ?? '').trim();
  const uuid = /[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}/i.exec(q)?.[0];
  const states = query.get('state') ? [query.get('state')] : ['active', 'paused'];
  const found = [...(isListing ? state.listings : state.wanted).values()]
    .map((item) => {
      const at = isListing ? item.listing : item.request;
      const words = isListing ? item.listing.title : item.request.ad.description;
      return { id: isListing ? item.listing.id : item.request.ad.id, owner: isListing ? item.advertiserId : item.ownerId, state: isListing ? item.state : item.request.state, words, at, item };
    })
    .filter((a) => (uuid ? a.id === uuid || (a.owner === uuid && states.includes(a.state)) : states.includes(a.state)))
    .filter((a) => uuid || !q || `${a.words.en ?? ''}\n${a.words.my ?? ''}`.toLowerCase().includes(q.toLowerCase()))
    .filter((a) => !query.get('cursor') || a.id < query.get('cursor'))
    .sort((a, b) => (a.id < b.id ? 1 : -1));
  const page = found.slice(0, ADS_PAGE);
  return send(res, 200, {
    items: page.map((a) =>
      isListing
        ? { listingId: a.id, title: a.words, state: a.state, advertiserId: a.owner, createdAt: a.at.publishedAt ?? '2026-12-01T00:00:00Z', publishedAt: a.at.publishedAt ?? null, expiresAt: a.at.expiresAt ?? null }
        : { ownerId: a.owner, request: a.item.request },
    ),
    nextCursor: found.length > ADS_PAGE ? page.at(-1).id : null,
  });
}

/** Master data (MasterDataEndpoints.cs): unknown fields, missing rights, taken keys and stale revisions are refused. */
function masterData(req, res, rest, body, who, corr) {
  if (req.method === 'GET' && rest === 'location') return send(res, 200, { lines: master.lines, stations: master.stations, areas: master.areas });
  if (req.method === 'GET' && rest === 'amenities') return send(res, 200, { categories: [{ key: 'room', name: text('In the room') }], amenities: master.amenities });
  const m = /^(stations|lines|areas|amenities)(?:\/(\d+))?$/.exec(rest);
  if (req.method !== 'POST' || !m) return problem(res, 404, 'not_found', 'Not found.');
  if (who.sub === VIEWER) return problem(res, 403, 'auth.forbidden', 'Forbidden.');
  const kind = m[1];
  const own = {
    stations: ['key', 'latitude', 'longitude', 'openedOn', 'closedOn', 'lines'],
    lines: ['code', 'transportType', 'colour', 'sortOrder'],
    areas: ['key', 'type', 'parentKey'],
    amenities: ['key', 'categoryKey', 'isActive', 'sortOrder'],
  }[kind];
  if (!body || Object.keys(body).some((k) => ![...own, 'revision', 'nameEn', 'nameMy'].includes(k))) return send(res, 400, { title: 'Unknown fields.', status: 400, errors: { body: ['The request has unknown fields.'] } });
  if (kind === 'stations' && (typeof body.latitude !== 'number' || body.latitude < 1 || body.latitude > 2)) return problem(res, 422, 'location.station_too_far', 'This point is more than 10 km from every other station. Check latitude and longitude.');
  const id = kind === 'lines' ? 'code' : 'key';
  const { nameEn, nameMy, revision, ...values } = body;
  let record = m[2] ? master[kind].find((r) => r.id === Number(m[2])) : null;
  if (m[2] && !record) return problem(res, 404, 'location.not_found', 'The record was not found.');
  if (record && record.revision !== revision) return problem(res, 409, 'location.changed', 'Someone else changed this record in the meantime.');
  if (!record && master[kind].some((r) => r[id] === body[id])) return problem(res, 409, 'location.key_taken', 'It already exists.');
  const created = !record;
  if (created) {
    record = { id: master[kind].length + 1, revision: 700 };
    master[kind].push(record);
  }

  const before = JSON.stringify({ ...record });
  Object.assign(record, values, { name: text(nameEn, nameMy ?? null) });
  if (!created && JSON.stringify(record) === before) return send(res, 200, { id: record.id, key: record[id], summary: null });
  Object.assign(record, { revision: record.revision + 1, editedAt: '2026-12-25T02:00:00Z' });
  audit(who.sub, `${{ stations: 'station', lines: 'transit_line', areas: 'area', amenities: 'amenity' }[kind]}.${created ? 'created' : 'changed'}`, 'station', record[id], null, 'Synthetic change', corr);
  return send(res, 200, { id: record.id, key: record[id], summary: 'Synthetic change' });
}
/** AI help (SettingsEndpoints.cs). */
let aiSettings;
const aiSettingsSeed = () => ({
  revision: 0, changedAt: null, changedBy: null, enabled: true, monthlyBudgetUsd: 5, requestsPerDay: 5,
  limits: { monthlyBudgetUsd: { min: 1, max: 100 }, requestsPerDay: { min: 1, max: 50 } },
  service: { configured: true, sample: false, model: 'claude-opus-5-6' }, thisMonth: { requests: 12, costUsd: 0.86 },
});
function aiHelp(req, res, body, who, corr) {
  if (who.sub === VIEWER) return problem(res, 403, 'auth.forbidden', 'Forbidden.');
  if (req.method === 'GET') return send(res, 200, aiSettings);
  const { revision, enabled, monthlyBudgetUsd, requestsPerDay, ...rest } = body ?? {};
  if (Object.keys(rest).length > 0 || typeof enabled !== 'boolean' || ![revision, monthlyBudgetUsd, requestsPerDay].every(Number.isInteger)) return send(res, 400, { title: 'Invalid.', status: 400, errors: { settings: ['Every setting is required.'] } });
  if (monthlyBudgetUsd > 100 || requestsPerDay > 50) return problem(res, 422, 'settings.out_of_range', 'Out of range.');
  if (revision !== aiSettings.revision) return problem(res, 409, 'settings.changed', 'Someone else changed the settings.');
  aiSettings = { ...aiSettings, revision: revision + 1, changedAt: '2026-12-25T02:00:00Z', changedBy: who.sub, enabled, monthlyBudgetUsd, requestsPerDay };
  audit(who.sub, 'settings.ai_changed', 'settings', 'ai', null, 'Synthetic change', corr);
  return send(res, 200, { summary: 'Synthetic change' });
}
/** Ad rules (SettingsEndpoints.cs). */
let adRules;
const adRulesSeed = () => ({
  revision: 0, changedAt: null, changedBy: null,
  listing: { validityDays: 30, repostHours: 24, reminderDays: 3, review: 'flagged', reviewFirstAd: true, maxDrafts: 10, maxPhotos: 12, daysAfterMoveIn: 7, maxDays: 90, checkDays: 14, answerDays: 7 },
  wanted: { validityDays: 30, repostHours: 24, review: 'flagged', maxOpenAds: 3, daysAfterMoveIn: 7, maxDays: 90 },
  limits: { validityDays: { min: 7, max: 90 }, repostHours: { min: 1, max: 168 }, reminderDays: { min: 0, max: 14 }, maxDrafts: { min: 1, max: 50 }, maxPhotos: { min: 1, max: 30 }, maxOpenAds: { min: 1, max: 20 }, daysAfterMoveIn: { min: 0, max: 30 }, maxDays: { min: 7, max: 180 }, checkDays: { min: 0, max: 60 }, answerDays: { min: 1, max: 30 } },
});
function settings(req, res, body, who, corr) {
  if (who.sub === VIEWER) return problem(res, 403, 'auth.forbidden', 'Forbidden.');
  if (req.method === 'GET') return send(res, 200, adRules);
  const { revision, listing, wanted, ...rest } = body ?? {};
  const same = (a, b) => JSON.stringify(Object.keys(a ?? {}).sort()) === JSON.stringify(Object.keys(b).sort());
  if (Object.keys(rest).length > 0 || !Number.isInteger(revision) || !same(listing, adRules.listing) || !same(wanted, adRules.wanted)) return send(res, 400, { title: 'Invalid.', status: 400, errors: { rules: ['Every rule is required.'] } });
  if (listing.maxDays < listing.validityDays || wanted.maxDays < wanted.validityDays) return problem(res, 422, 'settings.max_days_too_short', 'Too short.');
  if (listing.reminderDays >= listing.validityDays) return problem(res, 422, 'settings.reminder_too_long', 'Too long.');
  if (revision !== adRules.revision) return problem(res, 409, 'settings.changed', 'Someone else changed the rules.');
  adRules = { ...adRules, revision: revision + 1, changedAt: '2026-12-25T02:00:00Z', changedBy: who.sub, listing, wanted };
  audit(who.sub, 'settings.ad_rules_changed', 'settings', 'ad_rules', null, 'Synthetic change', corr);
  return send(res, 200, { summary: 'Synthetic change' });
}
/** Statistics (StatisticsEndpoints.cs): 2026-10 answers as when Search.Api is down, 2026-11 is from before counting began. */
function statistics(res, url, who) {
  if (who.sub === VIEWER) return problem(res, 403, 'auth.forbidden', 'Forbidden.');
  const period = url.searchParams.get('period') ?? '30d';
  const months = ['2026-12', '2026-11', '2026-10'];
  if (!['7d', '30d', ...months].includes(period)) return send(res, 400, { title: 'Invalid.', status: 400, errors: { period: ['Unknown period.'] } });
  const down = period === '2026-10';
  if (period === '2026-11') {
    return send(res, 200, { period, from: '2026-11-01', to: '2026-11-01', months, searches: { hideBelow: 10, countedFrom: '2026-12-23', total: null, noResult: null, places: [] }, days: [{ day: '2026-11-01', searches: null, newListings: 0, newWanted: 0, rented: 0, reports: 0 }], reportReasons: [] });
  }
  const empty = { newListings: 0, newWanted: 0, rented: 0, reports: 0 };
  return send(res, 200, {
    period, from: '2026-12-22', to: '2026-12-24', months,
    searches: down ? null : { hideBelow: 10, countedFrom: '2026-12-23', total: 1204, noResult: null, places: [{ kind: 'station', place: '1', nameEn: 'Alder', nameMy: null, searches: 820 }, { kind: 'station', place: '2', nameEn: 'Birch', nameMy: null, searches: 41 }] },
    days: [
      { day: '2026-12-22', searches: null, ...empty },
      { day: '2026-12-23', searches: null, ...empty },
      { day: '2026-12-24', searches: down ? null : 1204, newListings: 4, newWanted: 1, rented: 1, reports: 2 },
    ],
    reportReasons: [{ reason: 'scam', count: 2 }],
  });
}
let requests;

/** A tiny synthetic JPEG (1x1). */
const JPEG = Buffer.from('/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD8qqKKKAP/2Q==', 'base64');
export const PHOTOS = [id('00000005', 1), id('00000005', 2)];
/** An ad's photo that is stored but not readable (an old ad's, or someone else's). */
export const PHOTO_HIDDEN = id('00000005', 9);

function listing(n, listingState, advertiserId, reasons, photos = []) {
  return {
    state: listingState,
    reviewReasons: reasons,
    advertiserId,
    listing: {
      id: id('00000000', n),
      number: 100000 + n,
      countryCode: 'SG',
      state: listingState,
      title: { en: `Synthetic room ${n}`, my: `ဆင်သက်တစ် အခန်း ${n}` },
      description: { en: 'A synthetic description.\n<script>window.__xss = 1</script>', my: 'ဆင်သက်တစ် ဖော်ပြချက်' },
      propertyType: 'hdb',
      flatType: 'four_room',
      floorAreaSqm: null,
      floorLevel: 'high',
      ownerStaying: 'yes',
      arrangement: 'whole_room',
      rooms: [{ roomType: 'common', bathroomType: 'shared', bedType: 'single', furnishing: 'full', maxOccupancy: 1 }],
      price: { amount: 800 + n, currency: 'SGD', basis: 'per_room', period: 'monthly' },
      deposit: { status: 'required', amount: null, months: 1 },
      agentFee: { status: 'unknown', amount: null },
      utilities: { status: 'separate', amount: 60 },
      occupancy: { max: 2, current: 1, available: 1 },
      lease: { availableFrom: '2027-01-15', minMonths: 6, maxMonths: null },
      houseRules: { cooking: 'light', smoking: 'not_allowed', visitors: 'unknown', pets: 'unknown', forGender: 'female', couples: 'yes', aircon: 'limited_hours' },
      amenityIds: [],
      address: { street: 'Synthetic Street 1', building: null },
      contactChannels: ['in_app_chat'],
      advertiser: { type: 'owner', ceaNumber: null, ceaNumberStatus: null, contactVerified: false },
      photos: photos.map((p) => ({ id: p })),
      publishedAt: listingState === 'active' ? '2026-12-01T00:00:00Z' : null,
      repostedAt: null,
      expiresAt: null,
      availabilityConfirmedAt: null,
    },
    submittedAt: '2026-12-20T02:00:00Z',
  };
}

function reportCase(caseId, kind, subjectId, extra = {}) {
  return {
    id: caseId,
    subjectKind: kind,
    subjectId,
    reportedUserId: USER,
    status: 'open',
    urgent: false,
    overdue: false,
    openedAt: '2026-12-19T01:00:00Z',
    lastReportAt: '2026-12-19T03:00:00Z',
    reportCount: 1,
    dueAt: '2026-12-22T01:00:00Z',
    closedAt: null,
    closedBy: null,
    outcome: null,
    note: null,
    ...extra,
  };
}

function reset() {
  master = masterSeed();
  adRules = adRulesSeed();
  aiSettings = aiSettingsSeed();
  requests = [];
  verifications = [];
  state = {
    appeals: appealSeed(),
    feedback: feedbackSeed(),
    listings: new Map([
      [LISTING, listing(1, 'pending_review', USER, ['first_listing', 'contact_details_in_text'], PHOTOS)],
      [LISTING_2, listing(2, 'pending_review', USER, ['duplicate_suspected'])],
      [LISTING_ACTIVE, listing(3, 'active', USER, [])],
      [LISTING_OWN, listing(4, 'pending_review', ADMIN, ['first_listing'])],
      [LISTING_PAUSED, listing(5, 'paused', USER, [], [PHOTO_HIDDEN])],
    ]),
    wanted: new Map([
      [
        WANTED,
        {
          ownerId: USER,
          request: {
            ad: {
              id: WANTED,
              kind: 'room_seeker',
              criteria: {
                stations: [{ id: 101, name: { en: 'Synthetic Harbourside', my: 'ဆင်သက်တစ် ဆိပ်ကမ်းဘေး' }, lines: ['SNL'] }],
                lineCodes: [],
                maxDistanceM: 800,
                budget: { max: 900, currency: 'SGD', basis: 'per_room' },
                maxDeposit: null,
                roomTypes: ['common'],
                arrangements: ['whole_room'],
                propertyTypes: ['hdb'],
                cooking: [],
                groupSize: 1,
                maxSharing: null,
                moveIn: '2027-02-01',
                flexibleDays: 7,
                leaseMonths: 12,
                preferredAmenityIds: [1, 99],
                areas: [{ id: 2, name: { en: 'Synthetic Westgate', my: null } }],
              },
              linkedListingId: null,
              lifestyle: { aboutMe: ['non_smoker'], lookingFor: [] },
              description: { en: 'Synthetic seeker looking for a common room.', my: null },
              contactChannels: ['in_app_chat'],
              postedAt: null,
              mine: false,
            },
            state: 'pending_review',
            version: 1,
            reviewReasons: ['link_in_text'],
            commands: [],
            createdAt: '2026-12-20T01:00:00Z',
            updatedAt: '2026-12-20T01:00:00Z',
            publishedAt: null,
            expiresAt: null,
            repostAvailableAt: null,
            repostCount: 0,
          },
        },
      ],
    ]),
    cases: new Map([
      [CASE_LISTING, reportCase(CASE_LISTING, 'listing', LISTING_ACTIVE, { urgent: true, reportCount: 3 })],
      [CASE_CONVERSATION, reportCase(CASE_CONVERSATION, 'conversation', id('00000004', 1), { overdue: true })],
      [CASE_OWN, reportCase(CASE_OWN, 'listing', LISTING_OWN, { reportedUserId: ADMIN })],
      [CASE_CLOSED, reportCase(CASE_CLOSED, 'wanted_request', WANTED, { status: 'dismissed', closedAt: '2026-12-19T05:00:00Z', closedBy: ADMIN, note: 'Synthetic note' })],
    ]),
    suspensions: [],
    audit: [],
  };
}

reset();

function audit(actorId, action, targetKind, targetId, reason = null, details = null, correlationId = null) {
  const sequence = state.audit.length + 1;
  state.audit.push({
    sequence,
    occurredAt: new Date().toISOString(),
    actorId,
    actorRoles: ['admin'],
    action,
    targetKind,
    targetId,
    reason,
    details,
    correlationId,
    hash: `${String(sequence).padStart(4, '0')}${'ab'.repeat(30)}`,
  });
}

/** FreeText.Clean in the real API: control characters (other than tab and line breaks) are refused. */
function noteProblem(note) {
  if (typeof note !== 'string') return null;
  if (note.trim().length > 1000) return 'admin.note_too_long';
  return /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/.test(note) ? 'admin.note_invalid_characters' : null;
}

function send(res, status, body) {
  const problem = status >= 400;
  res.writeHead(status, { 'Content-Type': problem ? 'application/problem+json' : 'application/json', 'Cache-Control': 'no-store' });
  res.end(body === undefined ? '' : JSON.stringify(body));
}

const problem = (res, status, code, title) => send(res, status, { type: 'about:blank', title, status, code });

function claims(req) {
  const header = req.headers.authorization ?? '';
  const match = /^Bearer ([A-Za-z0-9_-]+)\.([A-Za-z0-9_-]+)\.([A-Za-z0-9_-]+)$/.exec(header);
  if (!match) return null;
  try {
    const payload = JSON.parse(Buffer.from(match[2], 'base64url').toString('utf8'));
    if (payload.azp !== 'shweeain-admin' || payload.acr !== 'mfa' || typeof payload.exp !== 'number' || payload.exp * 1000 < Date.now()) return null;
    return payload;
  } catch {
    return null;
  }
}

async function readJson(req) {
  const chunks = [];
  for await (const c of req) chunks.push(c);
  const text = Buffer.concat(chunks).toString('utf8');
  return text ? JSON.parse(text) : {};
}

const MODERATION_REASONS = ['misleading', 'prohibited', 'duplicate', 'discriminatory', 'scam', 'poor_quality', 'already_rented', 'other'];

/** Errors inside the app (AppErrorEndpoints.cs). */
const APP_ERRORS = [
  { id: id('0000000a', 1), platform: 'android', build: 30, kind: 'type_error', page: '/search/listing/:id', trace: "build_id: '0123456789abcdef'\n#00 abs 00000000004a2b10 virt 00000000004a2b10 _kDartIsolateSnapshotInstructions+0x1e2b10", count: 7, firstSeen: '2026-12-21T01:00:00Z', lastSeen: '2026-12-22T01:00:00Z' },
  { id: id('0000000a', 2), platform: 'ios', build: 6, kind: 'unreadable_answer', page: '/saved', trace: '#0      f (package:shweeain_mobile/a.dart:1:2)', count: 1, firstSeen: '2026-12-20T01:00:00Z', lastSeen: '2026-12-20T01:00:00Z' },
];

/** Feedback from the website (FeedbackEndpoints.cs): a page of one. */
function feedbackSeed() {
  const base = { email: null, language: 'my', hasScreenshot: false, createdAt: '2026-12-21T01:00:00Z', status: 'new', doneBy: null, doneAt: null };
  return [
    { ...base, id: id('00000009', 1), topic: 'problem', text: 'Synthetic: the map is empty.\n<b>မြေပုံ မပေါ်ပါ။</b>', email: 'someone@example.test', hasScreenshot: true },
    { ...base, id: id('00000009', 2), topic: 'idea', text: 'Synthetic: show the lift.', language: 'en' },
  ];
}
function feedback(req, res, url, rest, who, corr) {
  if (req.method === 'GET' && rest === '') {
    const all = state.feedback.filter((f) => f.status === (url.searchParams.get('status') ?? 'new'));
    const start = Number((url.searchParams.get('cursor') ?? 'page-0').replace('page-', ''));
    return send(res, 200, { items: all.slice(start, start + 1), nextCursor: start + 1 < all.length ? `page-${start + 1}` : null });
  }

  const m = /^\/([0-9a-f-]{36})(?:\/(screenshot|done|delete))?$/.exec(rest);
  const found = m && state.feedback.find((f) => f.id === m[1]);
  if (!found || (m[2] === 'screenshot' && !found.hasScreenshot)) return problem(res, 404, 'feedback.not_found', 'Feedback not found.');
  if (req.method === 'GET' && m[2] === 'screenshot') {
    res.writeHead(200, { 'Content-Type': 'image/jpeg', 'Cache-Control': 'no-store' });
    return res.end(JPEG);
  }

  if (req.method === 'POST' && m[2] === 'delete') {
    state.feedback = state.feedback.filter((f) => f !== found);
    audit(who.sub, 'feedback.deleted', 'feedback', m[1], null, null, corr);
    res.writeHead(204);
    return res.end();
  }

  if (req.method === 'POST' && m[2] === 'done' && found.status === 'new') {
    Object.assign(found, { status: 'done', doneBy: who.sub, doneAt: new Date().toISOString() });
    audit(who.sub, 'feedback.done', 'feedback', m[1], null, null, corr);
  }

  return send(res, 200, found);
}

/** Appeals (AppealEndpoints.cs): a page of one, and nobody decides about their own decision. */
function appealSeed() {
  const base = { userId: USER, decisionReason: 'scam', decisionAt: '2026-12-20T01:00:00Z', channel: 'app', createdAt: '2026-12-21T01:00:00Z', dueAt: '2026-12-28T01:00:00Z', overdue: false, status: 'open', closedAt: null };
  const detail = { explanation: 'Synthetic appeal: this is my own flat.', decisionBy: STAFF, recordedBy: null, closedBy: null, note: null };
  return [
    { appeal: { ...base, id: id('00000008', 1), subjectKind: 'listing', subjectId: LISTING_ACTIVE, overdue: true }, ...detail },
    { appeal: { ...base, id: id('00000008', 2), subjectKind: 'wanted_request', subjectId: id('00000001', 1) }, ...detail, decisionBy: ADMIN },
  ];
}
function appeals(req, res, url, rest, body, who, corr) {
  const view = (a) => ({ ...a, blocked: a.appeal.status === 'open' && a.decisionBy === who.sub ? 'same_decider' : null });
  if (req.method === 'GET' && rest === '') {
    const status = url.searchParams.get('status') ?? 'open';
    if (!['open', 'accepted', 'declined', 'closed'].includes(status)) return send(res, 400, { title: 'Invalid', status: 400, errors: { status: ['status is …'] } });
    const cursor = url.searchParams.get('cursor');
    if (cursor !== null && !/^page-\d{1,4}$/.test(cursor)) return problem(res, 400, 'admin.invalid_cursor', 'The cursor is invalid.');
    const all = state.appeals.filter((a) => a.appeal.status === status);
    const start = cursor ? Number(cursor.replace('page-', '')) : 0;
    return send(res, 200, { items: all.slice(start, start + 1).map((a) => a.appeal), nextCursor: start + 1 < all.length ? `page-${start + 1}` : null });
  }

  const m = /^\/([0-9a-f-]{36})(?:\/(accept|decline))?$/.exec(rest);
  const found = m && state.appeals.find((a) => a.appeal.id === m[1]);
  if (!found) return problem(res, 404, 'appeal.not_found', 'Appeal not found.');
  if (req.method === 'GET' && !m[2]) return send(res, 200, view(found));
  if (req.method !== 'POST' || !m[2]) return problem(res, 404, 'not_found', 'Not found.');
  if (!body || Object.keys(body).some((k) => k !== 'note')) return send(res, 400, { title: 'Unknown fields.', status: 400, errors: { body: ['The request has unknown fields.'] } });
  if (found.appeal.status !== 'open') return problem(res, 409, 'appeal.closed', 'This appeal is already decided.');
  if (found.decisionBy === who.sub) return problem(res, 403, 'appeal.same_decider', 'Somebody else decides.');
  Object.assign(found.appeal, { status: m[2] === 'accept' ? 'accepted' : 'declined', closedAt: new Date().toISOString(), overdue: false });
  Object.assign(found, { closedBy: who.sub, note: body.note ?? null });
  audit(who.sub, `appeal.${found.appeal.status}`, found.appeal.subjectKind, found.appeal.subjectId, null, `appeal=${m[1]}`, corr);
  return send(res, 200, view(found));
}

function user(userId) {
  const suspensions = state.suspensions.filter((s) => s.userId === userId);
  const active = suspensions.find((s) => s.active);
  return {
    userId,
    hasProfile: true,
    deleted: false,
    displayName: userId === USER ? 'Synthetic Advertiser' : 'Synthetic Member',
    language: 'my',
    createdAt: '2026-11-01T00:00:00Z',
    deletionScheduledFor: null,
    suspendedAt: active ? active.suspendedAt : null,
    advertiserKind: 'owner',
    hasCeaNumber: false,
    blockCount: 0,
    listings: userId === USER ? { pending_review: 2, active: 1 } : {},
    wantedRequests: userId === USER ? { pending_review: 1 } : {},
    suspensions,
    cases: [...state.cases.values()].filter((c) => c.reportedUserId === userId),
    appeals: state.appeals.filter((a) => a.appeal.userId === userId).map((a) => a.appeal),
  };
}

createServer(async (req, res) => {
  const url = new URL(req.url, `http://127.0.0.1:${port}`);
  const p = url.pathname;
  if (p === '/__requests') return send(res, 200, requests);
  if (p === '/__reset' && req.method === 'POST') {
    reset();
    return send(res, 204);
  }

  if (p === '/__seed-audit' && req.method === 'POST') {
    const { count = 0 } = await readJson(req).catch(() => ({}));
    for (let i = 0; i < Math.min(Number(count) || 0, 500); i += 1) audit(USER, 'listing.viewed', 'listing', LISTING, null, `Synthetic entry ${i + 1}`, null);
    return send(res, 204);
  }

  const body = req.method === 'POST' ? await readJson(req).catch(() => null) : undefined;
  requests.push({ method: req.method, path: p, query: url.search, body, correlationId: req.headers['x-correlation-id'] ?? null, authorized: Boolean(req.headers.authorization) });
  const who = claims(req);
  if (!who) return problem(res, 401, 'auth.unauthenticated', 'Sign in.');
  if (who.sub === NO_ACCESS) return problem(res, 403, 'auth.forbidden', 'Forbidden.');
  if (who.sub === SUSPENDED_ADMIN) return problem(res, 403, 'admin.actor_suspended', 'Your account is suspended.');
  if (req.method === 'GET' && p === '/admin/v1/statistics') return statistics(res, url, who);
  if (p === '/admin/v1/settings/ai') return aiHelp(req, res, body, who, req.headers['x-correlation-id'] ?? null);
  if (p === '/admin/v1/settings/ad-rules') return settings(req, res, body, who, req.headers['x-correlation-id'] ?? null);
  if (p.startsWith('/admin/v1/master-data/')) return masterData(req, res, p.slice('/admin/v1/master-data/'.length), body, who, req.headers['x-correlation-id'] ?? null);
  if (req.method === 'POST' && body && typeof body === 'object' && Object.keys(body).some((k) => !['reason', 'note', 'outcome', ...(p.endsWith('/appeals') ? ['explanation', 'receivedOn'] : []), ...(p.endsWith('/users/find') ? ['email'] : []), ...(/\/(listings|wanted)\/reject$/.test(p) ? ['ids'] : [])].includes(k))) {
    return send(res, 400, { title: 'Unknown fields.', status: 400, errors: { body: ['The request has unknown fields.'] } });
  }

  const noteCode = req.method === 'POST' ? noteProblem(body?.note) : null;
  if (noteCode) return problem(res, 400, noteCode, noteCode === 'admin.note_too_long' ? 'The text can be at most 1000 characters.' : 'The text contains characters that are not allowed.');

  const corr = req.headers['x-correlation-id'] ?? null;
  let m;

  if (req.method === 'GET' && (m = /^\/media\/v1\/photos\/([0-9a-f-]{36})\/(medium|large)$/.exec(p))) {
    if (!PHOTOS.includes(m[1])) return problem(res, 404, 'media.not_found', 'Photo not found.');
    res.writeHead(200, { 'Content-Type': 'image/jpeg', 'Cache-Control': 'private, no-store' });
    return res.end(JPEG);
  }

  if (req.method === 'GET' && p === '/admin/v1/me') return send(res, 200, { userId: who.sub, roles: ['admin'], permissions: who.sub === VIEWER ? PERMISSIONS.filter((x) => !['masterdata.manage', 'settings.manage', 'statistics.view'].includes(x)) : PERMISSIONS });
  if (req.method === 'GET' && p === '/admin/v1/dashboard') {
    const open = [...state.cases.values()].filter((c) => c.status === 'open');
    return send(res, 200, {
      pendingListings: 200,
      pendingWanted: [...state.wanted.values()].filter((w) => w.request.state === 'pending_review').length,
      pendingLimit: 200,
      openCases: open.length,
      urgentCases: open.filter((c) => c.urgent).length,
      overdueCases: open.filter((c) => c.overdue).length,
      openAppeals: state.appeals.filter((a) => a.appeal.status === 'open').length,
      newFeedback: state.feedback.filter((f) => f.status === 'new').length,
      overdueAppeals: state.appeals.filter((a) => a.appeal.overdue).length,
      activeSuspensions: state.suspensions.filter((s) => s.active).length,
    });
  }

  if (req.method === 'GET' && p === '/listings/v1/amenities') return send(res, 200, { groups: [{ key: 'room', name: { en: 'In the room', my: null }, amenities: master.amenities.map((a) => ({ id: a.id, key: a.key, name: { en: a.name.en, my: a.name.my ?? null }, active: a.isActive })) }] });
  if ((m = /^\/admin\/v1\/(listings|wanted)$/.exec(p)) && req.method === 'GET') return searchAds(res, m[1] === 'listings', new URL(req.url, 'http://x').searchParams);

  if (req.method === 'GET' && p === '/admin/v1/listings/review') {
    const items = [...state.listings.values()].filter((l) => l.state === 'pending_review').map((l) => ({ listingId: l.listing.id, title: l.listing.title, reviewReasons: l.reviewReasons, submittedAt: l.submittedAt }));
    return send(res, 200, { items, bulkLimit: BULK_LIMIT });
  }

  if ((m = /^\/admin\/v1\/(listings|wanted)\/([0-9a-f-]{36})$/.exec(p)) && req.method === 'GET') {
    const item = (m[1] === 'listings' ? state.listings : state.wanted).get(m[2]);
    if (!item) return problem(res, 404, m[1] === 'listings' ? 'listing.not_found' : 'wanted.not_found', 'Not found.');
    if (m[1] === 'listings') {
      const view = { ...item };
      delete view.submittedAt;
      return send(res, 200, view);
    }

    return send(res, 200, item);
  }

  if (req.method === 'GET' && p === '/admin/v1/wanted/review') {
    return send(res, 200, { items: [...state.wanted.values()].filter((w) => w.request.state === 'pending_review').map((w) => w.request), bulkLimit: BULK_LIMIT });
  }

  if ((m = /^\/admin\/v1\/(listings|wanted)\/reject$/.exec(p)) && req.method === 'POST') return rejectSeveral(res, m[1] === 'listings', body, who, corr);

  if ((m = /^\/admin\/v1\/listings\/([0-9a-f-]{36})\/photos\/([0-9a-f-]{36})\/remove$/.exec(p)) && req.method === 'POST') {
    const item = state.listings.get(m[1]);
    if (!item) return problem(res, 404, 'listing.not_found', 'Not found.');
    if (item.advertiserId === who.sub) return problem(res, 403, 'listing.own_listing', 'You cannot moderate your own ad.');
    if (!MODERATION_REASONS.includes(body?.reason)) return send(res, 400, { title: 'One or more validation errors occurred.', status: 400, errors: { reason: ['reason is misleading, prohibited, …'] } });
    if (!['active', 'pending_review'].includes(item.state)) return problem(res, 409, 'listing.invalid_state', 'Invalid state.');
    if (!item.listing.photos.some((x) => x.id === m[2])) return problem(res, 404, 'listing.photo_not_found', 'The listing does not show this photo.');
    item.listing.photos = item.listing.photos.filter((x) => x.id !== m[2]);
    audit(who.sub, 'listing.photo_removed', 'listing', m[1], body.reason, `photo ${m[2]}${body.note ? `: ${body.note}` : ''}`, corr);
    return send(res, 204);
  }

  if ((m = /^\/admin\/v1\/(listings|wanted)\/([0-9a-f-]{36})\/(approve|reject|remove)$/.exec(p)) && req.method === 'POST') {
    const isListing = m[1] === 'listings';
    const item = (isListing ? state.listings : state.wanted).get(m[2]);
    if (!item) return problem(res, 404, isListing ? 'listing.not_found' : 'wanted.not_found', 'Not found.');
    const owner = isListing ? item.advertiserId : item.ownerId;
    if (owner === who.sub) return problem(res, 403, isListing ? 'listing.own_listing' : 'wanted.own_ad', 'You cannot moderate your own ad.');
    if (m[3] !== 'approve' && !MODERATION_REASONS.includes(body?.reason)) return send(res, 400, { title: 'One or more validation errors occurred.', status: 400, errors: { reason: ['reason is misleading, prohibited, …'] } });
    const current = isListing ? item.state : item.request.state;
    // Remove: a listing that is live or paused; a Room Wanted ad that was published and is not closed.
    const removable = isListing ? ['active', 'paused'].includes(current) : !['pending_review', 'archived', 'removed', 'rejected', 'draft'].includes(current);
    const allowed = m[3] === 'remove' ? removable : current === 'pending_review';
    if (!allowed) return problem(res, 409, isListing ? 'listing.invalid_state' : 'wanted.invalid_state', 'Invalid state.');
    const next = m[3] === 'approve' ? 'active' : m[3] === 'reject' ? 'rejected' : isListing ? 'removed' : 'archived';
    if (isListing) {
      item.state = next;
      item.listing.state = next;
    } else {
      item.request.state = next;
    }

    audit(who.sub, `${isListing ? 'listing' : 'wanted'}.${m[3] === 'approve' ? 'approved' : m[3] === 'reject' ? 'rejected' : 'removed'}`, isListing ? 'listing' : 'wanted_request', m[2], body?.reason ?? null, body?.note ?? null, corr);
    return send(res, 204);
  }

  if (p === '/admin/v1/app-errors') return send(res, 200, { items: APP_ERRORS });
  if (p === '/admin/v1/feedback' || p.startsWith('/admin/v1/feedback/')) return feedback(req, res, url, p.slice('/admin/v1/feedback'.length), who, corr);
  if (p === '/admin/v1/appeals' || p.startsWith('/admin/v1/appeals/')) return appeals(req, res, url, p.slice('/admin/v1/appeals'.length), body, who, corr);
  if ((m = /^\/admin\/v1\/users\/([0-9a-f-]{36})\/appeals$/.exec(p)) && req.method === 'POST') {
    const active = state.suspensions.find((s) => s.userId === m[1] && s.active);
    if (!body || Object.keys(body).sort().join() !== 'explanation,receivedOn') return send(res, 400, { title: 'Invalid.', status: 400, errors: { body: ['Unknown or missing fields.'] } });
    if (!active) return problem(res, 409, 'admin.not_suspended', 'The account is not suspended.');
    if (body.receivedOn < '2026-01-01') return problem(res, 422, 'appeal.received_invalid', 'Too early.');
    const now = new Date().toISOString();
    const recorded = {
      appeal: { id: id('00000008', state.appeals.length + 1), subjectKind: 'suspension', subjectId: m[1], userId: m[1], decisionReason: active.reason, decisionAt: active.suspendedAt, channel: 'email', createdAt: now, dueAt: '2099-01-01T00:00:00Z', overdue: false, status: 'open', closedAt: null },
      explanation: body.explanation, decisionBy: active.suspendedBy, recordedBy: who.sub, closedBy: null, note: null,
    };
    state.appeals.push(recorded);
    audit(who.sub, 'appeal.recorded', 'account', m[1], null, null, corr);
    return send(res, 201, { ...recorded, blocked: active.suspendedBy === who.sub ? 'same_decider' : null });
  }

  if (req.method === 'GET' && p === '/admin/v1/reports') {
    const status = url.searchParams.get('status') ?? 'open';
    const kind = url.searchParams.get('kind');
    if (!['open', 'resolved', 'dismissed'].includes(status)) return send(res, 400, { title: 'Invalid', status: 400, errors: { status: ['status is open, resolved or dismissed.'] } });
    const all = [...state.cases.values()].filter((c) => c.status === status && (!kind || c.subjectKind === kind));
    const cursor = url.searchParams.get('cursor');
    if (cursor !== null && !/^page-\d{1,4}$/.test(cursor)) return problem(res, 400, 'admin.invalid_cursor', 'The cursor is invalid.');
    const start = cursor ? Number(cursor.replace('page-', '')) : 0;
    const items = all.slice(start, start + 1);
    return send(res, 200, { items, nextCursor: start + 1 < all.length ? `page-${start + 1}` : null });
  }

  if ((m = /^\/admin\/v1\/reports\/([0-9a-f-]{36})$/.exec(p)) && req.method === 'GET') {
    const c = state.cases.get(m[1]);
    if (!c) return problem(res, 404, 'admin.case_not_found', 'Case not found.');
    audit(who.sub, 'case.viewed', 'case', c.id, null, null, corr);
    const evidence =
      c.subjectKind === 'conversation'
        ? { conversationId: c.subjectId, messageId: id('00000005', 1), details: 'Synthetic details', evidence: 'Synthetic reported message text', subjectKind: 'listing', subjectId: LISTING_ACTIVE, titleEn: 'Synthetic room 3', titleMy: 'ဆင်သက်တစ် အခန်း ၃' }
        : null;
    return send(res, 200, { case: c, reports: [{ id: id('00000006', 1), reporterId: REPORTER, reason: c.subjectKind === 'conversation' ? 'harassment' : 'scam', details: 'Synthetic report details', createdAt: '2026-12-19T01:00:00Z', evidence }] });
  }

  if ((m = /^\/admin\/v1\/reports\/([0-9a-f-]{36})\/(resolve|dismiss)$/.exec(p)) && req.method === 'POST') {
    const c = state.cases.get(m[1]);
    if (!c) return problem(res, 404, 'admin.case_not_found', 'Case not found.');
    if (c.status !== 'open') return problem(res, 409, 'admin.case_closed', 'The case is closed.');
    if (c.reportedUserId === who.sub) return problem(res, 403, 'admin.own_case', 'You cannot decide a case about yourself.');
    if (m[2] === 'resolve' && !['content_removed', 'account_suspended', 'advertiser_contacted', 'other_action'].includes(body?.outcome)) return send(res, 400, { title: 'Invalid', status: 400, errors: { outcome: ['outcome is …'] } });
    Object.assign(c, { status: m[2] === 'resolve' ? 'resolved' : 'dismissed', closedAt: new Date().toISOString(), closedBy: who.sub, outcome: m[2] === 'resolve' ? body.outcome : null, note: body?.note ?? null });
    audit(who.sub, m[2] === 'resolve' ? 'case.resolved' : 'case.dismissed', 'case', c.id, c.outcome, c.note, corr);
    return send(res, 200, c);
  }

  if (req.method === 'POST' && p === '/admin/v1/users/find') {
    const known = body?.email?.toLowerCase() === 'member@example.test';
    audit(who.sub, 'account.searched', 'account', known ? USER : 'not_found', null, null, corr);
    return known ? send(res, 200, { userId: USER }) : problem(res, 404, 'admin.account_not_found', 'No account has this address.');
  }

  if ((m = /^\/admin\/v1\/users\/([0-9a-f-]{36})\/data-link$/.exec(p)) && req.method === 'POST') {
    if (!state.suspensions.some((s) => s.userId === m[1] && s.active)) return problem(res, 409, 'data_link.not_suspended', 'Not suspended.');
    if (state.audit.some((e) => e.action === 'account.data_link_sent' && e.targetId === m[1])) return problem(res, 409, 'data_link.sent_recently', 'Sent recently.');
    audit(who.sub, 'account.data_link_sent', 'account', m[1], null, null, corr);
    return send(res, 200, { expiresAt: '2026-12-30T04:00:00Z' });
  }

  if ((m = /^\/admin\/v1\/users\/([0-9a-f-]{36})$/.exec(p)) && req.method === 'GET') {
    if (![USER, REPORTER, ADMIN, STAFF, USER_IDP_FAILS].includes(m[1])) return problem(res, 404, 'admin.account_not_found', 'No such account.');
    audit(who.sub, 'account.viewed', 'account', m[1], null, null, corr);
    return send(res, 200, user(m[1]));
  }

  if ((m = /^\/admin\/v1\/users\/([0-9a-f-]{36})\/(suspend|unsuspend)$/.exec(p)) && req.method === 'POST') {
    if (m[1] === who.sub) return problem(res, 403, 'admin.self', 'You cannot suspend your own account.');
    if (m[1] === STAFF) return problem(res, 403, 'admin.target_protected', 'Staff accounts need a super admin.');
    const active = state.suspensions.find((s) => s.userId === m[1] && s.active);
    if (m[2] === 'suspend') {
      if (!['scam', 'spam', 'harassment', 'discrimination', 'fake_listings', 'other'].includes(body?.reason)) return send(res, 400, { title: 'Invalid', status: 400, errors: { reason: ['reason is …'] } });
      if (active) return send(res, 200, active);
      const s = { id: id('00000007', state.suspensions.length + 1), userId: m[1], reason: body.reason, note: body.note ?? null, suspendedBy: who.sub, suspendedAt: new Date().toISOString(), liftedBy: null, liftedAt: null, liftNote: null, active: true };
      state.suspensions.push(s);
      audit(who.sub, 'account.suspended', 'account', m[1], body.reason, body.note ?? null, corr);
      if (m[1] === USER_IDP_FAILS) {
        return problem(res, 502, 'admin.enforcement_failed', 'The suspension was recorded, but the identity provider did not respond. Apply the suspension again.');
      }

      return send(res, 201, s);
    }

    if (!active) return problem(res, 409, 'admin.not_suspended', 'The account is not suspended.');
    Object.assign(active, { active: false, liftedBy: who.sub, liftedAt: new Date().toISOString(), liftNote: body?.note ?? null });
    audit(who.sub, 'account.unsuspended', 'account', m[1], null, body?.note ?? null, corr);
    return send(res, 200, active);
  }

  if (req.method === 'GET' && p === '/admin/v1/audit') {
    const before = url.searchParams.get('before');
    const actor = url.searchParams.get('actor');
    const target = url.searchParams.get('target');
    const items = [...state.audit]
      .reverse()
      .filter((e) => (!before || e.sequence < Number(before)) && (!actor || e.actorId === actor) && (!target || e.targetId === target))
      .slice(0, auditPageSize + 1);
    const more = items.length > auditPageSize;
    const page = more ? items.slice(0, auditPageSize) : items;
    return send(res, 200, { items: page, nextBefore: more ? page[page.length - 1].sequence : null });
  }

  if (req.method === 'POST' && p === '/admin/v1/audit/verify') {
    const now = Date.now();
    verifications = verifications.filter((t) => now - t < 60_000);
    if (verifications.length >= 2) return problem(res, 429, 'rate_limited', 'Too many requests.');
    verifications.push(now);
    const checked = state.audit.length;
    audit(who.sub, 'audit.verified', 'audit_log', 'chain', null, null, corr);
    return send(res, 200, { checked, lastSequence: checked, valid: true, firstInvalidSequence: null });
  }

  return problem(res, 404, 'not_found', 'Not found.');
}).listen(port, '127.0.0.1', () => console.log(`Fake admin API on http://127.0.0.1:${port}`));
