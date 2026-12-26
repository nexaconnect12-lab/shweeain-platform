# ShweEain Project Agreement v1.0

| Field | Value |
|---|---|
| Document status | **APPROVED** by project owner (chat, 2026-12-16) |
| Version | 1.0 |
| Prepared | 2026-12-16 (Asia/Singapore) |
| Phase | 00 — Project Agreement and Brand |
| Source | "ShweEain Platform Master Project Agreement, Architecture and Implementation Instructions v1.0" (supplied by project owner in chat, 2026-12-16) |

> The project owner's master instructions are the governing source. This document condenses them into normative, testable form, adds the Phase 00 findings, and lists every decision that still needs approval (section 14). If the two disagree, the master instructions apply until an approved revision resolves the difference.
> **Action for owner:** save the original master instructions text as `docs/agreement/MASTER_INSTRUCTIONS_v1.0.md` so that it lives in the repository (open item D-01).

---

## 1. Project identity

| Item | Value | Verification status |
|---|---|---|
| Name | TohEain (တို့အိမ်); until 2026-12-26 ShweEain | Owner decision, ADR-0030. IPOS searched by the owner 2026-12-26, nothing similar (D-02) |
| Myanmar brand | ရွှေအိမ် | Proposed |
| Slogan (EN) | Find Your Room. Find Your Home. | Proposed |
| Slogan (MY) | စိတ်ကြိုက်အခန်း ရွှေအိမ်မှာရှာ | Proposed. Needs a native-speaker copy review |
| Repository | `shweeain-platform` (GitHub) | Not yet created. Local folder has no Git repository |
| Local directory | `D:\DevOps\shweeain-platform` | **Confirmed** (exists, was empty at Phase 00 start) |
| Working branch | `feature/shweeain-foundation` | Proposed. Created once Git is initialised |
| Primary domain | toheain.com | Registered by the owner 2026-12-26 |
| Alternative domains | toheain.sg, toheain.app | Not registered on 2026-12-26 |
| .NET root namespace | `ShweEain` | Proposed |
| iOS bundle ID / Android app ID | `com.toheain.app` | Fixed with the first upload |
| Keycloak realm | `shweeain` | Proposed |
| Market / currency / languages / TZ | Myanmar community in Singapore / SGD / `my`, `en` / `Asia/Singapore` | Confirmed by owner |

Domains, bundle identifiers and store accounts are configured per environment and are never hardcoded.

## 2. Vision and objectives

ShweEain is a **search-first, mobile-first, Myanmar-first, free-first** room marketplace that connects room providers (owners, authorised tenants, agents) with tenants and roommates.

| ID | Objective (UX target, validated by usability tests) |
|---|---|
| OBJ-1 | A tenant finds a suitable room within 30 seconds |
| OBJ-2 | An advertiser publishes a complete ad within 2 minutes |
| OBJ-3 | An advertiser reposts an existing ad with minimal interaction (target: 3 taps or fewer after confirming price and availability) |
| OBJ-4 | Search, posting, reposting, room wanted, roommate ads, saved searches and basic alerts are free |
| OBJ-5 | Fewer duplicate and stale ads (measured by stale-ad rate and duplicate-detection hits) |
| OBJ-6 | Build a trusted community: verification badges that state accurately what was checked, plus reporting and moderation |
| OBJ-7 | The architecture is ready for other countries, currencies, languages and transport systems |

**Competitive thesis:** our advantage is accurate, structured, searchable room information plus effortless posting and reposting, not a long feature list. The main competitor (ShweRooms) keeps most room details in free text. ShweEain makes every searchable attribute a structured field.

## 3. Applications

1. **Mobile app** (Flutter: iOS and Android). One app serves tenants and advertisers. Platform-adaptive UI, light and dark themes, accessibility, push notifications, deep links, `my` and `en`.
2. **Public website** (Next.js). SEO-friendly search, listing pages, MRT landing pages, sharing, app links.
3. **Administration portal** (React). Moderation, users, master data, configuration, analytics, audit.

## 4. Roles

Guest · Registered user · Tenant · Room advertiser · Property owner · Authorised existing tenant · Property agent (subject to CEA rules) · Moderator · Administrator · Super administrator · Customer support operator.

- One account may hold both tenant and advertiser capabilities.
- Guests can browse, search and view ads.
- Publishing, managing ads, synced favourites, alerts and messaging require sign-in.
- Authorisation is permission-based on top of roles. Administrative roles can never be self-assigned through public registration.

## 5. Marketplace modules (MVP)

- **Room Available:** physical room type (master, common, private, studio, entire unit and so on) is kept separate from the rental arrangement (whole room, shared room, bed space, entire property).
- **Room Wanted:** structured requirements (MRT stations and lines, areas, budget, maximum deposit, room types, arrangement, group size, maximum sharing, cooking, amenities, move-in date, duration, contact preferences).
- **Roommate:** roommate wanted ads, an existing tenant seeking occupants, group-seeking. Privacy and safety controls apply. Only lawful compatibility preferences are allowed.

## 6. Search and Discovery (highest priority)

Search is a separate bounded context with its own read model, APIs, indexes, tests and performance budget. The normative semantics are in `docs/search/SEARCH_ENGINE_DESIGN.md`. In summary:

| Rule | Semantics |
|---|---|
| Multiple MRT stations / lines / room types / property types | OR within the category |
| Required amenities | AND |
| Different categories | AND |
| Unspecified filter | Ignored |
| Unknown value | Never satisfies an explicit positive or negative filter |
| Price range | Inclusive; compared only within the same pricing basis |
| Duplicates | Each listing appears once. The nearest matching station and its distance are shown |
| Status | Only `Active` and visible listings. Expired, rented, paused, removed, suspended and moderated listings are excluded |
| MRT distance (MVP) | Straight-line distance, clearly labelled. Options: 250 m, 500 m, 800 m, 1 km, 1.5 km, 2 km, any |

## 7. Advertisement lifecycle

States: `Draft → PendingReview → Active ⇄ Paused → Rented | Expired → Archived`. Also `Rejected` and `Removed` (moderation).

Configurable defaults (proposed): validity 30 days · expiry reminder 3 days before · repost cooldown 24 hours for active ads · periodic availability confirmation · drafts kept until deleted or until the retention policy applies.

A repost keeps the property, room, photos, amenities, rules, description and contact details. It requires the advertiser to confirm price and availability. It never creates a second active ad for the same rental offer, and every repost is recorded.

## 8. Trust, safety and compliance

- Contact verification, identity verification and ownership verification are separate. A badge shows only what was actually verified.
- An advertiser's declaration does **not** establish ownership or rental authorisation.
- Exact unit numbers are hidden by default.
- **No rental payment or deposit collection in the MVP.**
- Singapore rules that affect the product (from the Phase 00 review on 2026-12-16; legal review is still required):
  - HDB bedroom rental: the owner must live in the flat, HDB approval is required, minimum 6 months per tenant per application, no short-term or tourist rentals.
  - Rental occupancy caps differ by property type and flat size. A **temporary relaxation for larger HDB flats and private homes has been extended to 31 Dec 2028** (HDB/URA, 15–16 Jan 2026). Private: 6 unrelated persons by default, 8 for homes of at least 90 m² that are registered with URA.
  - Private residential minimum stay periods (URA) apply.
  - The rules are kept as **configurable, versioned regulatory rule data** with source and effective dates, never hardcoded.
  - PDPA, CEA advertising rules for agents, and consumer protection also apply. See `docs/compliance/COMPLIANCE_CHECKLIST.md`.

## 9. AI

AI is optional and never a core dependency. A template-based generator must work without AI. AI output is always reviewed by the advertiser and must never invent features, prices, availability or ownership claims. AI sits behind a provider abstraction with quotas, cost limits, timeouts and a fallback. For natural-language search, the AI only produces structured filters. The deterministic engine does the retrieval.

## 10. Technology baseline (proposed; ADRs in `docs/decisions/`)

Flutter + Riverpod + GoRouter · .NET 10 LTS (ASP.NET Core, EF Core, YARP, SignalR, Worker Services) · PostgreSQL + PostGIS + pg_trgm · Redis · RabbitMQ · S3-compatible storage · Keycloak (OIDC with PKCE) · Next.js (TypeScript) · React admin · Docker Compose · OpenTelemetry · GitHub Actions.
Out of scope until measurements justify them: Kubernetes, OpenSearch.

## 11. Non-functional targets (proposed; must be proven with test evidence)

Search p95 < 300 ms · count p95 < 500 ms · MRT autocomplete p95 < 200 ms · index sync < 5 s · saved-search alert < 60 s · zero duplicate results · page size 20 · test dataset 100k active ads (1M later) · 99.9% availability objective, subject to budget.

## 12. Ways of working

- Documentation-driven, phase-based delivery (roadmap: `docs/implementation/IMPLEMENTATION_ROADMAP.md`). Each phase has requirements, acceptance criteria, tests and updated docs.
- Definition of Done as in master instructions section 35.
- No pushes, merges, force-pushes, destructive operations, production deployments or spending without owner approval.
- No secrets in Git. Only synthetic or authorised test data. Competitor content is never copied.

## 13. MVP scope vs future scope

**MVP (Phases 01–23):** Room Available, Room Wanted, Roommate · core and MRT/geospatial search · saved listings, saved searches and alerts · ad wizard, management and reposting · Keycloak auth · basic messaging · social sharing and deep links · template-based plus optional AI description help · public website with SEO · admin and moderation · `my`/`en`.

**Future (Phase 25+, needs explicit approval):** walking routes and commute search · natural-language search · room comparison · recommendations · advanced identity and ownership verification · monetisation (featured ads, boosts, subscriptions, banners) · classifieds, business directory, jobs, exchange rates, Myanmar property sales and other ShweRooms community modules · other countries.

## 14. Decisions requiring owner approval

See `docs/implementation/IMPLEMENTATION_STATUS.md` → "Outstanding decisions" (D-01 … D-20).

## 15. Approval

| Role | Name | Decision | Date |
|---|---|---|---|
| Project owner | (approved in chat) | ☑ Approved. Decisions D-01…D-20 adopted as recommended | 2026-12-16 |

Once approved, Phase 01 (Architecture and Technical Design) may begin.
