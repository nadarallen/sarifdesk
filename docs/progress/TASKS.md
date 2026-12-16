# Tasks & Project State — sarifdesk

_Owner: coordinator. Read this first in every session. Detail goes in linked files; keep this one short._

## Handoff
- **Goal right now:** Start M0 (solution skeleton, host baseline, CI) through Google Antigravity once the blockers below are cleared.
- **State:** **planning complete, no code yet** (2026-12-16). Brief, requirements, architecture, API contracts, ADR 0001 (Proposed) and the M0–M4 plan are written. Nothing built or run; no `.sln`/`.slnx` exists.
- **Last verified state:** scaffold commit `13f1b62`; planning docs written by the architect 2026-12-16, not yet committed.
- **Next action:** coordinator commits the planning docs, gets the user's answers to D1/D2/D4, then briefs Antigravity with **M0 only** (`docs/plans/IMPLEMENTATION_PLAN.md`): "STOP after M0, do not start M1, do not push."
- **Blockers:**
  1. **.NET SDK is NOT installed** on this machine (`which dotnet` → not found, 2026-12-16). Installing .NET 10 SDK 10.0.405+ needs the user's approval (plan D1).
  2. User go-ahead on timing (plan D2): the critique recommends finishing the earlier projects first.
  3. ADR 0001 is Proposed; needs the user's approval (plan D4).

## Open decisions
See `docs/plans/IMPLEMENTATION_PLAN.md` → Open decisions (D1 SDK install, D2 start date, D3 hookbastion stretch, D4 ADR 0001).

## Board
| ID | Task | Owner role | Owned paths | Status | Branch / result |
|---|---|---|---|---|---|
| T-001 | Requirements and brief | architect (for coordinator) | docs/REQUIREMENTS.md, docs/PROJECT_BRIEF.md | done | uncommitted |
| T-002 | Research the stack options | researcher → critic | job repo `docs/research/mobile-dotnet-project-ideas*.md` | done | 2026-12-16 |
| T-003 | Architecture, contracts, ADR 0001, plan, AGENTS.md | architect | docs/ARCHITECTURE.md, docs/API_CONTRACTS.md, docs/decisions/, docs/plans/, AGENTS.md | done (ADR Proposed) | uncommitted |
| T-004 | User approvals D1, D2, D4 | user | — | pending user approval | — |
| M0 | Skeleton, host baseline, CI (M0-01..03) | implementation (Antigravity) | per plan | blocked (T-004) | — |
| M1 | SARIF core (M1-01..06) | implementation (Antigravity) | per plan | todo | — |
| M2 | Persistence, auth, API (M2-01..05) | implementation (Antigravity) | per plan | todo | — |
| M3 | Blazor dashboard (M3-01..04) | implementation (Antigravity) | per plan | todo | — |
| M4 | Demo, README, LEARNING.md, final QA (M4-01..07) | implementation; M4-05 user | per plan | todo | — |

Status values: todo · in progress · review · done · blocked · pending user approval

## Integration notes
- Consumes SARIF from any tool. websec-audit's SARIF (its T6.3) is not built yet; until then use the hand-written fixtures in `tests/fixtures/sarif/` (M1-01).
- Optional producer for hookbastion (`~/Projects/DotNet/hookbastion`), stretch task M4-06, only after hookbastion M3.

## Done
| ID | Task | Result |
|---|---|---|
| T-002 | Research + critique | picks approved by the user 2026-12-16 |
