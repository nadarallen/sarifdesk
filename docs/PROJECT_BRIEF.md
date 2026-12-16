# Project Brief — sarifdesk

_Owner: coordinator. Written by the architect on 2026-12-16 from the approved project set._
_Sources: `job-agent repo (private) docs/research/mobile-dotnet-project-ideas.md` §3.3 and its critique (`…-critique.md`, binding where they differ)._

- **Purpose:** a small, self-hosted service that ingests SARIF 2.1.0 reports from security scanners,
  fingerprints and de-duplicates findings across runs, tracks each finding's lifecycle
  (new, open, fixed, regressed) and triage state, diffs two runs, and shows a read-only Blazor
  dashboard. It is a portfolio and learning project: the user's first C# / .NET code.
- **Pitch (README first line):** "Drop your scanners' SARIF in, see what is new, what got fixed and
  what came back, without sending your findings to anyone."
- **Users and stakeholders:**
  - The user (owner) who must be able to explain every part of it
    in a junior backend interview.
  - Reviewers and recruiters who will run `docker compose up` and look at the dashboard for under 2 minutes.
  - Antigravity (writes code and tests), Claude (plans and reviews).
- **Deliverables:**
  1. ASP.NET Core 10 minimal-API service with an SARIF upload endpoint, findings and run-diff APIs.
  2. EF Core 10 + PostgreSQL persistence with migrations.
  3. A read-only Blazor (static SSR) dashboard: projects, findings with filters, finding detail, run diff, trend.
  4. Unit and integration tests (xUnit v3, WebApplicationFactory, Testcontainers), GitHub Actions CI.
  5. `docker compose up` demo with seeded fixture runs, README with screenshots/GIF, MIT licence.
  6. `docs/LEARNING.md`: a walkthrough of the C# and .NET concepts used, for interview preparation.
  7. Optional stretch: publish "findings changed" events to hookbastion (see ARCHITECTURE §9).
- **Stack:** .NET 10 LTS (C# 14), ASP.NET Core minimal APIs, Blazor Web App (static SSR), EF Core 10 +
  Npgsql + PostgreSQL 17, xUnit v3, Testcontainers, OpenTelemetry, Docker. Details in `docs/ARCHITECTURE.md`
  and ADR `docs/decisions/0001-stack-and-scope.md`.
- **Out of scope (v1):** ASP.NET Core Identity, JWT, user accounts, RBAC beyond three API-key scopes,
  assignments, an upload CLI or GitHub Action, full SARIF 2.1.0 coverage (only the documented subset),
  editing findings from the dashboard, markdown/HTML rendering of any SARIF text, cloud deployment,
  multi-tenancy, email.
- **Constraints:**
  - Effort: about 2–3 weeks of Antigravity time across M0–M4.
  - Free tier only: no paid service, no cloud deploy that needs a card. The demo is docker compose plus a recorded GIF.
  - SARIF input is untrusted (size, depth and content caps; no raw markup rendering).
  - Until websec-audit's SARIF output (its task T6.3) lands, inputs are hand-written fixtures shaped like
    Semgrep, Trivy and CodeQL output. A websec-audit fixture follows its documented mapping.
  - The .NET 10 SDK is not installed on the development machine yet; installing it needs the user's approval.
- **Prior art (README must answer "why not these?"):** DefectDojo (full vulnerability management,
  ingests SARIF) and GitHub code scanning (free for public repos, ingests SARIF). sarifdesk is a small,
  self-hosted learning project focused on run diffing and a readable codebase.
