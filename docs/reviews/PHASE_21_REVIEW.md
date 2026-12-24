# Phase 21 Review — Security hardening

Date: 2026-12-24 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), on the uncommitted changes. Neither ran the full test suites; the results below are from the main session after the fixes.

## Fixed

| ID | Finding | Fix |
|---|---|---|
| SR-H1 | A stolen staff password could set up a one-time code through the app client and then open the portal | Same refusal in the realm's browser and post-broker flows. Reproduced first, then closed (`KeycloakTests`, also with a session from before the role) |
| SR-H2 | "Forgot password" with a staff mailbox replaced password and code | Own reset flow: staff refused, codes never touched |
| CR-H1 | Search.Indexer could not start on an existing broker: its old retry queues (`.retry.<n>ms`) were not replaced | Old queues are recognised by their arguments; test covers every retry queue |
| CR-M4 / SR-L2 | A retry queue with messages blocked its service until deleted by hand; current queues could be deleted | The script waits for them to drain and never touches current queues |
| CR-M1 / SR-L5 | Search.Api could join a listing's postal code to its exact point | No right on that column |
| CR-M2 | A test moved every listing of the shared test database | It restores the original rows |
| SR-M1 | The limit on back-channel logout could leave suspended staff signed in | No limit on that route |
| SR-L1 | An unencrypted key file in the key ring was accepted | It stops the start-up outside Development |

## Open

SR-M2: K-156 · SR-M3: K-155 · SR-L6: K-158 · CR-L3, CR-L4: K-154 · portal against real Keycloak: K-157.
Accepted as is: broker passwords on `rabbitmqctl` command lines inside the container (SR-L3); flooding of the portal sign-in, limited by keeping the portal off the public network (SR-L4); http for the local back-channel URL (SR-L7); the test's use of Keycloak's default look-ahead of one code (CR-L1); fixed database name in the init scripts (CR-L5).

## Results

.NET 984/984 (build 0 warnings); Flutter 301/301; portal Vitest 96/96 and Playwright 37/37. CI not run (K-08). The local stack has not been upgraded or run with these changes (K-100).
