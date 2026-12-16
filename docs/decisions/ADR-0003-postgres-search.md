# ADR-0003 PostgreSQL/PostGIS search read model
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Context:** Search is mostly structured and geospatial filtering, at 100k to 1M active listings.
**Decision:** A denormalised `search.room_listing_index` table with PostGIS `geography(Point)`, GiST, B-tree and GIN indexes, `pg_trgm` for keyword and autocomplete, and a precomputed `search.listing_station_distance` table. OpenSearch is adopted only if load tests miss the NFR targets after tuning.
**Consequences:** One fewer infrastructure component. Strong consistency within the read DB. Multilingual fuzzy search is limited (Myanmar tokenisation remains a known limitation).
