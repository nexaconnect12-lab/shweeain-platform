# ADR-0029 Real stations and towns from files, postal codes one at a time
Status: **Accepted** (owner, 2026-12-26)

**Context:** Only invented stations and postal codes existed (K-195). Official sources and terms: `docs/compliance/LOCATION_DATA_SOURCES.md`. A complete postal table would be a licence and harvesting risk (K-25).

**Decision:**
- **Stations and towns** are the committed dataset `data/seed/location/singapore-v1.json`, built by `scripts/location/build-singapore.mjs` from LTA and URA files. A station's position is the middle of its exits. Stations opened after LTA's list are entered in the script from LTA's announcements.
- **Postal codes** are asked for at OneMap (Singapore Land Authority) when a member types one. The address is stored in `location.postal_lookup` with its town and published to search, so each code is asked for once. No complete table exists.
- A town is found with simplified boundaries (about 10 m) in `location.area.boundary`; a point up to 100 m outside belongs to the nearest one.
- **OneMap does not answer:** the member reads "not available right now" (503), never "unknown postal code". Stored codes keep working. A refused sign-in is not repeated for 60 seconds. Neither postal codes nor the account are logged; OneMap's reason for refusing a sign-in is.
- One postal code can have several entries (the building, its shops and offices). A building name is stored only when all entries agree, because ads show it.
- **Limit across all members (2026-12-27):** at most 500 new addresses a day (`Location:OneMap:SearchesPerDay`), counted in `location.address_lookup_day` per country and day of that country. When it is reached, new codes read "not available right now"; stored codes keep working. Every question to OneMap counts, also an unknown code. The server check writes an e-mail at 80%.
- **Searching near a postal code (2026-12-28):** anybody may, without signing in. The answer is only a point rounded to about 110 m. Searches may use at most 40% of the daily limit (`Location:OneMap:SearchersPercent`; 0 = only stored codes), so that they never stop people from posting. A code found this way is stored once, without who asked.
- The account is the owner's (`Location:OneMap:Email`, `Password`). Without it only stored codes are known.
- App and website show the notice the licence asks for.

**Consequences:** Posting an ad at a new address depends on OneMap. OneMap receives postal codes from our server, without who asked. The older search filter `location.postalCode` knows only stored codes; app and website use the point instead. Opening dates of older stations are not in the files: they carry the list's date, 27 January 2025, which means "open by then".
