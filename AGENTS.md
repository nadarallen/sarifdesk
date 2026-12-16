# AGENTS.md — sarifdesk

Category: **DotNet** · Path: `DotNet/sarifdesk` · Created: 2026-12-16

This project follows the global delegation-first workflow in `~/.claude/CLAUDE.md`. Generic role
definitions live in `~/.claude/agents/`. Put a role in `.claude/agents/<role>.md` in this repo only
when the project needs a project-specific version of it. This file adds the project-specific rules below.

## Start of every session
1. Read `docs/progress/TASKS.md`: the Handoff section and the board.
2. Read `docs/REQUIREMENTS.md` if the task touches scope.
3. Plan the work, delegate it (section 4 of the global protocol), integrate the results, then update TASKS.md.

## Commands
- Setup: `dotnet restore`
- Test: `dotnet test`
- Run: _fill in once the project has a runnable entry point_

## Module ownership
The architect fills this table in at the first architecture task. Two writers never own the same path.

| Path | Owner role |
|---|---|
| `docs/progress/`, `docs/REQUIREMENTS.md`, `docs/PROJECT_BRIEF.md`, `AGENTS.md` | coordinator |
| `docs/ARCHITECTURE.md`, `docs/API_CONTRACTS.md`, `docs/decisions/` | architect |
| _(source paths go here)_ | _(role)_ |

## Project rules
- Never commit secrets. Credentials come from the environment or a secret store.
- Worktree children branch from the last commit, so commit before you spawn writers.
