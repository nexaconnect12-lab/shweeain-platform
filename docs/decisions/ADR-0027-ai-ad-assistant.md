# ADR-0027 AI help with the text of a room ad
Status: **Accepted** 2026-12-25 (owner)

**Context:** Many advertisers find it hard to write an ad, above all in two languages. The agreement (§9) allows AI only as an optional help behind a provider abstraction, with quotas, cost limits, timeouts and a fallback; the advertiser reviews everything, and nothing may be invented.

The owner decided on 2026-12-25 (D-10): Claude (Anthropic), model Opus 5.6, off until the owner adds a key; at most US$5 a month and 5 requests a day per member, both changeable in the staff portal; room ads only.

**Decision:**
- **What it does:** writes title and description in Myanmar and English from the answers, translates the text, or makes it easier to read. The app also lists useful questions still unanswered; it does that itself, without AI.
- **A module in Core.Api, not a separate service.** `ShweEain.Ai` has its own schema `ai`. It needs drafts, stations, amenities, portal settings, the audit log, data export and account deletion, all of which are in Core. The planned `AI.Api` can still be split off when load asks for it (ADR-0002). Calls are asynchronous, time-limited and at most `Ai:MaxConcurrent` at once, so a slow provider cannot hold up the rest.
- **What is sent:** an allow-list of answers in words (room, price, rules, amenities) and the name of the nearest station. For translating and improving, also the advertiser's own text. Never sent: phone, e-mail, account name, postal code, block, street, building, unit number, photos or IDs. Own text that contains contact details, a link, a unit number, a block number, a postal code, the ad's street or the member's display name is refused before anything is sent.
- **Checks on the answer:** all requested texts present and within the length limits; no contact details or links; no number that is neither in the answers nor in the advertiser's text; when writing, no amenity the advertiser did not choose. An answer that fails is not shown.
- **Review:** the app shows the proposal next to a clear choice. Only "Use this text" puts it in the ad, where it can still be changed. The normal publishing checks and moderation follow.
- **Cost:** before a call, the highest possible cost is reserved under a database lock; afterwards the real cost replaces it. If the outcome is unknown (timeout, crash), the reservation stays. So the month's total cannot pass the budget, as long as the configured prices are right. No automatic retries.
- **Settings:** on/off, monthly budget and daily requests are in the portal (`admin.ai_settings`, insert-only with an audit entry, as ADR-0023). Provider, model, prices and key are server configuration.
- **What is stored:** member, task, model, tokens, cost and time of each request. Never the text sent or received. Rows are erased after 90 days; deleting an account removes the member from them.
- **Stand-in:** `Ai:Provider=Sample` returns marked sample texts without any call. It starts only in Development and Testing.

**Alternatives:** a separate AI.Api (more to run, and it would call back into Core for everything); the model's own fallback to another model after a refusal (not used: another model has another price, and the template is already the fallback); showing doubtful answers with a warning (rejected: people overlook warnings).

**Consequences:**
- Texts leave Singapore for Anthropic, which keeps them for up to 30 days for this model. The privacy notice must say so before the key is added (C-06, C-08).
- The checks catch numbers, contact details and amenities, not every wrong statement; the advertiser's review stays necessary (T-13).
- Schema `ai` needs a database administrator once on an existing database (`03-ai-schema.sh`), because the migration role may not create schemas.
