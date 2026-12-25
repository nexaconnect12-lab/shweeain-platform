# Phase 21 Performance — 100k listings (2026-12-25)

Status: **local evidence on a developer workstation, not a production claim** (K-44): database, services and load
generator share one machine. Raw data: [`phase-21-2026-12-25/`](phase-21-2026-12-25/). Host, database settings and
dataset as in the [Phase 09 report](PHASE_09_SEARCH_BENCHMARK.md); the final run also held about 1200 listings
published by the sync measurements.

## Search

50 searches/s, 50 counts/s, 150 autocomplete/s and 5 heavy searches/s. "Before": 1 min straight to Search.Api. "After":
10 min after 1 min warm-up, **through the gateway**, answers compressed, with events being published during the first minutes.
Milliseconds, p50 / p95 / p99.

| Operation | Target (p95) | Before | After |
|---|---|---|---|
| Search, all shapes | 300 | 8.5 / 64 / 118 | 8.1 / 48 / 72 |
| Count | 500 | 5.9 / 37 / 58 | 6.4 / 39 / 59 |
| Station autocomplete | 200 | 0.6 / 1.1 / 2.3 | 0.8 / 1.5 / 2.6 |
| 3 whole lines, 2 km, best match | 300 | 439 / 512 / 518 | 107 / 126 / 141 |
| 30 stations, 2 km, nearest first | 300 | 378 / 435 / 461 | 79 / 94 / 104 |
| Best match, no location, pages 1–10 | 300 | 92 / 102 / 119 | 84 / 91 / 99 |
| Common keyword | 300 | 86 / 101 / 113 | 76 / 85 / 113 |

After: 45143 searches, 30001 counts, 90001 autocomplete calls; failed requests 0, duplicate results 0.

**Fixed (K-48):** station searches sorted by best match or distance looked up the nearest station once per matching
listing. The shortest distance is now taken while the matching listings are collected.
`Random_station_filters_agree_between_page_count_and_alert_matching` proves the same results.

## New and paused ads, saved-search alerts

5 listings/s published to a real broker for 60 s (300 listings, half of them paused again), 10,000 saved
searches, with the search load running. Time from publish until a poll every 20 ms sees the result, p50 / p95 / max.

| Step | Target (p95) | Before | After |
|---|---|---|---|
| New ad is in search | 5 s | 31 / 33 / 469 ms | 31 / 33 / 471 ms |
| Paused ad is gone | 5 s | 30 / 47 / 58 ms | 30 / 45 / 46 ms |
| New ad checked against all saved searches | 60 s | 12.7 / 17.6 / 19.1 s | 1.5 / 2.5 / 3.0 s |

**Fixed (K-121):** planning one SQL branch per saved search took nearly all the time, even for a single listing.
Searches whose price or stations cannot fit are now dropped in memory (`MatchPrefilter`), and alerts are written per
group. The matcher looks every 2 s, which is part of the number.

Not included: the outbox relay before (polls every 500 ms) and the notification step after (push is off, K-122).

## Ad details and photos

40 requests each through the gateway on the local stack (6 ads, so no statement about a large database): details p95
10 ms, photos p95 8–11 ms. The first request after a pause can take 2 s on this computer: Windows tries `localhost`
over IPv6 first, where the containers do not listen. Local only.

Search answers are compressed by the gateway now: 8.4 KB → 2.3 KB for six ads.

## Website

`apps/web/scripts/measure-pages.mjs`: Chromium as a phone, 1.6 Mbit/s, 150 ms delay, CPU 4x slower, empty cache,
median of 3. Local stack.

| Page | Largest content (target 2.5 s) | Layout shift (target 0.1) | Myanmar font ready | Downloaded |
|---|---|---|---|---|
| Home (my) | 0.6 → 0.7 s | 0 | 3.7 → 2.1 s | 648 → 337 KB |
| Search | 0.7 → 0.6 s | 0.068 | 3.8 → 2.2 s | 665 → 353 KB |
| Ad with 3 photos | 0.8 → 0.8 s | 0 | 3.9 → 2.4 s | 689 → 378 KB |
| MRT list | 0.6 → 0.6 s | 0 | 3.9 → 2.1 s | 676 → 365 KB |

A second visit downloads 16–45 KB. Until the font arrives, the phone's own Myanmar font shows the text.

**Fixed:** the font was a 785 KB file that browsers checked again on every visit. It is now 169 KB (WOFF2, without the narrow
widths and thin weights the site never uses) and kept for a year. 24,500 Myanmar characters in four weights looked
identical to the pixel in Chromium. The sign-in pages use the same file.

## Not measured

- A production-like server, real networks and phones, 1 million listings, more than 50 searches/s.
- The app's own speed (start, scrolling) on a real phone (K-16).
- Core.Api with a large database: chat, posting, moderation lists.
- Images on a real ad: the local test photos are small.

Repeat: `pwsh ./scripts/bench/run-search-bench.ps1 -Gateway -Sync` (add `-Reuse` and shorter times for a quick look).
