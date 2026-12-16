# Contributing to ShweEain

Applies to people and coding assistants. Read `CLAUDE.md` and `AGENTS.md` first; the governing agreement is `docs/agreement/PROJECT_AGREEMENT.md`.

## Phases

Work happens one approved phase at a time (`docs/implementation/IMPLEMENTATION_ROADMAP.md`). The current phase is in `docs/implementation/IMPLEMENTATION_STATUS.md`. Starting the next phase needs the owner's approval.

## Branches

| Branch | Use |
|---|---|
| `main` | Released or approved baseline. No direct commits |
| `feature/<topic>` | New work, e.g. `feature/shweeain-foundation`, `feature/search-core` |
| `fix/<topic>` | Defect fixes |

Pushes, merges and force-pushes need the owner's authorisation. `.claude/settings.json` makes Claude Code ask before them.

## Commits

[Conventional Commits](https://www.conventionalcommits.org/): `feat:`, `fix:`, `docs:`, `chore:`, `test:`, `refactor:`, `ci:`, `build:`, `perf:`. Optional scope with the bounded context, e.g. `feat(search): add multi-station filter`. Subject in the imperative, ≤ 72 characters; body explains why.

## Before you ask for review

- [ ] Change is within the current approved phase; no unrelated changes.
- [ ] Automated tests added or updated, and run; results reported as they ran.
- [ ] `pwsh ./scripts/check-repo.ps1` passes.
- [ ] No secrets, no real personal data, no competitor content.
- [ ] Configuration values (lifecycle days, cooldowns, limits, domains) come from configuration.
- [ ] Documentation updated (`CLAUDE.md` §3): status, handover, RTM, known issues, ADRs, changelog, design docs touched.
- [ ] Code Reviewer agent run; Security Reviewer agent run for auth, data, upload, messaging or infrastructure changes.

## Line endings and formatting

`.gitattributes` stores text with LF (PowerShell and `.sln` files use CRLF on checkout). `.editorconfig` defines indentation and C# naming. Format before committing.

## Project agents

`.claude/agents/` holds 13 role agents (project manager, solution architect, search architect, backend, mobile, UI/UX, database, web, security reviewer, QA, DevOps, documentation, code reviewer). Delegate search design to the Search Architect, schema work to the Database Engineer, and reviews to the Code Reviewer and Security Reviewer.
