# Tasks & Project State — sarifdesk

_Owner: coordinator. Read this first in every session. Detail goes in linked files; keep this one short._

## Handoff
- **Goal right now:** M3 (Blazor dashboard) on branch `t3/sarifdesk-m3`, stacked on M2 (draft PR #2, not merged); M3-01 to M3-04 built, awaiting M3 review.
- **State:** M1 (`t3/m1-sarif-core`, QA PASS), M2 (`t3/sarifdesk-m2`, draft PR #2, not merged), and M3-01..04 (`t3/sarifdesk-m3`) are built.
- **Last verified state (2026-12-26, M3-04):**
  - `dotnet build --no-restore -m:1` -> 0 warnings, 0 errors
  - **UNVERIFIED:** `dotnet test`, `dotnet format --verify-no-changes` (no Docker / sandboxed).
- **Next action:** M3 QA review (`docs/progress/reviews/m3-qa.md`) and M3 exit gate. STOP before M4.
- **Follow-ups:**
  - Architect: `docs/ARCHITECTURE.md` §5.4, §6 and §7 are out of date after the QA fix-up (duplicate rule, failed scans, same-tool merge, non-unique `runs` content index, failed-auth limit). `docs/API_CONTRACTS.md` §1 and §3a are current.
  - The failed-auth limit counts a failure when the response is known, so a parallel burst already in flight is not stopped; clients behind one proxy share an address.
  - `seed-demo` (FR-012) is M4-01; the `?ruleId=` filter is the user's M4-05 and was not written.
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
| M2 | Persistence, auth, API (M2-01..05) | implementation (Claude Code; Antigravity quota exhausted) | per plan | review | t3/sarifdesk-m2: M2 built, awaiting QA |
| M3 | Blazor dashboard (M3-01..04) | implementation (Antigravity) | per plan | review | t3/sarifdesk-m3 (stacked on M2): M3-01..04 built |
| M4 | Demo, README, LEARNING.md, final QA (M4-01..07) | implementation; M4-05 user | per plan | todo | — |

Status values: todo · in progress · review · done · blocked · pending user approval

## Integration notes
- Consumes SARIF from any tool. websec-audit's SARIF (its T6.3) is not built yet; until then use the hand-written fixtures in `tests/fixtures/sarif/` (M1-01).
- Optional producer for hookbastion (`~/Projects/DotNet/hookbastion`), stretch task M4-06, only after hookbastion M3.

## Done
| ID | Task | Result |
|---|---|---|
| T-002 | Research + critique | picks approved by the user 2026-12-16 |
