# ADR-0023 Ad rules in the admin portal: versions in the database that replace the configured values
Status: **Accepted** (approved by the owner 2026-12-25)

**Context:** How long ads stay online, the repost wait, reminders, review and the limits on drafts, photos and open ads could only be changed in the server's configuration, with a restart (K-144).

The owner decided on 2026-12-25: the settings page changes ad rules only, for room ads and Room Wanted ads; `admin` and `super_admin` only; review can never be turned off in the portal.

**Decision:**
- **Eleven rules** in one form. Room ads: days online (7–90), hours before a repost (1–168), reminder days (0–14, fewer than days online), review (flagged ads or every ad), always review an advertiser's first ad, drafts (1–50), photos (1–30). Room Wanted ads: days online, hours before a repost, review, open ads (1–20). Everything else stays in the configuration.
- **Storage:** `admin.ad_rules`, one row per saved version with who and when; the newest applies. The runtime role may only read and add rows. The ranges and "review is never off" are also CHECK constraints.
- **Precedence:** until the first save the configured values apply. After it, the saved version replaces all eleven, and changing them in the configuration has no effect.
- **How modules see them:** Listing and Wanted keep reading `ListingOptions` and `WantedOptions`; Core.Api hands out a copy with the saved rules. The modules do not depend on Admin.
- **When they apply:** at once in the instance that saved, within `AdRules:RefreshSeconds` (60) in others. An instance is not ready (`ad-rules` health check) until it has read the saved rules once. If a later read fails, the last known rules stay.
- **Existing ads:** the end date is fixed when an ad is published or reposted, so ads online keep it. Repost wait, reminder and review count from the change on for all ads. Nothing is deleted when a limit is lowered: an ad keeps its photos but gets no more, and a draft with too many photos can be saved but not published.
- **Audit and conflicts:** version and audit entry (`settings.ad_rules_changed`, old and new values) are one transaction. A save names the revision it was based on; an older one gets 409.
- **The app** reads the photo limit from `GET /listings/v1/limits` (closes K-96).

**Alternatives:** a general key-value settings store (rejected: no types, no checks, and it invites settings the owner excluded); each module storing its own rules (rejected: two tables, two audit paths, one form).

**Added 2027-01-02 (owner's order, K-213):** days after the move-in date and most days online (room ads and requests), days before the advertiser is asked again, days to answer. Most days online cannot be fewer than days online. The days before asking and to answer also count for ads already online.

**Consequences:** a stolen admin session can change the rules within these ranges, but not turn review off (T-107). Whoever operates the server must look in the portal, not in the configuration, for these values.
