# Phase 14 Review — Advertisement Management and Reposting

Date: 2026-12-20 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), run on the uncommitted
Phase 14 changes. Fixes were applied by the implementing session the same day.

**Summary**
- The code review found 2 high, 4 medium and 7 low findings. It ran the Listing unit tests (141 passed), but not the integration, app or repository checks.
- The security review found 1 high, 3 medium and 6 low findings. It read code only and ran nothing.
- Both reviews found the same top problem: an advertiser could hide an ad (mark it rented or let it expire), edit risky text or photos into it, and repost it live without screening or review. They also overlapped on the repost cooldown, on own views being counted, and on view inflation.
- Every finding is fixed or tracked in KNOWN_ISSUES (K-107…K-113) and THREAT_MODEL (T-04, T-64, T-65).

**Tests after the fixes**: see the Phase 14 checklist in IMPLEMENTATION_STATUS (deliverable 8).

## High

| ID | Finding | Outcome |
|---|---|---|
| CR-H1 / SR-H1 | Review bypass by state cycling: editing an Expired, Rented or Rejected ad threw the screen result away, and repost or resume went straight to Active, even with `ReviewMode=All` | **Fixed.** A flagged edit of a hidden ad (Paused, Expired, Rented, Rejected) keeps its review reasons on the listing (`FlagForReview`); resume, repost and resubmit then go to PendingReview (`ReviewBeforeShowing`). A repost waiting for review gets its new validity at once. Unit tests (paused edit → resume → review → approve keeps the expiry; rented edit → repost → review); integration test (contact details added while rented). T-64 |
| CR-H2 | K-97: every publish at the same home copied all the draft's rooms into the shared property with new IDs, so the home eventually hit `MaxRooms` and the same room could have two live ads (new room ID, new offer key) | **Fixed.** Each draft room is matched, in order, to an existing room with the same details; only rooms not there yet are added. The same room keeps its ID, so a second ad for a live room is refused with `listing.offer_already_live`. Integration test (room count stays 2, second ad refused). The draft check still builds a fresh property (K-111) |

## Medium

| ID | Finding | Outcome |
|---|---|---|
| CR-M1 | A paused ad whose edit was held became Active after approval, against the advertiser's choice | **Fixed** by the H1 design: hidden ads are never moved to PendingReview by an edit; a paused ad stays paused, and only resuming sends it to review. Unit test |
| SR-M1 | Repost cooldown bypassed through mark rented → repost (freshness bumping) | **Fixed.** The cooldown runs from the last publication or repost in every state. Unit and integration tests. T-04 updated |
| SR-M2 | A moderator could approve content edited after they looked at it (edits allowed while PendingReview; approve takes no version) | **Fixed.** Ads waiting for review cannot be edited (`listing.invalid_state`; Edit not in the allowed commands). Unit and integration tests |
| CR-M2 / SR-L1 | "Own views excluded" did not work: the app fetched listing detail without the token; the website fetches server-side with caching | **Fixed in the app**: the detail fetch sends the token when signed in and falls back to anonymous if the session cannot be refreshed (app test). **Website documented**: web views are under-counted and the advertiser's own web views count (K-108, ADR-0014). Advertiser shares still count (K-108) |
| SR-M3 / CR-M2 | View counting unthrottled; share limit keyed per IP without forwarded headers; IPv6 rotation | **Fixed in part.** At most `Listing:ViewsPerClientPerMinute` (20) views per client per minute are counted; the client is the IPv4 address or the IPv6 /64, held in memory for one minute only (unit tests). Forwarded headers remain K-85; bots K-108. T-65 |
| CR-M3 | The wizard's edit mode let the user change the arrangement and rooms; the server refused the arrangement and silently ignored room changes | **Fixed.** In edit mode the arrangement and rooms are shown as text, not choices (app test); the server refuses `offer.roomIndexes` that differ from the listing's own (`listing.offer_identity_locked`) |
| CR-M4 | Stats drained for a flush cancelled at shutdown were lost | **Fixed.** The flusher puts the counts back on any failure, including cancellation, and the final flush at shutdown writes them; a cancelled final flush is not an error. A commit whose acknowledgement is lost can count twice (K-108) |

## Low

| ID | Finding | Outcome |
|---|---|---|
| SR-L2 | A listing-day passing the integer maximum would fail every stats write | **Fixed.** In-memory and database adds saturate at the integer maximum (`LEAST(...)` in the upsert); unit test |
| SR-L3 / CR-L3 | Content-screen reasons lost on resubmit; compliance flags dropped on held edits | **Fixed.** Resubmit keeps the screen reasons it was held for; a held Active edit records both screen and compliance reasons. Unit test. In `ReviewMode=None`, a resubmitted ad still goes live without review (owner's mode) |
| SR-L4 | Repost and edit accepted any move-in date | **Fixed.** Repost needs a date from today up to `Listing:AvailableFromMaxDaysAhead` (365) days ahead; a changed date in an edit may be in the past (the room is available now) but not beyond that limit (`listing.available_from_out_of_range`, 400). Integration test |
| SR-L5 | My Ads reads are not rate-limited | **Tracked** (K-112): each reaches only the caller's own data |
| SR-L6 | Advertiser-deleted listings keep personal data; the app re-sent the decrypted unit number on every edit | **Fixed in the app** (the unit number is no longer sent). Retention tracked: K-51 now names advertiser-deleted listings and the role the purge needs; K-107 |
| CR-L1 | The expiry reminder changes the version, so an open edit conflicts | **Accepted** (K-110): the app shows its reload banner |
| CR-L2 | Deleting a Draft-state listing with history would fail on the history foreign key (latent: only `ReturnToDraft` could create one) | **Fixed.** `ReturnToDraft` removed; a rejected ad stays rejected until resubmitted (domain test renamed) |
| CR-L4 | Deleting an ad waiting for review leaves a moderator's open view stale | **Tracked** (K-113, Phase 20) |
| CR-L5 | My Ads shows at most 200 listings without saying so | **Tracked** (K-109) |
| CR-L6 | "Expires soon" could show for an ad already past its expiry | **Fixed.** Requires `expiresAt > now` |
| CR-L7 | K-106 sends the user to My Ads also when a purged draft was never published | **Accepted.** The wording covers both cases (K-106 resolution note) |

## Migration note (both reviewers)

The `ListingManagement` migration revokes UPDATE, DELETE and TRUNCATE on `listing.listing_history` and TRUNCATE on
`listing.listing_daily_stat` from `shweeain_core` (privilege test extended). Consequences recorded: a listing with
history cannot be hard-deleted (K-107), and the Phase 23 retention job needs its own role (K-51).

## Not reviewed by the agents

- The security reviewer did not review the app's My Ads screens, routing and fake servers in detail.
- Neither reviewer reviewed the docs or the generated localisation files.
- The fixes themselves were not re-reviewed by the agents; they are covered by the tests above.
