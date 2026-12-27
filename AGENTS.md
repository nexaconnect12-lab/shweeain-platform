# AGENTS.md — Repository Guidance (tool-independent)

Applies to any coding assistant or human contributor.

## Project
TohEain (တို့အိမ်), working name ShweEain in code and settings (ADR-0030): accommodation and shared-room marketplace, Myanmar community in Singapore. Initial currency SGD, languages `en` and `my` (Myanmar Unicode), time zone `Asia/Singapore`.

## Source of truth
- Agreement: `docs/agreement/PROJECT_AGREEMENT.md`
- Status: `docs/implementation/IMPLEMENTATION_STATUS.md`
- Handover: `docs/implementation/SESSION_HANDOVER.md`
- Decisions: `docs/decisions/ADR_INDEX.md`

## Layout (target — see ADR-0006)
`apps/` (mobile Flutter, web Next.js, admin React) · `src/` (.NET Gateway, BuildingBlocks, Services) · `infrastructure/` · `docs/` · `tests/` · `scripts/` · `.github/workflows/`

## Conventions
- .NET: namespace `ShweEain.<Service>.<Layer>`; nullable enabled; warnings as errors in CI.
- Dart: `flutter_lints`; feature-first folders; Riverpod providers suffixed `Provider`.
- TypeScript: strict mode; ESLint + Prettier.
- Database: snake_case tables/columns; one schema per bounded context; migrations reviewed before apply.
- Commits: Conventional Commits (`feat:`, `fix:`, `docs:`, `chore:`, `test:`, `refactor:`).
- Branches: `feature/<topic>`, `fix/<topic>`; no direct commits to `main`.

## Guardrails
No secrets in Git. No destructive ops, pushes, merges or deployments without owner approval. Synthetic test data only.
