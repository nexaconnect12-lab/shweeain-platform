# Reference data

Versioned dataset for schema `reference`: amenity categories, amenities and regulatory rules (ADR-0008,
`DOMAIN_MODEL.md` §3). Imported like the location data (`data/seed/location/README.md`): same file again = no change,
changed content needs a higher `version`, any error rejects the whole file, records left out of a later version are kept.

| File | Content |
|---|---|
| `reference-v1.json` | 3 amenity categories and 15 amenities (product taxonomy). 4 regulatory rules from the compliance checklist (C-01 HDB minimum lease of 6 months; C-02 default private-home cap of 6 people), all `pending` |
| `reference-v2.json` | Version 1 plus 10 lifestyle options for roommate and room wanted ads (Phase 15). Lifestyle items only: never sex, race, religion, nationality, age or other protected or proxy attributes (C-12, T-15) |
| `reference-v3.json` | Version 2 plus Myanmar names for the amenities and their groups (drafts, waiting for the owner's review) |

## Regulatory rules

- **Only `approved` rules are enforced.** A pending rule is stored and visible to admins but does nothing: publishing
  proceeds and the listing is flagged for review (INV-06, INV-07). Approving a rule needs legal review (C-01, C-02,
  D-19) and a `reviewedOn` date.
- The `sourceUrl` values are the regulators' sites; the exact pages are to be recorded during legal review (K-29).
- Not modelled yet: HDB occupancy caps per flat type (values unconfirmed, K-05) and the 8-person cap for private homes of
  at least 90 m² registered with URA (needs a property attribute for URA registration, K-29).
- A rule applies to a country, a property type and optionally a flat type or minimum floor area (m²). The most
  specific approved rule in force wins; approved rules with the same scope must not overlap in time.
- Change a value by retiring the old rule (`effectiveTo`) and adding a new key, so history stays readable.
- Enum values: `kind` is `max_occupancy` or `min_lease_months`; `reviewStatus` is `pending`, `approved` or `rejected`;
  property types are `hdb`, `condo`, `apartment`, `landed`, `shophouse`, `other`.

## Amenities

Keys are lower-case snake_case and appear in API filters, so a key never changes meaning. Retire an amenity with
`"isActive": false` (existing listings keep it). Myanmar names are left empty until reviewed by a native speaker (D-20).

## Lifestyle options

Keys describe a person or a home (`non_smoking`, `works_night_shifts`) and are used both for "about me / us" and for
"looking for" on roommate and room wanted ads. Retire an item with `"isActive": false`. Adding an item needs the same
care as C-12: only lawful lifestyle items, reviewed before launch. Myanmar names wait for review (D-20).

## Import into the local stack

```powershell
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- migrate
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-reference data/seed/reference/reference-v3.json
```
