# Compliance Checklist — Initial (Phase 00)

**Not legal advice.** Every item marked ⚖ needs review by a Singapore-qualified lawyer before launch. Facts were collected on 2026-12-16 from official pages. Re-check them before each release.

| # | Area | Requirement / finding | Product impact | Source | Status |
|---|---|---|---|---|---|
| C-01 | HDB bedroom rental | Owner must live in the flat. HDB approval is needed before renting. **Minimum 6 months** per tenant per application. Maximum period 3 years (Singaporean/Malaysian tenants) or 2 years (other non-citizens). No short-term or tourist rental | HDB listings: minimum lease ≥ 6 months enforced. "Owner staying" required for HDB room rental. Declaration that HDB approval is obtained or will be obtained | hdb.gov.sg "Regulations for Renting Out Bedrooms" | ⚖ Pending |
| C-02 | Occupancy caps | Temporary relaxation for larger HDB flats and private homes **extended to 31 Dec 2028** (HDB/URA, Jan 2026). Private: 6 unrelated persons, or 8 if ≥ 90 m² and registered with URA | Occupancy validation uses rule data (ADR-0008). Exact HDB caps by flat type still to be confirmed | hdb.gov.sg HDB Pulse 15 Jan 2026. ura.gov.sg pr26-03 | ⚖ Pending (HDB caps per flat type) |
| C-03 | Private residential minimum stay | URA minimum stay period for private homes (short-term letting restricted) | Enforce minimum lease for private listings | ura.gov.sg "Renting Property" | ⚖ Pending (confirm current value) |
| C-04 | Unauthorised dormitories / overcrowding | Enforcement exists (e.g. URA pr24-29) | Bed-space listings checked against caps. Moderation flags | ura.gov.sg | ⚖ Pending |
| C-05 | Property agents (CEA) | Agents must be registered. Advertising rules apply (show CEA registration numbers) | Agent advertiser type requires a CEA registration number field and optional verification against the public register | cea.gov.sg | ⚖ Pending |
| C-06 | PDPA | Consent, purpose limitation, access and correction, retention, protection, breach notification, DPO appointment, Do-Not-Call rules for marketing | Privacy policy, consent records, data export and deletion, DPO contact | pdpc.gov.sg | ⚖ Pending (retention periods and deletion built, ADR-0019; the lawyer still has to confirm them, and the suspended-address code; data export built, ADR-0020; contact address missing, K-169) |
| C-07 | NRIC | PDPC advisory restricts collecting NRIC numbers | Do not collect NRIC in the MVP | pdpc.gov.sg | Design decision: no NRIC |
| C-08 | Consumer protection | Fair advertising, no misleading claims | AI must not invent facts. Badges must be accurate. Sponsored content labelled | CPFTA | ⚖ Pending (AI help built, off: ADR-0027. Before the key is added, the privacy notice must name Anthropic, USA, what is sent and that it is kept there up to 30 days, C-06) |
| C-09 | Online safety / scams | Scam awareness and reporting | Scam warnings, reporting, moderation SLA | — | Design |
| C-10 | App stores | Account deletion inside the app, privacy nutrition labels and data safety form, Sign in with Apple if other social logins are offered | FR-ACC-05, FR-ACC-02 | Apple and Google policies | Pending (deletion in the app and a web page built, ADR-0020; contact address K-169; re-check at Phase 23) |
| C-11 | Payments | No rental or deposit payments in the MVP | No payment service provider integration | Agreement | Decided |
| C-12 | Discrimination in roommate preferences | Only lawful, appropriate preferences | Preference fields reviewed by a lawyer | — | ⚖ Pending |
| C-13 | Transit and geodata licensing | LTA DataMall / OneMap / data.gov.sg terms | Attribution and licence compliance | `LOCATION_DATA_SOURCES.md`; notice in app and website | Built 2026-12-26; legal check open |
| C-14 | Trademark and domain | "TohEain" / "တို့အိမ်" (ADR-0030): owner searched IPOS 2026-12-26, nothing similar. toheain.com registered by the owner that day | Brand risk | ipos.gov.sg | Searched; lawyer before launch (D-02, D-03) |
