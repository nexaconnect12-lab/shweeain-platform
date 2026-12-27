# Location data sources (D-08, C-13)

Status: **Recommendation accepted by the owner 2026-12-26 and built (ADR-0029).** Not legal advice.

Used, accessed 2026-12-26: LTA *Train Station Codes and Chinese Names* and *LTA MRT Station Exit*, URA *Master Plan 2025 Planning Area Boundary (No Sea)*. LTA's *Train Station* file only confirmed the positions. The owner registered a OneMap account on 2026-12-26.

| Need | Source | Size, date | Gives | Missing |
|---|---|---|---|---|
| Stations | LTA DataMall, *Train Station* | 255 kB, Sep 2026 | Station positions | Stations opened later; fields not checked |
| Station codes | LTA DataMall, *Train Station Codes and Chinese Names* | 17 kB, Jan 2025 | Codes, names, lines | Stations opened since January 2025: add by hand from LTA's announcements |
| Exits (check of positions) | data.gov.sg `d_b39d3a0871985372d7e1637193335da5` | 217 kB, 16 Dec 2026 | Station name and exit position | Codes, lines |
| Regions and towns | data.gov.sg `d_2cc750190544007400b2cfd5d7f53209`, URA Master Plan 2025 planning areas | 2.2 MB, Dec 2025 | Names and boundaries | |
| Postal codes, all buildings | OneMap Search API (SLA) | Per request | Block, road, building, postal code, position | Needs a free registered account and token; the request limit is not stated on the page read |
| Postal codes, HDB only | data.gov.sg `d_16b157c52ed637edd6ba1232e026258d`, HDB Existing Building | 57.5 MB, Nov 2026 | Block, postal code, shape | Street names (only a street code), all private homes |

**Licence:** data.gov.sg and OneMap publish the Singapore Open Data Licence 1.0: free use, copying and adapting, also commercially. Duties: a clearly visible notice with source, date and link to the licence; no impression of official approval. We carry the liability for claims from our use. It does not cover rights of third parties. LTA's API terms (read 2026-12-26) put its datasets under the same licence; the general terms of its website are stricter and apply "except as otherwise provided".

**Open points for the legal check:**
- OneMap's API terms put its data under the Open Data Licence, but the website's general terms forbid storing data beyond what they permit. Storing only the addresses people use for ads is the careful reading.
- HDB's *Property Information* page sends people to SingPost for postal codes, possibly for a fee, while another HDB file contains them.

**Recommendation:** import stations and towns from LTA and URA; ask OneMap for an address when a member types a postal code, and keep only those looked up. No copy of all postal codes, so there is nothing to harvest (K-25).
