# ADR-0026 Rejecting several ads of a review queue together
Status: **Accepted** (approved by the owner 2026-12-25)

**Context:** Staff opened and decided every waiting ad one by one, also when many were spam (K-144).

The owner decided on 2026-12-25: in the two review queues only (listings and Room Wanted); rejecting only, never approving; the same people as for single decisions; at most 20 ads at a time, after a confirmation page.

**Decision:**
- `POST /admin/v1/listings/reject` and `/admin/v1/wanted/reject` with the ads, one reason and one note.
- **Every ad is decided on its own**, with the code of the single rejection: state check, not one's own ad, one audit entry and one notice for each. The answer names each ad with its result. One that cannot be rejected does not stop the others.
- After an unexpected failure the remaining ads are left alone (`admin.not_completed`). A browser that goes away stops the work between two ads, not in the middle of one.
- **Limit:** `Admin:BulkLimit` (20, at most 50). The queues return it, so the portal shows the same number.
- **Portal:** tick boxes in the queues, then a page with the ads, the reason and a confirmation. The first step changes nothing.

**Alternatives:** approving together (rejected by the owner: ads could go online without anybody opening them); removing all ads of an account and closing report cases together (not chosen); one transaction for all (rejected: one changed ad would undo the rest, and the audit log takes one entry for each transaction); the portal calling the single endpoint 20 times (rejected: the limit would only be in the portal).

**Consequences:** the confirmation is a statement by the person; nothing checks that the ads were opened. The gap between a decision and its audit entry (K-136) is the same as for single decisions.
