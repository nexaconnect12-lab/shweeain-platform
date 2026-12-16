# Business Requirements

Status: **Draft v1.0, awaiting approval** · Source: master instructions sections 2–19 and 27–28.

| ID | Business requirement | Rationale | Measure | Priority |
|---|---|---|---|---|
| BR-01 | Tenants can find a suitable room quickly, using structured search with multiple MRT stations | Core value proposition | Usability: median time to first relevant result ≤ 30 s | Must |
| BR-02 | Advertisers can publish a complete ad quickly | Supply acquisition | Median publish time ≤ 2 min | Must |
| BR-03 | Advertisers can repost with minimal effort | Freshness and retention | 3 or fewer interactions after confirmation | Must |
| BR-04 | Core services are free (search, posting, reposting, wanted and roommate posts, saved searches, basic alerts, basic messaging, template-based descriptions) | Free-first growth | No payment dependency in the MVP | Must |
| BR-05 | Fewer stale and duplicate ads | Trust | Stale-ad rate and duplicate-detection metrics on the admin dashboard | Must |
| BR-06 | Guests can browse without an account | Low friction | Search and listing detail work without signing in | Must |
| BR-07 | One account for tenant and advertiser roles | Simplicity | Single app and single account | Must |
| BR-08 | Myanmar-first bilingual experience | Target community | 100% of UI strings in `my` and `en` | Must |
| BR-09 | A trusted marketplace (verification, reports, moderation, blocking) | Scam prevention | Report-to-action SLA (to be decided, D-15) | Must |
| BR-10 | Room Wanted and Roommate marketplaces | Demand-side matching | Matching search available | Should (MVP) |
| BR-11 | Alerts when new matching ads appear | Retention | Alert ≤ 60 s after publish | Must |
| BR-12 | Social sharing and deep links to grow through community channels | Growth | Shared links open the app or website | Must |
| BR-13 | Optional AI help for writing ads | Posting speed and quality | Template fallback always available | Should |
| BR-14 | Admin tools for moderation, master data and configuration | Operations | All lifecycle rules configurable | Must |
| BR-15 | Ready for international expansion | Long-term growth | No hardcoded country, currency or transport assumptions | Must (architecture) |
| BR-16 | Compliance with Singapore housing, agent and privacy rules | Legal | Compliance checklist reviewed by a lawyer before launch | Must |
| BR-17 | Monetisation hooks for the future, behind feature flags | Sustainability | Flags exist. Nothing paid in the MVP | Could |
| BR-18 | Community modules (jobs, classifieds and so on) are deferred | Focus | Not in the MVP | Won't (MVP) |
