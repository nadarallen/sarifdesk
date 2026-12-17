# Tasks & Project State — sarifdesk

_Owner: coordinator. Read this first in every session. Detail goes in linked files; keep this one short._

## Handoff
- **Goal right now:** M1 (SARIF core) via Antigravity.
- **State:** **M0 done, merged to main, pushed, CI green** (2026-12-17). Solution skeleton, host baseline (problem details, security headers, OpenTelemetry, TimeProvider, Kestrel config), CI workflow, MIT licence, README stub, `.env.example`, and `.dockerignore` are committed. Stopped at M0 exit gate as instructed.
- **Last verified state:**
  - `dotnet --version` -> `10.0.405`
  - `dotnet build -m:2 -warnaserror` -> succeeded (0 warnings, 0 errors)
  - `dotnet test -m:2` -> passed (`SarifDesk.Core.Tests` 1/1, `SarifDesk.Web.Tests` 6/6)
  - `dotnet format --verify-no-changes` -> passed (exit 0)
  - `dotnet test -m:2 --no-build --collect:"XPlat Code Coverage"` -> passed, Cobertura XML produced under `tests/*/TestResults/`
  - `dotnet list package --vulnerable --include-transitive` -> 0 vulnerable packages across all 5 projects
  - `curl -isS http://127.0.0.1:5088/health/live` -> HTTP 200 `Healthy` with CSP, `nosniff`, `no-referrer`, and no `Server` header
  - **UNVERIFIED:** `.github/workflows/ci.yml` YAML parse (`PyYAML` not installed), `actionlint` (not installed), and remote CI execution (not pushed).
- **Next action:** brief Antigravity for M1 only.
- **Blockers:**
  1. RESOLVED: .NET 10 SDK 10.0.405 installed user-locally in ~/.dotnet (user approved D1, 2026-12-16).
  2. User go-ahead on timing (plan D2): the critique recommends finishing the earlier projects first.
  3. ADR 0001 is Proposed; needs the user's approval (plan D4).

## HOLD (2026-12-17)
Antigravity quota exhausted mid-M1 (five-hour 0%, resets about 4h after 2026-12-17; weekly 8%, resets 2026-12-22). Branch `t3/m1-sarif-core` holds M1-01..M1-03 commits (unverified, not merged) plus uncommitted M1-04 work. Resume: re-brief Antigravity to continue M1 from M1-04 on that branch (verify M1-01..03 first), then QA review, merge, push. M2-M4 not started.

## Open decisions
See `docs/plans/IMPLEMENTATION_PLAN.md` → Open decisions (D1 SDK install, D2 start date, D3 hookbastion stretch, D4 ADR 0001).

## Board
| ID | Task | Owner role | Owned paths | Status | Branch / result |
|---|---|---|---|---|---|
| T-001 | Requirements and brief | architect (for coordinator) | docs/REQUIREMENTS.md, docs/PROJECT_BRIEF.md | done | uncommitted |
| T-002 | Research the stack options | researcher → critic | job repo `docs/research/mobile-dotnet-project-ideas*.md` | done | 2026-12-16 |
| T-003 | Architecture, contracts, ADR 0001, plan, AGENTS.md | architect | docs/ARCHITECTURE.md, docs/API_CONTRACTS.md, docs/decisions/, docs/plans/, AGENTS.md | done (ADR Proposed) | uncommitted |
| T-004 | User approvals D1, D2, D4 | user | — | pending user approval | — |
| M0 | Skeleton, host baseline, CI (M0-01..03) | implementation (Antigravity) | per plan | done | merged to main, CI green |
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
