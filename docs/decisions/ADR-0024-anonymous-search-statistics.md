# ADR-0024 Statistics in the admin portal: anonymous daily search counts
Status: **Accepted** (approved by the owner 2026-12-25)

**Context:** Staff could not see what people search for, or how many ads and reports there are over time (K-144). Search history is personal data, so it must not be collected for this.

The owner decided on 2026-12-25: count MRT stations, lines and areas only, plus all searches and those that found nothing; show ads and reports too; hide search numbers below 10; `admin` and `super_admin` only; keep 13 months.

**Decision:**
- **What is stored:** `search.search_daily_stat (day, country_code, kind, place, searches)`, one number per day and place. Never a person, session, device, address, typed text, postal code, map point, other filter, or which places were searched together.
- **What counts as a search:** the first page of a valid search with at least one filter. Opening the list without a filter, further pages and the count on the filter button do not count. The same person searching again counts again, because recognising them would need tracking.
- **Pages that search by themselves** send `counted=false`: the website's MRT pages, which search engines visit.
- **How:** Search.Api adds up in memory and writes every `SearchStatistics:FlushSeconds` (30) and at shutdown. A crash loses up to that much; counts never slow down or fail a search. Search.Api deletes counts older than the current and the 12 previous calendar months.
- **Hiding small numbers:** Search.Api never returns a search number below `HideBelow` (10; it cannot be set lower) and does not list such places. Only complete days can be read.
- **Fixed periods:** last 7 days, last 30 days, or a calendar month. With free dates, a hidden number would be easy to work out from two overlapping periods.
- **Ads and reports** are counted from existing data when the page is opened: ads published for the first time, ads marked as rented, reports by day and reason.
- **Who asks whom:** Core.Api asks Search.Api with the administrator's own token (`statistics.view`), as in the data export. If Search.Api does not answer, the page says so and shows the rest.

**Alternatives:** an event per search, summed later (rejected: it stores each search, if only for a while); an analytics service or third-party tracker (rejected: personal data leaves the system, and cost); counting people (rejected: needs tracking).

**Consequences:** the numbers show interest, not people, and can be inflated by repeated searches (T-108). Limits: K-190.
