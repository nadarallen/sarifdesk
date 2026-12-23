# Tasks & Project State — sarifdesk

_Owner: coordinator. Read this first in every session. Detail goes in linked files; keep this one short._

## Handoff
- **Goal right now:** M2 (persistence, auth, API) on branch `t3/sarifdesk-m2`; M2-01..04 done.
- **State:** M1 complete on branch `t3/m1-sarif-core` (pushed to origin, **not merged into main**: merging needs the user's OK). M1-01..M1-06 plus research fixes (malformed-input mapping, duplicate keys, real-tool fixtures, "requires login" fingerprints) and QA fixes. QA gate: PASS (`docs/progress/reviews/m1-qa.md`, 2026-12-23).
- **Last verified state (2026-12-23, e060ecf):**
  - `dotnet build -warnaserror` -> 0 warnings, 0 errors
  - `dotnet test` -> `SarifDesk.Core.Tests` 109/109, `SarifDesk.Web.Tests` 6/6
  - `dotnet format --verify-no-changes` -> exit 0
  - Core coverage: line 90.4 %, branch 85.3 %
  - gitleaks on the branch: no leaks
  - **UNVERIFIED:** remote CI on this branch (CI runs on main/PRs).
- **Next action:** user decides on merging M1 into main; then brief Antigravity for M2 only.
- **Follow-ups:**
  - M2-04 choices to confirm: all runs of one upload are stored in one transaction (all or nothing), with the per-(project, tool) locks taken in sorted order; an upload with zero runs is 400 `malformed-sarif`.
  - Contract question (architect): two SARIF runs of the same tool in one log (for example a CodeQL language matrix) are applied one after the other per §5.4, so the second marks the first one's findings `Fixed`.
  - `ci.yml` uses mutable action tags (`@v4`); semgrep flags them. Pin to SHAs and move to checkout@v7 / setup-dotnet@v6 / upload-artifact@v7 (research rec 9) as a separate CI task.
  - §5.3 v1 encoding lets values containing newlines collide (architect, v2).
  - Research recs deferred: rec 7 (rule resolution by `rule.id` and prefix, needs §5.1 edit); subset limits: `tool.extensions` rules, `messageStrings`, configuration overrides are not read.
- **Blockers:**
  1. RESOLVED: .NET 10 SDK 10.0.405 installed user-locally in ~/.dotnet (user approved D1, 2026-12-16).
  2. ADR 0001 is Proposed; needs the user's approval (plan D4).
  3. RESOLVED (2026-12-23): Docker bridge networking failed until a reboot (no `veth` module for the old kernel). After the reboot the integration tests run on Testcontainers as planned.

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
| M1 | SARIF core (M1-01..06) | implementation (Antigravity) | per plan | done | t3/m1-sarif-core, QA PASS |
| M2 | Persistence, auth, API (M2-01..05) | implementation (Claude Code; Antigravity quota exhausted) | per plan | in progress | t3/sarifdesk-m2: M2-01..04 done |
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
