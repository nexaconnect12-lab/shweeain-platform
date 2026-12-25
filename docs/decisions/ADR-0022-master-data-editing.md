# ADR-0022 Master data editing in the admin portal: one record at a time, recorded like an import, never deleted, and never silently undone by a file
Status: **Accepted** (owner approval, 2026-12-25)

**Context:** MRT lines, stations, areas and amenities could only be changed with a dataset file and a technical command (K-144, FR-ADM-02). The running service could only read them. Search orders events by a version that came from the import run.

The owner decided on 2026-12-25: build master data first; settings, statistics and appeals later. `admin` and `super_admin` may change data, `moderator` and `support` may look. Every change goes into the audit log.

**Decision:**
- **What can change:** names, coordinates, dates and line memberships of stations; names, type, colour and order of lines; names and parent of areas; names, group, visibility and order of amenities. New records can be added. Keys and codes are permanent. Countries, postal codes, amenity groups, lifestyle items and regulatory rules stay with dataset files (rules need legal review).
- **Nothing is deleted.** A station gets a closing date; an amenity is hidden. Existing ads keep what they name.
- **Each edit is an import run** named `admin-portal` in `location.import_run` or `reference.import_run`, holding the editor, the key and the old and new values. Its ID is the event version, so search applies edits and imports in the order they happened. Run, data and outbox rows are one transaction, under the importer's lock.
- **Audit log:** written right after the edit, with the same summary. If that write fails, the import run still shows who changed what (compare K-136).
- **Conflicts:** an update names the revision it was based on (PostgreSQL's `xmin`); an older one is refused with 409.
- **Files do not silently undo edits.** Edited records carry `edited_at`. An import that would change one is refused and lists them; `--overwrite-edits` replaces them.
- **Mistakes:** a station must be within `Location:MaxStationGapMeters` (10 km) of another one, its code must be free on the line, and names may not contain control or direction characters. If its position on a line is taken, the stations from there move on by one up to the next gap.
- **Database rights:** the runtime role gets INSERT and column-level UPDATE on exactly these fields, and DELETE only on line memberships.

**Consequences:** a compromised Core.Api could now change station data (T-106), but not keys, postal codes, rules or import history. Other Core.Api instances see amenity changes after `Reference:CacheSeconds` (5 minutes). The app shows amenities since 2026-12-25 (K-67, K-94).

**Later, already decided by the owner:** the settings page changes ad rules only (validity, repost wait, reminder, review, numbers of drafts and photos); statistics may include anonymous daily search counts, with very small numbers hidden and no person, device, address or typed text stored.
