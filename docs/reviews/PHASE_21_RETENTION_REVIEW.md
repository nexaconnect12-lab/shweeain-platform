# Phase 21 Review — Privacy and retention

Date: 2026-12-24 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), on the uncommitted changes. Neither ran tests; the results below are from the main session after the fixes. The fixes were not reviewed again.

## Fixed

| ID | Finding | Fix |
|---|---|---|
| SR-H1 | A scam reported through a chat did not hold the ad, so the reported person could have it erased | The case records the ad and holds it; subject and title are copied to the report |
| SR-M1 / CR-3 | Message evidence disappeared when the reporter deleted the account | Only the reporter's ID is removed |
| CR-1 | A held ad of a deleted account could outlive its case by up to a year | `owner_deleted_at`: erased in the same run as the case |
| CR-2 | A slow or failing outbox purge held up publishing, including events that hide ads | One batch per pass, own error handling |
| SR-M6 | "+tag" and Gmail dot variants avoided the block; unverified addresses counted | Variants normalised; verified addresses only |
| SR-M3 / CR-4 (part) | A suspension recorded during account deletion could leave no code | Read again under the lock that suspending takes |
| SR-L1 | Screening could be used to load Keycloak | Existing routes only; failures remembered for 15 s |
| CR-5 | An unexpected error in the retention worker would have stopped Core.Api | Caught and logged |
| CR-6 | Missing tests | Added: staff account, a failing step, paging of conversations. Not tested: the worker's timer, a failing outbox purge |

## Open

SR-M2: K-161 · SR-M3 (deletion before staff act): K-160 · SR-M4: K-162 · SR-M5: K-163 · SR-L2: K-165 · SR-L3: K-164 · SR-L4: K-166.

## Results

.NET 998/998 (build 0 warnings); portal Vitest 96/96 and Playwright 37/37. Flutter unchanged, not run again. CI not run (K-08). The new migrations ran only against test databases, not the local stack (K-100).
