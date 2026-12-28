# Tasks & Project State — sarifdesk

_Owner: coordinator. Read this first in every session. Detail goes in linked files; keep this one short._

## Handoff
- **Goal right now:** close M4 on branch `t3/sarifdesk-m3` (stacked on draft PR #2). Everything except M4-05, which is the user's, is built and reviewed.
- **State:** M1 is on main. M2 (`t3/sarifdesk-m2`) is draft PR #2. `t3/sarifdesk-m3` is pushed up to `a45269f`; later commits are local only.
- **Last verified state (2026-12-28), at `e826902`:**
  - `dotnet build -warnaserror` clean, 114 core and 187 web tests pass, format clean.
  - Performance: `docs/progress/reviews/m4-performance.md`. NFR-004 is not confirmed on a GitHub runner.
  - Final QA: `docs/progress/reviews/final-qa.md`, PASS, no findings. FR-009 stays partly met until M4-05.
  - **UNVERIFIED:** the CI workflow on GitHub (no pull request for this branch).
- **Next action:** the user writes M4-05 (`ruleId` filter) and confirms they can explain the code using LEARNING.md; then M4 can close.
- **Follow-ups:**
  - Run comparison takes about 1.1 s right after big uploads, until PostgreSQL refreshes its statistics (0.18 s after `ANALYZE`). Minor, not fixed.
  - Architect: `docs/ARCHITECTURE.md` §5.4, §6 and §7 are out of date after the QA fix-up (duplicate rule, failed scans, same-tool merge, non-unique `runs` content index, failed-auth limit). `docs/API_CONTRACTS.md` §1 and §3a are current.
  - The failed-auth limit counts a failure when the response is known, so a parallel burst already in flight is not stopped; clients behind one proxy share an address.
  - The `?ruleId=` filter is the user's M4-05 and was not written.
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
| M3 | Blazor dashboard (M3-01..04) | implementation (Antigravity) | per plan | done | t3/sarifdesk-m3 (stacked on M2), QA PASS |
| M4 | Demo, README, LEARNING.md, final QA (M4-01..07) | implementation; M4-05 user | per plan | in progress | M4-01..04 and M4-07 done, final QA PASS; M4-05 user; M4-06 skipped (D3 default) |

Status values: todo · in progress · review · done · blocked · pending user approval

## Integration notes
- Consumes SARIF from any tool. websec-audit's SARIF (its T6.3) is not built yet; until then use the hand-written fixtures in `tests/fixtures/sarif/` (M1-01).
- Optional producer for hookbastion (`~/Projects/DotNet/hookbastion`), stretch task M4-06, only after hookbastion M3.

## Done
| ID | Task | Result |
|---|---|---|
| T-002 | Research + critique | picks approved by the user 2026-12-16 |
