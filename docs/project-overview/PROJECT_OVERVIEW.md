# Project Overview — ShweEain

**What:** a mobile-first room and shared-accommodation marketplace for the Myanmar community in Singapore (ရွှေအိမ်).
**Why:** the current community channel (ShweRooms) keeps room details in free text, which makes accurate search, MRT filtering and freshness hard to achieve. ShweEain structures every searchable attribute and makes posting and reposting effortless.
**Who:** tenants, roommates, owners, authorised tenants, agents, and moderators and admins.
**How:** Flutter app (iOS and Android), Next.js website, React admin. .NET 10 modular services with PostgreSQL/PostGIS and Keycloak.

```mermaid
flowchart LR
  T[Tenant / Guest] -->|search, save, alert, chat| APP[ShweEain Mobile / Web]
  A[Advertiser] -->|post, repost, manage| APP
  APP --> GW[API Gateway]
  GW --> SVC[Listing · Search · Location · Media · Messaging · Notification · Moderation · AI]
  M[Moderator / Admin] --> ADM[Admin Portal] --> GW
```

Current phase: **00 — awaiting approval.** See `docs/implementation/IMPLEMENTATION_STATUS.md`.
