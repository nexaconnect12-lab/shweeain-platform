# ADR-0031 Members accept the terms of use before they post or write
Status: **Accepted** (wording approved by the owner 2026-12-27)

**Context:** Google Play's rule for apps with content made by users: people must accept terms that define and forbid objectionable content *before* they create or upload anything. TohEain had no such terms (K-200).

**Decision:**
- One set of terms, in English and Myanmar, at `/{lang}/terms` on the website. The English text counts. The page exists only with an operator name and contact, as the privacy notice.
- **The server decides.** `Profile:TermsVersion` is the version in force (0 = none). Until a member accepted it, every call that stores something others can see answers 403 `profile.terms_required`: starting or publishing an ad, editing, resubmitting or reposting one, uploading a photo, the same for room requests, starting a conversation, sending a message, setting a display name.
- **Never asked for:** reading, saving a private draft, reporting, blocking, appeals, pausing or deleting one's own content, data export, account deletion.
- `user_profile` keeps the version and the time of the last acceptance; both are in the data export.
- **The app asks when it is needed**, not at sign-in: a short summary, a link to the full text, a box "I am 18 or over and I accept". Then it finishes the call that was waiting. "Not now" sends nothing and keeps what was typed.
- When the terms change in meaning: new date in `terms.ts`, raise the version, and everybody is asked again.

**Consequences:**
- A new call that stores something must be put into one of two lists in `TermsApiTests`, or that test fails.
- App builds before 8 show only a general error when the server asks. Build 8 goes to the testers before the server is updated.
- Only the last acceptance is kept, not a history. The website shows one version, the current one; older wordings are in Git.
- A yes is remembered in memory for one hour per version.
- A lawyer has not checked the text (C-06).
- Version 2 (2026-12-31): a room ad may say whether the room is for men, women or both; every other refusal stays forbidden (C-12, K-216).
