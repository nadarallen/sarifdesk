# AGENTS.md — sarifdesk

Category: **DotNet** · Path: `~/Projects/DotNet/sarifdesk` · Created: 2026-12-16

This repo is **sarifdesk**, a SARIF findings-triage service (ASP.NET Core 10, EF Core 10, Blazor).
Claude owns planning, architecture and review; **Google Antigravity writes all code and unit tests**.
The plan is binding: if you think it is wrong, stop and write the question into
`docs/progress/TASKS.md` (Handoff → Blockers) instead of improvising.

For Claude sessions this project also follows the global delegation-first workflow in
`~/.claude/CLAUDE.md`; this file wins where they conflict.

## 1. Read first, in this order
1. `docs/progress/TASKS.md` (current state, blockers, open decisions)
2. `docs/plans/IMPLEMENTATION_PLAN.md` (the ordered task list: your work queue)
3. `docs/ARCHITECTURE.md` and `docs/API_CONTRACTS.md` (layout, data model, security model, contracts)
4. `docs/REQUIREMENTS.md` (stable IDs FR-, NFR-, SEC-; never drop or renumber one)
5. `docs/decisions/0001-stack-and-scope.md`
6. The existing code under `src/` and `tests/` before changing it.

## 2. How to work
- **One milestone per delegation.** Do the milestone you were briefed for (M0 → M4), task by task in
  the plan's order. **STOP at the end of that milestone. Do not start the next one**, even if you have
  time left. Report and wait.
- For every task:
  1. Write the tests named in the task (tests first where practical), then the code.
  2. Run the task's acceptance command (`A-NET`, `A-MIG` or `A-DEMO`, defined at the top of the plan).
     The base one is: `dotnet build -warnaserror && dotnet test && dotnet format --verify-no-changes`.
  3. Only when it passes and the task's definition of done holds, tick its checkbox `[x]` in
     `docs/plans/IMPLEMENTATION_PLAN.md` and update the board in `docs/progress/TASKS.md`.
  4. **Exactly one commit per task**: `type(scope): <TASK-ID> <summary>`, for example
     `feat(ingest): M2-04 add SARIF ingest endpoint`. **Never push.** Never create remote repositories,
     tags, releases or pull requests.
- Every change ships with tests. Never delete, skip or weaken an existing test to make the suite pass;
  fix the code, or record why the test was wrong in the commit message.
- Do not mark anything done that you did not run. Write **UNVERIFIED** for anything you could not run.
- Never edit files outside the task's listed files without saying so in the report. Never touch
  `docs/decisions/`, `docs/REQUIREMENTS.md`, `docs/ARCHITECTURE.md` or `docs/API_CONTRACTS.md`; if a
  contract looks wrong, stop and record it as a blocker.
- Task M4-05 belongs to **the user**. Do not write it.
- Open decisions (D1–D4 in the plan) are the user's. Use the documented default and never pick another option yourself.

## 3. Hard rules (never break these)
- **No secrets in the repo**: not in code, `appsettings*.json`, fixtures, tests, logs, test output,
  commit messages or screenshots. Connection strings and keys come from environment variables or
  `dotnet user-secrets`. `.env.example` holds names with empty values only. `.env` is git-ignored.
- **SARIF is untrusted input.** Keep every cap in `docs/ARCHITECTURE.md` §5.2. Never use
  `MarkupString`, `Html.Raw`, a markdown renderer, or `href` built from SARIF data except through
  `SafeLink`. Never resolve, open or fetch an `artifactLocation.uri` or any URL from a SARIF file.
- **Never log** API keys, `Authorization` headers, cookies or raw SARIF bodies. Log key IDs only.
- **Free tier only.** No paid service, no cloud deployment, no service that needs a card. GitHub
  Actions on a public repo and local Docker only.
- **Tests never use the internet.** Integration tests use Testcontainers Postgres; external HTTP is
  faked with an `HttpMessageHandler`.
- **Fixtures are fictional and hand-written.** Never commit real scan output of real systems, the
  user's personal data, or absolute paths from the user's machine.
- Never add, upgrade or remove a dependency outside §5. Need one? Stop and ask (Blockers).
- Never commit generated output (`bin/`, `obj/`, `TestResults/`, coverage files, `.env`).

## 4. Environment
- .NET SDK **10.0.405** or a later 10.0 feature band (`global.json`). It is **not installed** on the
  dev machine yet; installing it needs the user's approval (TASKS.md blocker).
- Docker is required for integration tests and the demo (`docker compose up -d --build --wait`).
- Commands: setup `dotnet restore && dotnet tool restore`; test `dotnet test`; unit only
  `dotnet test tests/SarifDesk.Core.Tests`; run `dotnet run --project src/SarifDesk.Web`
  (needs `ConnectionStrings__SarifDesk`); admin `dotnet run --project src/SarifDesk.Web -- keys create --name dev --scope read,triage`.

## 5. Allowed dependencies (exact versions live in `Directory.Packages.props`)
Production:
- .NET 10 shared frameworks: `Microsoft.NETCore.App`, `Microsoft.AspNetCore.App` (in-box; no package reference)
- `Microsoft.AspNetCore.OpenApi` 10.0.16
- `Microsoft.EntityFrameworkCore` 10.0.16, `Microsoft.EntityFrameworkCore.Design` 10.0.16 (`PrivateAssets=all`)
- `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4
- `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` 10.0.16
- `OpenTelemetry.Extensions.Hosting` 1.22.0, `OpenTelemetry.Instrumentation.AspNetCore` 1.21.0, `OpenTelemetry.Exporter.OpenTelemetryProtocol` 1.22.0
Test only:
- `xunit.v3` 4.0.4, `xunit.runner.visualstudio` 4.0.2, `Microsoft.NET.Test.Sdk` 18.13.0
- `Microsoft.AspNetCore.Mvc.Testing` 10.0.16, `Testcontainers.PostgreSql` 4.17.0
- `Microsoft.Extensions.TimeProvider.Testing` 10.11.1, `coverlet.collector` 10.1.1
Tools: `dotnet-ef` 10.0.16 (local tool manifest).
Container images: `mcr.microsoft.com/dotnet/sdk:10.0`, `mcr.microsoft.com/dotnet/aspnet:10.0`, `postgres:17-alpine`, `jaegertracing/jaeger:2.23.0` (optional profile).
CI actions: `actions/checkout@v4`, `actions/setup-dotnet@v4`, `actions/upload-artifact@v4`.
**Not allowed** (see ARCHITECTURE §2 for why): FluentAssertions, Moq, NSubstitute, FluentValidation,
Serilog, MediatR, AutoMapper, Swashbuckle, any markdown, HTML-sanitiser, chart or JSON-schema library.

## 6. Module ownership
| Path | Owner role |
|---|---|
| `docs/progress/`, `docs/REQUIREMENTS.md`, `docs/PROJECT_BRIEF.md`, `AGENTS.md` | coordinator (Antigravity may tick plan checkboxes and update the TASKS.md board and Handoff) |
| `docs/ARCHITECTURE.md`, `docs/API_CONTRACTS.md`, `docs/decisions/`, `docs/plans/` | architect |
| `src/`, `tests/`, `Dockerfile`, `docker-compose.yml`, `.github/`, root build files, `README.md`, `LICENSE`, `docs/LEARNING.md`, `docs/screenshots/` | implementation (Antigravity), one milestone worktree at a time |
| M4-05 files (listed in the plan) | the user |
| `docs/progress/reviews/` | qa-reviewer |

## 7. When you finish a milestone
Update the Handoff section of `docs/progress/TASKS.md` (last verified state with the commands you ran
and their results, next action, blockers). Then **stop** and report in this format (≤ 40 lines):
```
STATUS: done | partial | blocked
SUMMARY: <2-3 lines>
CHANGES: <commit hash — task ID — summary>, one per line
VERIFICATION: <command → result>; UNVERIFIED: <items>
DETAILS: <path> | none
DECISIONS NEEDED: <questions> | none
RISKS / FOLLOW-UPS: <≤5 bullets>
```
The coordinator then runs the independent review named in the milestone's exit gate.
