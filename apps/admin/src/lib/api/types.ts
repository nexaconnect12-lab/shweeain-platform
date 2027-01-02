// Shapes of the admin API answers (src/Services/Core/ShweEain.Core.Api/Admin/AdminEndpoints.cs, Listings/ModerationEndpoints.cs,
// Wanted/WantedEndpoints.cs and their contracts are authoritative). Unknown values are null, never 0 or false.

export interface AdminMe {
  userId: string;
  roles: string[];
  permissions: string[];
}

export interface Dashboard {
  pendingListings: number;
  pendingWanted: number;
  pendingLimit: number;
  openCases: number;
  urgentCases: number;
  overdueCases: number;
  activeSuspensions: number;
  openAppeals: number;
  overdueAppeals: number;
  newFeedback: number;
}

export interface LocalText {
  my: string | null;
  en: string | null;
}

export interface ReportCase {
  id: string;
  subjectKind: string;
  subjectId: string;
  reportedUserId: string;
  status: string;
  urgent: boolean;
  overdue: boolean;
  openedAt: string;
  lastReportAt: string;
  reportCount: number;
  dueAt: string;
  closedAt: string | null;
  closedBy: string | null;
  outcome: string | null;
  note: string | null;
}

export interface CasePage {
  items: ReportCase[];
  nextCursor: string | null;
}

export interface ConversationEvidence {
  conversationId: string;
  messageId: string | null;
  details: string | null;
  evidence: string | null;
  subjectKind: string | null;
  subjectId: string | null;
  titleEn: string | null;
  titleMy: string | null;
}

export interface Report {
  id: string;
  reporterId: string | null;
  reason: string;
  details: string | null;
  createdAt: string;
  evidence: ConversationEvidence | null;
}

export interface CaseDetail {
  case: ReportCase;
  reports: Report[];
}

export interface Suspension {
  id: string;
  userId: string;
  reason: string;
  note: string | null;
  suspendedBy: string;
  suspendedAt: string;
  liftedBy: string | null;
  liftedAt: string | null;
  liftNote: string | null;
  active: boolean;
}

export interface AdminUser {
  userId: string;
  hasProfile: boolean;
  deleted: boolean;
  displayName: string | null;
  language: string | null;
  createdAt: string | null;
  deletionScheduledFor: string | null;
  suspendedAt: string | null;
  advertiserKind: string | null;
  hasCeaNumber: boolean;
  blockCount: number;
  listings: Record<string, number>;
  wantedRequests: Record<string, number>;
  suspensions: Suspension[];
  cases: ReportCase[];
  appeals: Appeal[];
}

export interface Appeal {
  id: string;
  subjectKind: string;
  subjectId: string;
  userId: string;
  decisionReason: string | null;
  decisionAt: string;
  channel: string;
  createdAt: string;
  dueAt: string;
  overdue: boolean;
  status: string;
  closedAt: string | null;
}

export interface Feedback {
  id: string;
  topic: string;
  text: string;
  email: string | null;
  language: string;
  hasScreenshot: boolean;
  createdAt: string;
  status: string;
  doneBy: string | null;
  doneAt: string | null;
}

/** An error inside the app; nothing says whose phone it was. */
export interface AppErrorItem {
  id: string;
  platform: string;
  build: number;
  kind: string;
  page: string;
  trace: string;
  count: number;
  firstSeen: string;
  lastSeen: string;
}

export interface AppErrorList {
  items: AppErrorItem[];
}

export interface FeedbackPage {
  items: Feedback[];
  nextCursor: string | null;
}

export interface AppealPage {
  items: Appeal[];
  nextCursor: string | null;
}

/** `blocked` says why the reader may not decide an open appeal: permission, same_decider or own. */
export interface AppealDetail {
  appeal: Appeal;
  explanation: string | null;
  decisionBy: string;
  recordedBy: string | null;
  closedBy: string | null;
  note: string | null;
  blocked: string | null;
}

export interface AuditEntry {
  sequence: number;
  occurredAt: string;
  actorId: string;
  actorRoles: string[];
  action: string;
  targetKind: string;
  targetId: string;
  reason: string | null;
  details: string | null;
  correlationId: string | null;
  hash: string;
}

export interface AuditPage {
  items: AuditEntry[];
  nextBefore: number | null;
}

export interface AuditVerification {
  checked: number;
  lastSequence: number;
  valid: boolean;
  firstInvalidSequence: number | null;
}

export interface ListingQueueItem {
  listingId: string;
  title: LocalText;
  reviewReasons: string[];
  submittedAt: string;
}

export interface ListingQueue {
  items: ListingQueueItem[];
  bulkLimit: number;
}

/** One ad in the staff list of all listings (GET /admin/v1/listings). */
export interface FoundListing {
  listingId: string;
  title: LocalText;
  state: string;
  advertiserId: string;
  createdAt: string;
  publishedAt: string | null;
  expiresAt: string | null;
}

export interface FoundListings {
  items: FoundListing[];
  nextCursor: string | null;
}

export interface Room {
  roomType: string;
  bathroomType: string;
  bedType: string;
  furnishing: string;
  maxOccupancy: number | null;
}

export interface PublicListing {
  id: string;
  number?: number;
  countryCode: string;
  state: string;
  title: LocalText;
  description: LocalText;
  propertyType: string;
  flatType: string;
  floorAreaSqm: number | null;
  floorLevel?: string;
  ownerStaying: string;
  arrangement: string;
  rooms: Room[];
  price: { amount: number; currency: string; basis: string; period: string };
  deposit: { status: string; amount: number | null; months: number | null };
  agentFee: { status: string; amount: number | null };
  utilities: { status: string; amount: number | null };
  occupancy: { max: number | null; current: number | null; available: number | null };
  lease: { availableFrom: string; minMonths: number | null; maxMonths: number | null };
  houseRules: { cooking: string; smoking: string; visitors: string; pets: string; forGender?: string; couples?: string; aircon?: string };
  amenityIds: number[];
  address: { street: string; building: string | null };
  contactChannels: string[];
  advertiser: { type: string; ceaNumber: string | null; ceaNumberStatus: string | null; contactVerified: boolean } | null;
  photos: { id: string }[];
  publishedAt: string | null;
  repostedAt: string | null;
  expiresAt: string | null;
  availabilityConfirmedAt: string | null;
}

export interface ListingModeration {
  state: string;
  reviewReasons: string[];
  advertiserId: string;
  listing: PublicListing;
}

export interface WantedStation {
  id: number;
  name: { en: string | null; my: string | null };
  lines: string[];
}

export interface WantedCriteria {
  stations: WantedStation[];
  lineCodes: string[];
  maxDistanceM: number | null;
  budget: { max: number; currency: string; basis: string };
  maxDeposit: number | null;
  roomTypes: string[];
  arrangements: string[];
  propertyTypes: string[];
  cooking: string[];
  groupSize: number;
  maxSharing: number | null;
  moveIn: string;
  flexibleDays: number;
  leaseMonths: number | null;
  preferredAmenityIds: number[];
  areas: { id: number; name: { en: string; my: string | null } }[];
}

export interface WantedAd {
  id: string;
  kind: string;
  criteria: WantedCriteria | null;
  linkedListingId: string | null;
  lifestyle: { aboutMe: string[]; lookingFor: string[] };
  description: LocalText;
  contactChannels: string[];
  postedAt: string | null;
  mine: boolean;
}

export interface MyWanted {
  ad: WantedAd;
  state: string;
  version: number;
  reviewReasons: string[];
  commands: string[];
  createdAt: string;
  updatedAt: string;
  publishedAt: string | null;
  expiresAt: string | null;
  repostAvailableAt: string | null;
  repostCount: number;
}

export interface WantedQueue {
  items: MyWanted[];
  bulkLimit: number;
}

/** GET /admin/v1/wanted */
export interface FoundWanted {
  items: { ownerId: string; request: MyWanted }[];
  nextCursor: string | null;
}

/** The public amenity list (GET /listings/v1/amenities). */
export interface AmenityList {
  groups: { amenities: { id: number; name: { en: string; my: string | null } }[] }[];
}

/** One ad of a bulk rejection; `code` is null when it was rejected. */
export interface BulkRejectResult {
  id: string;
  code: string | null;
}

export interface WantedModeration {
  ownerId: string;
  request: MyWanted;
}

/** Master data (Admin/MasterDataEndpoints.cs). `revision` goes back with an update so nobody overwrites a newer change. */
interface MasterRecord {
  id: number;
  name: { en: string; my: string | null };
  editedAt: string | null;
  revision: number;
}

export interface MasterStation extends MasterRecord {
  key: string;
  latitude: number;
  longitude: number;
  openedOn: string;
  closedOn: string | null;
  lines: { lineCode: string; stationCode: string; sequence: number }[];
}

export interface MasterLine extends MasterRecord {
  code: string;
  transportType: string;
  colour: string;
  sortOrder: number;
}

export interface MasterArea extends MasterRecord {
  key: string;
  type: string;
  parentKey: string | null;
}

export interface MasterAmenity extends MasterRecord {
  key: string;
  categoryKey: string;
  isActive: boolean;
  sortOrder: number;
}

export interface MasterLocation {
  lines: MasterLine[];
  stations: MasterStation[];
  areas: MasterArea[];
}

export interface MasterAmenities {
  categories: { key: string; name: { en: string; my: string | null } }[];
  amenities: MasterAmenity[];
}

export interface MasterChange {
  id: number;
  key: string;
  summary: string | null;
}

export interface AdRuleLimit {
  min: number;
  max: number;
}

/** Revision 0: nobody saved rules yet, these are the server's configured ones (then `review` can also be `off`). */
export interface AdRules {
  revision: number;
  changedAt: string | null;
  changedBy: string | null;
  listing: { validityDays: number; repostHours: number; reminderDays: number; review: string; reviewFirstAd: boolean; maxDrafts: number; maxPhotos: number; daysAfterMoveIn: number; maxDays: number; checkDays: number; answerDays: number } & Record<string, number | string | boolean>;
  wanted: { validityDays: number; repostHours: number; review: string; maxOpenAds: number; daysAfterMoveIn: number; maxDays: number } & Record<string, number | string>;
  limits: Record<'validityDays' | 'repostHours' | 'reminderDays' | 'maxDrafts' | 'maxPhotos' | 'maxOpenAds' | 'daysAfterMoveIn' | 'maxDays' | 'checkDays' | 'answerDays', AdRuleLimit>;
}

/** AI help with room ads (ADR-0027). */
export interface AiSettings {
  revision: number;
  changedAt: string | null;
  changedBy: string | null;
  enabled: boolean;
  monthlyBudgetUsd: number;
  requestsPerDay: number;
  limits: Record<'monthlyBudgetUsd' | 'requestsPerDay', AdRuleLimit>;
  service: { configured: boolean; sample: boolean; model: string };
  thisMonth: { requests: number; costUsd: number };
}

/** `searches: null` at the top: Search.Api did not answer. Elsewhere null means fewer than `hideBelow`, or not counted for days before `countedFrom` (null: no day was). */
export interface Statistics {
  period: string;
  from: string;
  to: string;
  months: string[];
  searches: { hideBelow: number; countedFrom: string | null; total: number | null; noResult: number | null; places: { kind: string; place: string; nameEn: string; nameMy: string | null; searches: number }[] } | null;
  days: { day: string; searches: number | null; newListings: number; newWanted: number; rented: number; reports: number }[];
  reportReasons: { reason: string; count: number }[];
}
