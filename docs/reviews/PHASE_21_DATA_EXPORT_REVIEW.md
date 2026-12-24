# Phase 21 Review — Data export and account deletion in the app

Date: 2026-12-24 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), on the uncommitted changes. Neither ran tests; the results below are from the main session after the fixes. The fixes were not reviewed again. No critical or high findings.

## Fixed

| ID | Finding | Fix |
|---|---|---|
| SR-M1 | Ads and photos kept only for a report were exported and so revealed the report | Left out for everyone; a test compares a reported and an unreported person |
| SR-M2 / CR-L4 | A delayed deletion changed `updatedAt`, and the page named a report as the reason | No trace in the profile; neutral text with the latest date |
| SR-M3 | Very large exports could exhaust memory | Messages streamed in pages; one per person, two per process, time limit |
| CR-M1 | Texts said room requests are hidden; they are closed for good | Texts corrected (app, website) |
| CR-M2 | The page showed a general error when offline | Fixed, with a test |
| CR-M3 / SR-L4 | Four queries exported new columns automatically | Columns listed |
| CR-M4 | "What is kept" was incomplete and promised an erasure that is not built | Corrected; no end promised for the log (K-163) |
| CR-L1 | A failure while streaming still produced a valid-looking ZIP | The end is withheld; test added |
| CR-L2, CR-L3 / SR-L1 | Exports deleting each other's file; file left on the phone | One at a time; deleted at app start, sign-out and the next visit (K-170) |
| CR-L5, L6, L7 | Saved rooms could be cut off; prices without a basis; sections missing | Error instead; reposts with basis and publications added; README names what is not included |
| CR-L9 | Missing tests | Added |
| SR-L2 | Refused calls used up the person's limits | Checked before the limiter; cancelling has its own limit |
| SR-L3 | The token could travel over plain HTTP | https required unless switched off |
| SR-L5 | Another person's browser session stayed open | Ended |

## Open

SR-L6 (forged e-mail requests): K-169 · older refresh tokens: K-167 · the late date as a hint: K-168. CR-L8: moderation results the person was already told (removal reason, notices) are in the export.

## Results

.NET 1010/1010 (build 0 warnings); Flutter 318/318, analyzer clean; website Vitest 51/51 and Playwright 45/45. Portal unchanged, not run again. CI not run (K-08). Two website tests of shared strings had been failing since the app's texts changed; fixed here, with an outdated "coming soon" text on the listing page. At review time not run on a device, against the local stack or through the gateway. Afterwards (2026-12-24) the owner ran the export and the deletion request on the Android emulator through the gateway and the upgraded local stack (K-100).
