# 0001 — Stack, hosting shape and v1 scope

- **Status:** Proposed
- **Date:** 2026-12-16
- **Deciders:** user (approval), coordinator, architect
- **Requirements:** FR-001..015, NFR-001..010, SEC-001..014
- **Evidence:** `job-agent repo (private) docs/research/mobile-dotnet-project-ideas.md` §3.3, `job-agent repo (private) docs/research/mobile-dotnet-project-ideas-critique.md` §4–§6 (binding where they differ)

## Context
The user approved sarifdesk as their first C#/.NET portfolio repo on 2026-12-16. It must show the
junior .NET checklist (ASP.NET Core Web API, EF Core, SQL, tests, Docker, CI), stay explainable by
a C# newcomer, be built by Antigravity in about 2–3 weeks, cost nothing, and treat SARIF
uploads as untrusted. The critique cut scope to about five features and one auth scheme.

## Options considered
Scores 1 (poor) to 5 (best), one-line justification each.

| Option | Security | Cost | Complexity | Scalability | Maintainability | Effort | Notes |
|---|---|---|---|---|---|---|---|
| **A. One ASP.NET Core host: minimal API + Blazor static SSR + EF Core/Postgres** | 5: no circuits or JS; Razor encoding; strict CSP works | 5: free, one container + Postgres | 4: one process, one auth stack per surface | 3: stateless, scales horizontally behind a proxy; enough for a demo | 5: one codebase, shared services | 4: ~15 days | chosen |
| B. Same as A but Blazor Interactive Server | 4: SignalR circuit adds a surface; CSP needs `connect-src` for websockets | 5: free | 3: circuit lifetime, reconnects, prerender double-render | 2: sticky sessions, memory per user | 4: more concepts to explain | 3: +2 days | richer UI, not needed for read-only pages |
| C. API + separate React SPA | 3: token storage in browser, CORS | 5: free | 2: two builds, two test stacks | 4: static SPA scales well | 3: two languages in one repo | 2: +4 days | dilutes the C# signal |
| D. A with SQLite instead of Postgres | 4: same | 5: no DB container | 5: simplest | 2: single writer, no `SKIP LOCKED`, no advisory locks | 4 | 5: −1 day | weaker "SQL + concurrency" story; Testcontainers not needed |

Auth sub-decision: API keys (hashed) for the API, cookie session established by presenting a key for
the dashboard (score: security 4, complexity 5) versus ASP.NET Core Identity + JWT (security 4,
complexity 2, effort +3 days). Keys win: one credential type, no password storage, no user table.

## Decision
Option A. One `SarifDesk.Web` host on .NET 10 LTS serving `/api/v1` minimal APIs and a read-only
Blazor Web App in static SSR mode, with `SarifDesk.Core` (pure logic) and `SarifDesk.Data`
(EF Core 10 + Npgsql + PostgreSQL 17). Hashed, scoped API keys for the API; cookie sessions created by
presenting a `read`/`triage` key for the dashboard. xUnit v3 + WebApplicationFactory + Testcontainers;
OpenTelemetry only (no Serilog). Packages pinned as in ARCHITECTURE §2, with no third-party
validation, mapping, assertion, mocking, markdown or chart libraries. v1 scope is the critique's cut:
ingest + fingerprint, lifecycle, run diff, triage via API, read-only dashboard. hookbastion
integration is a stretch task behind decision D3.

When to choose otherwise:
- Choose **B** if a later version adds in-dashboard triage editing with live updates and the user wants to learn interactive Blazor.
- Choose **D** if Docker is unavailable on the dev machine or in CI (it is available on both today).
- Choose **C** only if the user decides to target full-stack React + .NET roles specifically.

## Consequences
- Positive: smallest surface to explain; strict CSP without exceptions; one container plus Postgres for the demo; Postgres gives real concurrency features (advisory locks, unique indexes) to talk about.
- Negative / accepted risks: no interactive UI (filters reload the page); static SSR forms need antiforgery understood; .NET 10 minimal-API validation is new and may need an endpoint-filter fallback (UNVERIFIED until M2-03); package versions were read from nuget.org on 2026-12-16 but not yet restored or built (SDK not installed).
- Follow-up tasks: plan D1 (SDK install approval), M0-01..M4-07 in `docs/plans/IMPLEMENTATION_PLAN.md`.

## Rejected alternatives
- B: more moving parts than a read-only dashboard needs.
- C: a second language and build in a repo meant to fill the C# gap.
- D: loses the concurrency and SQL story the junior .NET postings ask for.
- Identity + JWT + RBAC: cut by the critique (§5) as scope creep.
