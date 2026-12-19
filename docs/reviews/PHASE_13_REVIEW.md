# Phase 13 Review — Advertisement Creation and Media

Date: 2026-12-20 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), run on the uncommitted
Phase 13 changes. Fixes were applied by the implementing session the same day.

**Summary**
- The code review found 2 high, 6 medium and 7 low findings. It ran Listing, Media, Search and architecture tests (all passed), but not the integration or app tests.
- The security review found 1 high, 6 medium and 10 low findings. It read code only and ran nothing.
- Both reviews found the same top problem: image processing had no memory or concurrency bound. They also overlapped on photo pinning, the key ring, moderator photo access and unit numbers left behind after account deletion.
- Every finding is fixed or tracked in KNOWN_ISSUES.

**Tests after the fixes**
- Build: 0 warnings.
- .NET: Listing 125, Media 33, Search 125, Profile 84, Location 79, BuildingBlocks 41, Architecture 15, Gateway 9, Core.Api 2, Search.Api 2.
- Core integration: 155, including the S3 adapter against MinIO.
- Flutter: 206 tests; analyzer clean.
- No vulnerable NuGet packages in 36 projects.

## High

| ID | Finding | Outcome |
|---|---|---|
| CR-H2 / SR-H1 | PNG and WebP decoded at full size (40 MP ≈ 160 MB), a second full-size bitmap for rotation, pixel copies, synchronous work and no concurrency limit: a few small, highly compressible PNGs could exhaust Core.Api's memory | **Fixed.** `Media:MaxDecodedPixels` (16 MP) for full-size decodes; shrink to 1600 px before rotating; no-copy `SKImage.FromPixels`; `ImageProcessingGate` (`MaxConcurrentProcessing` 2, `ProcessingWaitSeconds` 15, then 503 `media.busy`) running on the thread pool; `Content-Length` refused before reading; Kestrel body limit per request; uploads need an advertiser profile. Tests: PNG limit, busy gate. Memory not measured (K-100). T-59 |
| CR-H1 / SR-L2 | Moderators could not see the photos of the listings they review | **Fixed.** A caller with `listing.moderate` may read photos of a listing in `pending_review`, privately (`no-store`). Unit and integration tests |

## Medium

| ID | Finding | Outcome |
|---|---|---|
| CR-M1 / SR-M3 | Copying public photo IDs into one's own draft kept the owner from deleting the photo and blocked clean-up | **Fixed.** `listing_draft.photo_ids` records only the draft owner's own photos; the document keeps what was sent, so the check still names the foreign photo. Integration test. T-62 |
| SR-M4 | Clean-up took the 200 oldest photos each run, used or not, and stalled once those were all in use | **Fixed.** Keyset paging (`MediaCleanupCursor`) through every old photo each run. Unit test and PostgreSQL integration test |
| CR-M3 / SR-M1 | Without a persistent key ring, unit numbers silently became unreadable, and autosave erased them; the ring is unencrypted; wrong K reference | **Fixed in part.** Start-up refused outside Development/Testing without `DataProtection:KeysPath`; decryption failures logged without the value; an undecryptable stored value is kept. Key protection (KMS) tracked (K-101, T-60). Reference corrected |
| SR-M5 / CR-L4 | Account deletion left the encrypted unit number on the advertiser's properties | **Fixed.** `EraseUnitNumbersOfAsync` during closure; integration test |
| SR-M2 | Moderation accepts any `moderator` token (mobile client, no MFA); no audit; moderators could approve their own listings | **Fixed in part.** Own listings refused (403 `listing.own_listing`); every decision logged with the moderator ID. Admin client, MFA and audit log tracked (K-102, T-61, Phase 20) |
| SR-M6 | Any account could upload; photo cap raced; no early size check | **Fixed in part.** Advertiser profile required; `Content-Length` and the Kestrel body limit applied. The count race is tracked (K-103) |
| CR-M2 | A half-typed unit number failed every autosave | **Fixed.** The app saves the unit number only when it matches the server pattern, and shows how to write it otherwise. Flutter test |
| CR-M4 | The phone screen flagged dates (2027-01-15, 15-01-2027) and kyat amounts, holding ordinary listings | **Fixed.** Dates and money amounts are removed before the phone check, which now needs 8 or more digits. Unit tests for both directions |
| CR-M5 | A photo could be deleted between the publish check and the commit | Tracked (K-103) |
| CR-M6 / SR-L1 | The public-photo check (`= ANY`) could not use the GIN index; anonymous photo reads are not rate-limited | Index use **fixed** (`photo_ids @> ARRAY[id]`, for the review check too). Not verified with EXPLAIN on seeded data. Rate limit / CDN tracked (K-105) |

## Low

| ID | Finding | Outcome |
|---|---|---|
| SR-L3 | Review reasons usable as an oracle; hash of the original misses re-encoded copies | Tracked (K-104, T-63; K-95) |
| SR-L4 | Content-screen patterns could backtrack | **Fixed.** All patterns use `RegexOptions.NonBacktracking` |
| SR-L5 | Draft responses with the unit number were cacheable | **Fixed.** `Cache-Control: no-store` on every draft route; integration test |
| SR-L6 | App: signed-in requests followed redirects; path check without a segment boundary | **Fixed.** `followRedirects = false` with a token; boundary-aware check; Flutter test |
| SR-L7 | `http` S3 endpoints accepted outside Development; MinIO user name in config | `http` refused outside Development unless on the same machine. The user name is not a secret (K-99) |
| SR-L8 | Account deletion while storage is down | Checked: the Profile deletion worker records the failure and retries with backoff (`RecordDeletionFailure`). An upload in flight during deletion may leave an orphan until clean-up |
| SR-L9 | Wrong K references in code | **Fixed** (K-101, K-98) |
| SR-L10 | `Enum.TryParse` accepted combined variant names | **Fixed.** Exact allow-list (`thumb`, `medium`, `large`) |
| CR-L1 | Country `SG` hard-coded in the app | **Fixed.** Uses `SHWEEAIN_COUNTRY` (`searchCountry`) |
| CR-L2 | Draft retention purge untested | **Fixed.** Integration test with a moved clock |
| CR-L3 | Only EXIF orientation 6 tested | **Fixed.** Theory over all 8 orientations, on the shrink-first path |
| CR-L5 | Draft and photo limits can be exceeded in parallel | Tracked (K-103) |
| CR-L6 | A lost publish response looks like a failure | Tracked (K-106) |
| CR-L7 | `_save` caught only `ApiException`; single-photo picking; no index for the review queue | **Fixed:** any exception sets "failed"; one remaining place uses the single-photo picker. The review-queue index is not needed at current volume |
