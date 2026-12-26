# ADR-0028 One small server for the mobile beta
Status: **Proposed** (built and tried on a development computer 2026-12-26; the owner rents the server later)

**Context:** Testers need a server the app can reach over https. The owner wants it prepared now and paid for later (2026-12-26). DEPLOYMENT_ARCHITECTURE §3 option A names managed PostgreSQL and object storage, which cost more than a beta needs.

**Decision:**
- One VM in Singapore with Docker Compose (`infrastructure/server`), database and photos included. For the beta only: production still needs D-16 and D-21.
- **Caddy** is the only container with public ports. It fetches the certificates itself. Public: the gateway, the members' realm, the website and the staff portal. The administration console and the master realm answer 404; staff are added with a script inside the container.
- **Client addresses:** services believe `X-Forwarded-For` only from networks in `Proxy:TrustedNetworks`, and only its last entry. Without the setting nothing changes. `/0` networks are refused at start.
- **Https stays required** where the services insist on it (Keycloak administration, photo store): they go through Caddy on a port that is not published. Only the export call to Search.Api uses http, inside the container network.
- **Secrets** are generated on the server and never shown. A staff role is given only after the person has set up one-time codes (K-138).
- AI help is off and the website is closed to search engines.
- **Provider (owner, 2026-12-26):** DigitalOcean, 4 GB, Singapore. OVHcloud was chosen first but had no server left in Singapore. The owner's own computer at home or in the office does not serve testers; it keeps the second copy of the backups and fetches it itself (`scripts/backup/fetch-backups.sh`) with a key that can only read finished sets.

**Consequences:**
- One machine: when it is down, everything is. `check-server.sh` writes an e-mail about problems; the whole server being down needs a check from outside (K-196).
- The one server holds all data: nightly encrypted backups must be copied elsewhere.
- IPv4 only, because Docker hides IPv6 visitors behind one address.
- Images are built on the server from the repository, not promoted from CI as DEPLOYMENT_ARCHITECTURE §4 plans for production.
