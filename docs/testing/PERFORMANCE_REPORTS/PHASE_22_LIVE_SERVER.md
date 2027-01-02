# Phase 22 — speed of the real test server, from outside (2026-12-29)

Status: **one visitor at a time, with the few ads of the beta.** It shows how fast the pages are, not how many visitors
the server can take (K-184). Server: 2 CPUs, 4 GB, Singapore (ADR-0028), version `d3ad2e0` for the website. Measured from
one place in Singapore, 4 ms from the server.

## Server time

`node tests/performance/live-check.mjs https://toheain.com https://api.toheain.com 15`: 15 rounds, one request at a
time, open connection, network time taken off. No failed requests.

| What | Median | Slowest of 14–15 |
|---|---|---|
| Home page | 42 ms | 157 ms |
| Search page | 46 ms | 152 ms |
| MRT list | 67 ms | 158 ms |
| Search, newest | 10 ms | 13 ms |
| Search near a station | 9 ms | 12 ms |
| Count | 3 ms | 8 ms |
| Station suggestions | 3 ms | 11 ms |
| Ad that does not exist | 9 ms | 146 ms |
| Photo (medium, 43 KB) | 38 ms | 1050 ms |

The slow photo did not come back: 40 more loads, one every 0.6 s, took 23–51 ms. Its cause is not known; the website had
been restarted shortly before.

## As a mid-range phone on a slow connection

`apps/web/scripts/measure-pages.mjs`: Chromium, 1.6 Mbit/s, 150 ms, CPU 4x slower, empty cache, median of 3.

| Page | Largest content (target 2.5 s) | Layout shift (target 0.1) | Myanmar font ready | Downloaded |
|---|---|---|---|---|
| Home (my) | 0.7 s | 0 | 2.2 s | 341 KB |
| Search, with photos | 2.5 s, again 2.3 s | 0.001 | 3.3 s | 567 KB (photos 219) |
| Ad without photos | 2.0 s, again 0.6 s | 0 | 2.2–3.6 s | 336 KB |
| Two ads with photos | 1.7 s, 1.9 s | 0.033, 0 | 2.7–2.8 s | 442–462 KB |
| MRT list | 0.6 s | 0 | 2.1 s | 338 KB |
| Help | 0.7 s | 0 | 2.1 s | 336 KB |

A second visit downloads 17–29 KB and shows the page in about 0.5 s.

**The search page is right at its target**, because of its photos: 40–75 KB each at "medium" size.

## Many visitors at once: trial on the development computer

`infrastructure/server/load-test.sh` with all test containers held to 2 processors, 100,000 invented ads (written in
190 s), 45 s for each step. **Not the server:** its processors are slower. One action every 10 seconds for each
visitor, half in the app, half on the website.

| Visitors at once | Search, 95% within | Page, 95% within | Failed | Busiest |
|---|---|---|---|---|
| 50 | 104 ms | 48 ms | 0% | website 9% |
| 100 | 62 ms | 45 ms | 0% | database 26% |
| 200 | 69 ms | 47 ms | 0% | website 23% |
| 400 | 119 ms | 59 ms | 0% | database 73% |
| 800 | **1078 ms** | 326 ms | 0.1% | database 110% |

Quick up to 400; the database is the limit.

## Many visitors at once: first run on the server (2026-12-30, 07:54), not conclusive

Version `84a8866`, 2 processors, 4 GB, 100,000 invented ads (written in 958 s, five times slower than the trial).

| Visitors at once | Search, 95% within | Page, 95% within | Page, median | Failed | Busiest |
|---|---|---|---|---|---|
| 50 | **684 ms** | 480 ms | 128 ms | 0% | gateway 31%, website 26%, database 16% |

The test stopped there. The processors were less than half busy, so this is probably not the server's limit. Possible
causes, none proved: programs and database still cold (warm-up of 25 s), too little memory for 100,000 ads next to the
site, a slow disk, processor time taken by other customers of the host. The real site needed at most 278 ms meanwhile
and was as quick as before afterwards. The script now warms up for 90 s, goes one step further after a slow one and shows
the medians, disk wait, taken processor time, free memory and swapping. With one processor of the development computer
and 5,000 ads it stays quick up to 400 visitors.

## Many visitors at once: second run on the server, 5,000 ads (2026-12-30, 08:26)

Version `22a987d`, warm-up 90 s, 45 s for each step. No disk wait, no processor time taken by others, at least 900 MB free.

| Visitors at once | Search, 95% / median | Page, 95% / median | Failed | Not started in time | Server busy | Website (100% = 1 processor) |
|---|---|---|---|---|---|---|
| 50 | 48 / 21 ms | 168 / 69 ms | 0% | 0% | 33% | 12% |
| 100 | 50 / 20 ms | 178 / 67 ms | 0% | 0% | 46% | 25% |
| 200 | 56 / 21 ms | 647 / 75 ms | 0% | 0% | 65% | 80% |
| 400 | 118 / 31 ms | **19954 / 8130 ms** | 0% | **11.4%** | 87% | 89% |
| 800 | **8846** / 94 ms | **41727 / 11017 ms** | **11.8%** | **43.2%** | 97% | 63% |

**Quick up to 200 visitors at once**, that is about 10 website pages and 10 app requests a second. **The website is the
limit**: it is one program that uses one processor, and 200 visitors nearly fill it. Search still has room at 400. The
real site needed at most 226 ms up to 200 visitors and 333 ms at 800, and was as quick as before afterwards.

The slow first run is not explained: it had 100,000 ads and a short warm-up. To be repeated before that many ads.

## Website on both processors (2026-12-30, development computer, not yet on the server)

Two changes: the website runs as two copies (`WEB_COPIES`, Caddy keeps a visitor on one copy), and the long station and
area lists of the search form are made once instead of for every page (`lib/choices.ts`). Pages with the form need about a
quarter less processor time (home and search 6–8 ms, now 5–6 ms); the MRT list is unchanged. Same load test, both held to two processors, 5,000 ads, 30 s steps:

| Visitors at once | Before: page 95% / median | After: page 95% / median |
|---|---|---|
| 400 | 35 / 16 ms | 35 / 16 ms |
| 800 | 43 / 14 ms | 44 / 13 ms |
| 1600 | **3502 / 1297 ms**, 4.8% not started in time | 240 / 37 ms, 0.1% not started in time |

This computer is several times faster than the server, so only the difference counts, not the numbers of visitors.
Tried with the real Caddyfile: one visitor stays on one copy and the limit per minute counts right; with one copy killed
and with both renewed under way, all 400 requests were answered (slowest about 3 s).

## 100,000 ads, two website copies, newest search (2027-01-01, development computer, not yet on the server)

Version `ddfa0f4`, everything held to two processors, 45 s for each step, the searches now also ask for gender and couples.
"After" has two changes in the search: an area alone is a condition on the ad itself (before, the table of ads was read
twice), and one search uses one database process (before, up to three).

| Visitors at once | Before: search 95% / median | After: search 95% / median | Before: page 95% | After: page 95% |
|---|---|---|---|---|
| 100 | 70 / 14 ms | 51 / 12 ms | 45 ms | 39 ms |
| 200 | 71 / 13 ms | 54 / 10 ms | 46 ms | 42 ms |
| 400 | 80 / 11 ms | 64 / 11 ms | 48 ms | 44 ms |
| 800 | **714** / 57 ms | 150 / 18 ms | 192 ms | 104 ms |

No failed request; 0.1% not started in time at 800 before, none after. The slow searches were those that match thousands
of ads (several stations, a whole line, a large area). Alone they take 40 to 90 ms; 80 of them, 8 at once, need about a
third less time than before. One run each, so small differences mean nothing. This computer is several times faster than
the server: the gain counts, not the number of visitors.

## Not measured

- Many visitors at once on the server itself: 100,000 ads after a long warm-up.
- Sending messages, posting ads and uploading photos on the server.
- The app on a real phone.
