# Location master data

Versioned datasets for schema `location`: countries, areas, transit lines and stations (with interchanges) and postal
codes (`MRT_SEARCH_DESIGN.md` §1, `DOMAIN_MODEL.md` §2).

| File | Content |
|---|---|
| `synthetic-location-v1.json` | **Synthetic** development data: Singapore country settings, 6 areas, 3 MRT lines and 1 LRT line, 20 stations (4 interchanges, 1 closed, 1 opening in 2030), 5 postal codes in the unallocated `99xxxx` range. Station names, positions and postal codes are invented. They are not real |
| `synthetic-location-v2.json` | Same records as v1; each postal code names its area (`areaKey`), which feeds the search area filter (K-32, Phase 08). Import v2 after v1 (or on its own) |
| `singapore-v1.json` | **Real** stations, lines, regions and towns with boundaries, from LTA and URA under the Singapore Open Data Licence 1.0 (ADR-0029). No postal codes: they are looked up at OneMap. Built by `scripts/location/build-singapore.mjs`; do not edit by hand |

A real dataset must set
`"synthetic": false` and name its source and licence in `source`; the importer refuses it otherwise.

## Rules

- Every record has a natural key: country `code`, area `key`, line `code`, station `key`, postal `postalCode`.
- Importing the same file again changes nothing (the SHA-256 of the file is recorded per dataset version).
- To change data, edit the file **and** increase `version`. Changing a file without a new version is rejected, and so is
  importing an older version than one already applied.
- Records left out of a newer version are kept. Retire a station with `closedOn` (the first day it is out of service).
- Unknown JSON fields are rejected, so typos fail loudly.
- Enum values: area `type` is `region`, `planning_area` or `district`; line `transportType` is `mrt` or `lrt`.
- An area may carry a `boundary` (GeoJSON polygon); it decides which town a looked-up address is in.
- A postal address may name its area with `areaKey` (an area of the same country).
- Every added or changed record is also written to `location.outbox`; Core.Api publishes it to `location.events` and Search.Indexer copies it into the search schema. `publish-location` writes all records once, for a search schema that missed earlier imports.
- Myanmar names (`my`) are optional and need native-speaker review (D-20).

## Import into the local stack

```powershell
pwsh ./scripts/check-user-secrets.ps1 -Fix        # once: copies the migrator password from .env
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- migrate
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-location data/seed/location/synthetic-location-v2.json
```

The tool connects as `shweeain_migrator` acting as `shweeain_owner`. An invalid dataset is rejected as a whole with
one message per problem (for example `transitStations[3]: line 'ZZZ' not found`), and nothing is written.
