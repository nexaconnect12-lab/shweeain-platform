# CLAUDE.md — ShweEain Development Instructions

These instructions are mandatory for every Claude Code session in this repository.
Also read `AGENTS.md` (tool-independent guidance). It is **not** loaded automatically — read it explicitly.

## 1. Session start checklist (always, in order)

1. Read this file and `AGENTS.md`.
2. Read `docs/agreement/PROJECT_AGREEMENT.md` (the governing agreement).
3. Read `docs/implementation/IMPLEMENTATION_STATUS.md`.
4. Read `docs/implementation/SESSION_HANDOVER.md`.
5. Run `git status` and `git branch --show-current`. Preserve all existing user changes.
6. Identify the **current approved phase** (status file). Work only on that phase.
7. Read relevant ADRs in `docs/decisions/` (`ADR_INDEX.md`).
8. List unfinished tasks and blockers before writing code.

## 2. Working rules

- Inspect existing source code before modifying it. Follow established naming conventions.
- Root .NET namespace: `ShweEain`. Follow DDD + Clean Architecture (Domain → Application → Infrastructure → Api).
- Implement **one approved phase at a time**. Do not start the next phase without owner approval.
- Preserve working functionality. No unnecessary refactoring. No unrelated changes.
- Search and Discovery is the highest-priority bounded context; all searchable attributes must be structured fields.
- Unknown values are never treated as zero/false. Prices always carry a pricing basis.
- Write or update automated tests for every change; run relevant tests before declaring a task done.
- Report failed or un-runnable tests accurately. Never claim a performance target without evidence.
- Do not create empty projects or placeholder services without a defined purpose.
- Configuration (lifecycle days, cooldowns, limits, domains) comes from configuration, never hardcoded.

## 3. Documentation duties (end of every session)

Update, as applicable: `IMPLEMENTATION_STATUS.md`, `SESSION_HANDOVER.md`, `REQUIREMENTS_TRACEABILITY_MATRIX.md`,
`KNOWN_ISSUES.md`, `ADR_INDEX.md` (+ new ADR files), `CHANGELOG.md`, and the architecture/API/database/UI docs touched.
Documentation must reflect **actual** status. Never mark untested work as complete.

## 4. Safety rules (non-negotiable)

- Never commit secrets, passwords, API keys, tokens or production credentials. Use `.env.example` with placeholders only.
- Never perform destructive operations (file deletion, `git reset --hard`, force-push, DB drops/truncates) without explicit owner authorization.
- Never push, merge or force-push without authorization. Use feature branches (`feature/...`).
- Never deploy to production, create cloud infrastructure, or incur external costs without approval.
- Never import competitor advertisements or real personal data. Use synthetic or authorized test data.
- Do not install system dependencies automatically; record missing ones in `KNOWN_ISSUES.md`.

## 5. Definition of Done

See section 35 of the project agreement. A phase is not complete while required tests cannot run or acceptance criteria are unmet.

## 6. Specialized agents

Project-level agents live in `.claude/agents/` (13 agents, created in Phase 02). Run `pwsh ./scripts/check-repo.ps1` before reporting work done; see `CONTRIBUTING.md`.
Delegate search design to the Search Architect, schema work to the Database Engineer, reviews to the Code Reviewer and Security Reviewer.
