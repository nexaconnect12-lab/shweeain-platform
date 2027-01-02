# ADR-0014 Listing management: re-screened live edits, reinstatement that keeps the expiry, soft delete, append-only history and aggregate-only statistics
Status: Accepted · 2026-12-20 (Phase 14; accepted with the owner's Phase 14 approval)

**Context:** Phase 14 adds My Ads (FR-LST-08), repost (FR-LST-09), revision and publication history (FR-LST-10), and configurable expiry with a reminder (FR-LST-07). Agreement §7 fixes the states `Draft → PendingReview → Active ⇄ Paused → Rented | Expired → Archived`, plus Rejected and Removed. A repost keeps the ad, has the advertiser confirm price and availability, never creates a second live ad for the same offer, and is always recorded.

Several questions were left open:
- What happens when a live ad is edited?
- Does a moderator's approval after such an edit restart the 30-day validity?
- What does "delete per retention" mean?
- How can statistics be useful without collecting viewer data?

The owner answered the scope questions on 2026-12-20:
- full API, app, history and statistics;
- daily view counts with no personal data;
- live edits re-checked, flagged edits go to review;
- reminders in the app now, push in Phase 16.

**Decision:**
- **Edits are screened like new ads.**
  - `PUT /listings/v1/my-listings/{id}` takes the same document as a draft and needs the listing's `version`. Changes to the text, photos and contact options are screened again for contact details, links, unit numbers and duplicate photos.
  - A clean edit takes effect at once; an Active ad gets a `listing.updated` snapshot.
  - A flagged edit, or any content change while `Listing:ReviewMode` is `All`, of an **Active** ad moves it to PendingReview. It raises `listing.held_for_review`, which Search treats as a visibility change, so the ad leaves the results in the same commit.
  - A flagged edit of a **hidden** ad (Paused, Expired, Rented, Rejected) keeps the ad in its state but stores the reasons with it. Resuming, reposting or resubmitting it then goes to PendingReview instead of straight back to search. A paused ad therefore stays paused, as the advertiser chose (Phase 14 security review H1, code review M1).
  - A repost that waits for review gets its new validity at once; approval keeps it.
  - Review mode `None` never holds an edit.
  - An ad waiting for review cannot be edited, so a moderator approves what they saw (security review M2).
  - Each edit adds a revision entry that lists which parts changed: text, photos, contact, price, availability or details.
- **The offer's identity is fixed once published.** The address, the property, the rooms and the arrangement cannot change (`listing.offer_identity_locked`), so an edit can never turn one offer into another and get around the rule of one live ad per offer. A different room needs a new ad.
- **Approval and resubmission keep the validity.**
  - When a moderator approves an ad that was published before (held after an edit, or resubmitted after a rejection), the ad is reinstated: it returns to Active with its original `ExpiresAt` and a `reinstated` publication entry.
  - If the validity ended meanwhile, the ad becomes Expired.
  - Only a first publication or a repost starts a new validity. Otherwise editing and resubmitting would be a free repost that skips the cooldown.
  - Resubmission (`resubmit`) always goes to review, unless review mode is `None`, and keeps the reasons it was held for.
- **The repost cooldown runs from the last publication or repost in every state** (`Listing:RepostCooldownHours`), so marking an ad rented and reposting it cannot bump it more often (security review M1).
- **Advertiser deletion is a soft delete.**
  - `DELETE` removes a draft outright.
  - Any other ad that is not Active (Paused, Rented, Expired, Archived, Rejected or PendingReview) becomes Archived with `DeletedAt` set and disappears from My Ads. A Removed ad stays Removed.
  - Active ads must be paused, marked rented or archived first, so a live ad never vanishes in one tap.
  - The record, its history and its photos stay for the retention period (agreement §21, moderation and dispute evidence). The purge after retention is not built yet (K-107).
- **History is append-only.**
  - `listing.listing_history` gets one row for each state change and each edit, with the time, the action, the state after it, the changed parts and the price for reposts and price edits.
  - It has no free text, no actor ID and no personal data.
  - An identity `seq` column orders entries that share a timestamp.
- **Statistics are aggregates only.**
  - `listing.listing_daily_stat` holds views and shares per listing per day (`Listing:StatsTimeZone`, Asia/Singapore).
  - A listing view counts when the public detail API answers and the viewer is not the advertiser (the app sends its token when signed in). At most `Listing:ViewsPerClientPerMinute` (20) views per client are counted per minute; the client is the IP address, IPv6 grouped per /64, kept in memory for that minute only (security review M3). A share counts through anonymous `POST /listings/v1/listings/{id}/shares`, which is rate-limited (`ListingRateLimits:SharesPerMinute`).
  - Counts never overflow (they stop at the integer maximum), and counts drained for a write that is cancelled at shutdown are put back for the final write.
  - Counts gather in a bounded in-memory buffer (`Listing:MaxPendingStats`) that is written every `Listing:StatsFlushSeconds` and once more at shutdown.
  - No viewer ID, IP address, device or referrer is stored.
  - Rows older than `Listing:StatsRetentionDays` are deleted.
- **Expiry reminder:**
  - The maintenance worker raises `listing.expiry_reminder_due` once per validity, `Listing:ExpiryReminderDays` (3 by default) before expiry. Phase 16 delivers it as a push notification; Search ignores it.
  - My Ads shows "expires on …" within the same window.
- **Concurrency:**
  - Every My Ads write checks the aggregate `Version` and answers 409 `listing.concurrent_change` on a conflict.
  - Draft creation and publishing take a transaction-scoped advisory lock per advertiser, so the draft limit and the advertiser's photo use cannot be raced (K-103).
  - Drafts at the same home (same postal code, the same private unit number or none on both, the same property details) publish into the existing property instead of a second copy (K-97). Each room of the draft is matched, in order, to an existing room with the same details; only rooms not there yet are added. The same room keeps its ID, so a second ad for a room that is already live has the same offer key and is refused (code review H2). Two rooms with identical details are told apart only by their order in the draft.

**Consequences:**
- Advertisers fix typos and prices without waiting for review, and a phone number added to the text cannot go live unchecked.
- A held edit hides an ad that was live. The ad tells the advertiser why, and the history records it.
- The validity cannot be extended except by a repost (which has a cooldown and is recorded), so the "fresh" ordering in search stays honest.
- View counts are approximate:
  - up to `StatsFlushSeconds` of counts can be lost if an instance crashes;
  - counts beyond the buffer cap are dropped;
  - bots are not filtered beyond the per-client limit, and behind a proxy all callers share one client until forwarded headers are configured (K-85);
  - the advertiser's own views on the website are counted (the website fetches without the user's token);
  - the public website renders listing pages on the server and caches them, so web visits that the cache answers are not counted.

  The app says "views", not "visitors" (K-108).
- Soft-deleted ads keep their photos public only while Active, which they never are again (ADR-0013 rule), so deletion stops public exposure at once.

**Changed 2026-12-30 (owner's decision, Phase 22):**
- The validity follows the move-in date: 30 days, or 7 days after the move-in date when that is later, at most 90 days after publication or repost. An edit of the move-in date therefore can move the end, but never past the 90 days, so an ad still cannot be kept fresh without a repost.
- Every `Listing:AvailabilityCheckDays` (14, 0 = off) and on the move-in date the advertiser is asked whether the room is still available; not within `AvailabilityCheckMinDays` (3) of posting or an answer, nor when the ad ends within the time to answer. No answer within `AvailabilityAnswerDays` (7) pauses the ad; "Still available" shows it again.
- The question travels as an `expiry_reminder` with `step`, so app versions before build 20 show a reminder that opens the ad.

**Alternatives rejected:**
- Every edit to review: the owner chose re-checking with review for flagged edits only; holding clean price changes would push advertisers to delete and repost.
- Approval restarting the validity: it turns resubmission into a repost that skips the cooldown.
- Hard delete on request: it loses moderation evidence within the retention period and breaks history; the purge job handles retention.
- Per-view event rows or unique-visitor counting: these need a viewer ID or a fingerprint, which is personal data the owner ruled out; daily aggregates answer "is my ad being seen".
