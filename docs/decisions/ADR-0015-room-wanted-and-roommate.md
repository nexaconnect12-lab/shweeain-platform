# ADR-0015 Room Wanted and roommate ads: one Wanted module, signed-in only, lifestyle from reference data, matching with search semantics
Status: Accepted · 2026-12-20 (Phase 15; accepted with the owner's Phase 15 approval)

**Context:** Phase 15 adds structured Room Wanted requests (FR-WNT-01), discovery of matching requests by advertisers (FR-WNT-02) and roommate ads (FR-RMT-01): someone looking for a roommate to rent with, an existing tenant looking for a flatmate, and a group looking for a place together, all with privacy controls (BR-10). Roommate preferences must be lawful (C-12, legal review pending; threat T-15).

The owner answered the scope questions on 2026-12-20:
- full API, app and matching;
- signed-in users only: requests are not public and the website never shows or indexes them; no name and no contact value is shown, and contact comes with messaging in Phase 17;
- lifestyle only, from reference data: non-protected items only, never gender, race, religion, nationality or age;
- the same lifecycle as listings: live unless the content screen flags it, with validity, expiry and repost rules from configuration.

**Decision:**
- **A Wanted module in Core with one aggregate.**
  - `WantedAd` covers all four kinds: `room_wanted`, `roommate_wanted`, `existing_tenant_seeking` and `group_seeking`. The kinds share the lifecycle, the text screen and the privacy rules; only the validation differs, so one aggregate is simpler than four.
  - States: `PendingReview → Active ⇄ Paused → Found | Expired → Archived`, plus Rejected. Commands are `edit`, `pause`, `resume`, `mark_found`, `archive`, `repost`, `resubmit` and `delete`; the answer lists the commands the current state allows.
  - The kind is fixed once posted (`wanted.kind_locked`).
  - The module references no other module, and no module references it (architecture test). Location, Reference, Listing, Profile and moderation are reached through ports with adapters in Core.Api (ADR-0011).
- **Structured criteria.** Stations and lines (checked against Location), a distance from the configured options, a budget with a pricing basis and the market currency, a maximum deposit, room types, arrangements, property types, cooking, group size, maximum sharing, a move-in date with flexible days, and lease months. Unknown values stay null; nothing is defaulted to zero or false.
- **The existing tenant links a listing.** An `existing_tenant_seeking` ad carries no criteria: it links one of the poster's own live listings, which already holds the facts. Browse hides it while that listing is not live. Such an ad is not anonymous: anyone can open the linked listing, which shows its advertiser, and the form says so (T-69).
- **Lifestyle from reference data.** `reference.lifestyle_option` (dataset v2) holds ten everyday-habit items such as `non_smoking`, `quiet_home` and `works_night_shifts`. An ad lists items "about me" and items "I prefer", and only active keys are accepted (keys that were already on the ad are kept if they are retired later). There is no free field for preferences, and no protected attribute is in the dataset. `GET /wanted/v1/lifestyle-options` lists retired items too (`active: false`), so an ad that carries one still shows its name; the app offers only active ones. Myanmar names wait for a native-speaker review (D-20).
- **Free text is screened twice.** First, like listing text (contact details, links, unit numbers), with invisible and control characters refused (T-66). Second, against `Wanted:ReviewTerms`, a configurable list of words naming race, religion, nationality, sex or age (whole words, ignoring case; other scripts match anywhere). A match sends the ad to a moderator, who decides whether it describes the poster or excludes people; it is never refused automatically, because the lawful line is the moderator's and the legal review's call (C-12, T-15). The default list is English; Myanmar terms follow D-20 and C-12 (K-116).
- **Privacy.**
  - Every request endpoint needs `wanted.use` (role `user`); `GET /wanted/v1/lifestyle-options` is the only anonymous one.
  - Answers carry no owner ID, name or contact value. They show only which contact channels the poster accepts, and a `mine` flag.
  - Posting, editing, resuming, resubmitting and reposting need a verified email address and are refused while the account is being deleted.
  - Account deletion archives the poster's ads at once and removes them with the account. Posting and closure take the same per-owner lock (T-70).
  - Answers are `no-store`, and reads are rate-limited per user (`WantedRateLimits:ReadsPerMinute`, 30), which slows but cannot prevent copying by a signed-in account (T-67).
  - Bodies are read strictly: unknown fields and values of the wrong type answer 400.
- **The same lifecycle rules as listings (ADR-0014).**
  - `Wanted:ReviewMode` (`Flagged` by default) holds text with contact details, links or unit numbers for a moderator. A flagged edit of an Active ad goes to PendingReview; on a hidden ad the reasons are kept for the next resume or repost.
  - An ad waiting for review cannot be edited, and a moderator cannot decide their own ad.
  - `ValidityDays`, `RepostCooldownHours` and `MaxOpenAds` come from configuration. A repost asks for the move-in date again, and the cooldown runs from the last publication or repost.
  - Delete is a soft delete and is refused while Active.
  - A maintenance worker expires ads in batches.
  - Edits check the aggregate version. Posting, reposting and resubmitting take a per-owner advisory lock and check the open-ads limit, so it cannot be raced or bypassed through a rejected ad.
  - Deleted and closed ads keep their text until the account is deleted; the retention purge is not built (K-118).
- **Matching uses the search filter semantics in reverse.** `GET /wanted/v1/requests/matching?listingId=` is allowed only for the caller's own live listing. `WantedMatcher` applies a request's criteria to the listing's facts:
  - unknown never matches a set filter (G-5);
  - an unknown lease is no constraint (the Q-1 exception);
  - the price must have the same basis and currency;
  - the deposit is none, an amount within the limit, or months × price within the limit, and an unknown deposit is excluded;
  - a group (2 or more) needs at least that many available spaces, and maximum sharing compares with the room's occupancy; a request for one person sets no space filter, because one free space is implied by a live listing (an explicit exception to G-5, which search applies to `available_spaces ≥ 1`);
  - the listing must be available by the move-in date plus the flexible days;
  - a station criterion matches when one of the listing's nearby stations, or a station on a chosen line, is within the request's distance (or the configured default).

  The scan covers the newest `MatchScanLimit` active requests and returns at most `MatchResultLimit`. The listing's nearby stations come from Location within `MatchStationRadiusMeters` (at least the largest distance option, checked at start) and at most `MatchStationLimit`.

  The browse `station` filter matches only requests that name the station; requests for a line or anywhere are not included (the app does not use the filter yet).
- **The vocabulary is a copy.** Wanted keeps its own enums for room types, arrangements, property types, price basis, cooking and deposit terms, so it does not depend on Listing. A test keeps their wire values equal to the Listing enums.
- **No integration events yet.** Nothing outside Core consumes Wanted changes in this phase, so there is no outbox. Alerts for new matching requests (Phase 16) will add events.

**Consequences:**
- Advertisers see who is looking for a room like theirs without seeing who those people are; contact waits for Phase 17.
- Matching is a scan, not an index: it is correct but bounded by `MatchScanLimit` (K-114). When Phase 16 adds saved-search alerts, matching moves to Search with an indexed path.
- **Areas added 2026-12-25** (owner decision): up to 5 regions or towns. A room fits near a chosen station or in a chosen area, the rule search already has (Q-6). Postal districts are not offered. **Amenities added 2026-12-25** (owner decision): up to 10, as a wish that owners see. They never leave a room out of matching, alerts or "Find rooms like this", because many owners do not state every amenity.
- A roommate request can only state lawful habits, which also limits what people can ask for. The legal review (C-12) may change the list.

**Alternatives rejected:**
- Requests as listings with a "wanted" flag: the listing aggregate is built around an offer at an address, and a request has neither.
- Public, indexed requests: the owner chose signed-in only, which also removes scraping of what people need.
- Free-text roommate preferences: impossible to keep lawful; reference data can be reviewed once.
- Matching in Search now: Search indexes listings only; adding requests before alerts exist would double the work in Phase 16.
