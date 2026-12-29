# Architecture — sarifdesk

_Owner: architect. Keep this in step with the accepted ADRs in `docs/decisions/`._
_Status: based on ADR 0001 (Proposed, 2026-12-16). The project set was approved by the user on 2026-12-16; the ADR's detailed choices still need the user's OK (see TASKS.md)._

## 1. Overview

One ASP.NET Core process hosts the JSON API and the Blazor dashboard. PostgreSQL stores projects,
runs, findings and occurrences. Scanners (or a person with `curl`) upload SARIF; the dashboard reads
the same database through the same application services.

```
 scanners / CI ──POST SARIF──▶ ┌──────────────── SarifDesk.Web (Kestrel :8080) ────────────────┐
 (Semgrep, Trivy,  Bearer key  │  /api/v1/*  minimal APIs ──▶ Application services (Core) ──▶ │──▶ PostgreSQL 17
  CodeQL, websec-audit)        │  /         Blazor static SSR pages ─┘        EF Core 10       │
 browser ──cookie session────▶ │  /health/*  /openapi/v1.json                                  │
                               │  [optional] NotificationWorker ──POST──▶ hookbastion (§9)      │
                               └────────────────────────── OTel (OTLP, optional) ──────────────┘
```

Data flow for an upload: authenticate key (scope `ingest`) → rate-limit → size cap → `SarifReader`
parses with a depth cap into the subset model → `Sanitizer` cleans strings → per SARIF run:
`Fingerprinter` → `IngestService` locks the (project, tool) pair, applies the lifecycle rules (§5.4),
writes run, findings and occurrences in one transaction → returns run summaries.

## 2. Stack (pinned)

Versions checked on nuget.org and the .NET release feed on 2026-12-16. Pin them in
`Directory.Packages.props` (Central Package Management). Upgrading a pin is its own task.

| Item | Version | Notes |
|---|---|---|
| .NET SDK | 10.0.405 (`global.json`, `rollForward: latestFeature`) | .NET 10 LTS, runtime 10.0.16, support to 2028-11-14 |
| Target framework | `net10.0`, C# 14 (default) | never `net8.0`/`net9.0` (out of support) |
| ASP.NET Core | 10.0.x (shared framework) | minimal APIs, Blazor Web App, rate limiting, problem details, antiforgery, cookie auth, Data Protection, OpenAPI document generation all in-box |
| Microsoft.AspNetCore.OpenApi | 10.0.16 | `/openapi/v1.json` |
| Microsoft.EntityFrameworkCore | 10.0.16 | |
| Microsoft.EntityFrameworkCore.Design | 10.0.16 | migrations, `PrivateAssets=all` |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.16 | `/health/ready` |
| OpenTelemetry.Extensions.Hosting | 1.22.0 | |
| OpenTelemetry.Instrumentation.AspNetCore | 1.21.0 | |
| OpenTelemetry.Exporter.OpenTelemetryProtocol | 1.22.0 | enabled only if `OTEL_EXPORTER_OTLP_ENDPOINT` set |
| dotnet-ef (local tool, `.config/dotnet-tools.json`) | 10.0.16 | |
| PostgreSQL | `postgres:17-alpine` | compose and Testcontainers |
| Tests: xunit.v3 / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 4.0.4 / 4.0.2 / 18.13.0 | |
| Tests: Microsoft.AspNetCore.Mvc.Testing | 10.0.16 | `WebApplicationFactory` |
| Tests: Testcontainers.PostgreSql | 4.17.0 | needs Docker |
| Tests: Microsoft.Extensions.TimeProvider.Testing | 10.11.1 | `FakeTimeProvider` |
| Tests: coverlet.collector | 10.1.1 | coverage in CI |

Deliberately not used (each is an interview talking point): FluentAssertions (commercial licence
since v8; use xUnit `Assert`), Moq/NSubstitute (hand-written fakes are enough), FluentValidation
(.NET 10 minimal-API validation plus small validators), Serilog (OTel + built-in `ILogger` instead),
MediatR/AutoMapper (unneeded indirection), a JSON-schema library (subset validation in code), a
markdown library (SEC-003), a chart library (hand-rendered SVG).

Blazor render mode: **static server-side rendering** (no interactive circuits). Filters are GET
forms bound with `[SupplyParameterFromQuery]`. Rationale in ADR 0001.

## 3. Project layout

```
sarifdesk/
├─ global.json  Directory.Build.props  Directory.Packages.props  SarifDesk.slnx  .editorconfig
├─ .config/dotnet-tools.json              # dotnet-ef
├─ src/
│  ├─ SarifDesk.Core/                     # pure domain, no EF, no ASP.NET
│  │  ├─ Sarif/        SarifReader.cs, SarifModels.cs, SarifLimits.cs, SarifParseException.cs
│  │  ├─ Text/         Sanitizer.cs
│  │  ├─ Findings/     Fingerprinter.cs, Lifecycle.cs, Enums.cs (FindingStatus, TriageState, Level)
│  │  └─ Keys/         ApiKeyFormat.cs (generate, parse, hash, constant-time verify), KeyScope.cs
│  ├─ SarifDesk.Data/                     # EF Core
│  │  ├─ SarifDeskDbContext.cs, Entities/*.cs, Configurations/*.cs
│  │  └─ Migrations/
│  └─ SarifDesk.Web/                      # host: API, dashboard, auth, CLI commands
│     ├─ Program.cs  (composition root; dispatches admin commands before building the web host)
│     ├─ Api/          ProjectsEndpoints.cs, RunsEndpoints.cs, FindingsEndpoints.cs, Dtos.cs, Problems.cs
│     ├─ Application/  IngestService.cs, FindingQueries.cs, DiffService.cs, TriageService.cs, KeyService.cs
│     ├─ Auth/         ApiKeyAuthenticationHandler.cs, ScopePolicies.cs, CookieSetup.cs
│     ├─ Components/   App.razor, Routes.razor, Layout/, Pages/ (Login, Projects, Project, Finding, Diff), Shared/ (TrendChart.razor, SafeLink.razor, Pager.razor)
│     ├─ Cli/          AdminCommands.cs
│     ├─ Observability/ Telemetry.cs (ActivitySource, Meter)
│     ├─ Notifications/ (stretch, M4-06) OutboxWorker.cs, HookbastionClient.cs
│     └─ wwwroot/      app.css
├─ tests/
│  ├─ SarifDesk.Core.Tests/               # fast unit tests, no Docker
│  ├─ SarifDesk.Web.Tests/                # WebApplicationFactory + Testcontainers Postgres, [Trait("Category","Integration")]
│  └─ fixtures/sarif/                     # fictional SARIF: semgrep-*.sarif, trivy-*.sarif, codeql-*.sarif, websec-audit-*.sarif, hostile/*.sarif
├─ docs/  (this folder; LEARNING.md and screenshots/ added in M4)
├─ Dockerfile  docker-compose.yml  .env.example  .dockerignore
├─ .github/workflows/ci.yml
└─ README.md  LICENSE
```

Dependency direction: `Web → Data → Core`, `Web → Core`. Core references nothing but the BCL.

## 4. Components

| Component | Responsibility | Tech | Path |
|---|---|---|---|
| SarifReader | Parse the SARIF subset from a stream with caps; return `SarifLog` or throw `SarifParseException(code, detail)` | `System.Text.Json` `JsonDocument` with `MaxDepth=64` | `src/SarifDesk.Core/Sarif/` |
| Sanitizer | Strip control and bidi chars, truncate to caps | BCL | `src/SarifDesk.Core/Text/` |
| Fingerprinter | Stable `v1:` SHA-256 fingerprint per result | `SHA256.HashData` | `src/SarifDesk.Core/Findings/` |
| Lifecycle | Pure function: previous statuses + current fingerprints → new statuses and counts | BCL | `src/SarifDesk.Core/Findings/` |
| ApiKeyFormat | Generate, parse, hash and verify keys | `RandomNumberGenerator`, `CryptographicOperations` | `src/SarifDesk.Core/Keys/` |
| DbContext | Entities, constraints, indexes, migrations | EF Core 10 + Npgsql | `src/SarifDesk.Data/` |
| IngestService | Transactional ingest with per-(project, tool) lock | EF Core, `pg_advisory_xact_lock` | `src/SarifDesk.Web/Application/` |
| API | Endpoints, validation, problem details, rate limiting | minimal APIs | `src/SarifDesk.Web/Api/` |
| Auth | API-key scheme for `/api`, cookie scheme for the dashboard | ASP.NET Core auth | `src/SarifDesk.Web/Auth/` |
| Dashboard | Read-only pages | Blazor static SSR | `src/SarifDesk.Web/Components/` |
| Admin CLI | `migrate`, `keys …`, `seed-demo` | plain `args` parsing | `src/SarifDesk.Web/Cli/` |
| Telemetry | Traces, metrics, logs via OTel | OpenTelemetry | `src/SarifDesk.Web/Observability/` |

## 5. SARIF ingestion

### 5.1 Supported subset (everything else is ignored)
| SARIF path | Used as |
|---|---|
| `version` | must equal `"2.1.0"` (else 422 `unsupported-sarif-version`) |
| `runs[]` | 1..10 runs; each becomes one `Run` row |
| `runs[].tool.driver.name`, `.version`, `.informationUri` | `Run.ToolName` (required, else 422), `Run.ToolVersion`, `Run.ToolUri` (display-only, SEC-006) |
| `runs[].tool.driver.rules[]`: `id`, `name`, `shortDescription.text`, `fullDescription.text`, `helpUri`, `defaultConfiguration.level`, `properties["security-severity"]`, `properties.tags[]` | `Rule` data copied onto findings (title, help URI, default level, security-severity as decimal 0.0–10.0, tags ≤ 10) |
| `runs[].results[]`: `ruleId`, `ruleIndex`, `level`, `kind`, `message.text` | rule link (prefer `ruleId`, else `rules[ruleIndex].id`, else 422 `result-without-rule`), level (`error`/`warning`/`note`/`none`; missing → rule default → `warning`), message. Results with `kind` other than `fail` or missing are skipped and counted as `skipped`. |
| `results[].locations[0].physicalLocation.artifactLocation.uri`, `.region.startLine`, `.region.startColumn` | display-only location (SEC-005) |
| `results[].locations[0].logicalLocations[0].name` | display-only location when there is no physical one (websec-audit uses this for the URL) |
| `results[].fingerprints`, `results[].partialFingerprints` | fingerprint input (§5.3) |
| `runs[].invocations[0].executionSuccessful` | `Run.ExecutionSuccessful` (nullable) |
| any `*.markdown`, `message.arguments`, `message.id`, `codeFlows`, `fixes`, `graphs`, `attachments` | **discarded** (SEC-003, scope) |

Fixture sources: hand-written, fictional files that mirror the published shapes of Semgrep, Trivy and
CodeQL SARIF, plus one websec-audit file built from that project's documented mapping
(`~/Projects/Rust/websec-audit/docs/ARCHITECTURE.md` §5: `partialFingerprints.primaryLocationLineHash`,
`logicalLocations[0]` = URL, `properties.security-severity`). No real scan of a real target, no
copied third-party output. When websec-audit T6.3 lands, replace that fixture with real output
from a scan of a local test server.

### 5.2 Caps (SEC-002, SEC-004)
| Cap | Value | On violation |
|---|---|---|
| Request body | 10 MiB (`[RequestSizeLimit]` / endpoint metadata) | 413 `payload-too-large` |
| JSON depth | 64 | 400 `malformed-sarif` |
| Runs per log | 10 | 422 `too-many-runs` |
| Results per log (sum) | 20,000 | 422 `too-many-results` |
| Rules per run | 5,000 | 422 `too-many-rules` |
| `ruleId`, tool name | 255 chars | truncate |
| `message.text`, `fullDescription.text` | 4,000 chars | truncate, append `…` |
| `shortDescription.text` / title | 500 chars | truncate |
| URI fields | 2,048 chars | truncate |
| Fingerprint input values | 1,024 chars each | truncate before hashing |
| Triage note (API input) | 2,000 chars | 400 validation error (not truncated) |

Content type must be `application/json` or `application/sarif+json` (415 otherwise). Bodies are
read once into a pooled buffer, SHA-256 hashed (for FR-011), then parsed; they are never stored raw.

### 5.3 Fingerprint (FR-004)
`Fingerprint = "v1:" + hex(SHA256(UTF8(toolName + "\n" + ruleId + "\n" + source + "\n" + value)))`, lowercase hex.
`(source, value)` is the first that exists:
1. `fingerprints`: entries sorted by cleaned key then cleaned value (ordinal), joined as `key=value` with `\n` → `source="fp"`.
2. `partialFingerprints`: same encoding → `source="pfp"`.
3. Fallback → `source="loc"`, value = `normalizedUri + "\n" + collapsedMessage`, where
   `normalizedUri` is the uri with `\` replaced by `/` and a leading `./` removed, and `collapsedMessage`
   is the sanitised message with runs of whitespace collapsed to one space and digits kept.
   Line numbers are **not** part of the fallback (code moves); this means two identical messages in the
   same file collapse into one finding — documented limitation.

Entries in `fingerprints` or `partialFingerprints` whose value is blank or exactly `"requires login"`
(emitted by logged-out Semgrep) are ignored; if none remain, the next source is used.
Duplicate fingerprints inside one run are de-duplicated (first occurrence wins; `duplicates` counted).

### 5.4 Lifecycle (FR-005), per (project, toolName)
Given the set `F` of fingerprints in the new run and the existing findings for (project, tool):
| Existing status | In `F`? | New status | Counted as |
|---|---|---|---|
| (none) | yes | `New` | new |
| `New`, `Open`, `Regressed` | yes | `Open` | unchanged |
| `Fixed` | yes | `Regressed` | regressed |
| `New`, `Open`, `Regressed` | no | `Fixed` (`FixedInRunId` = this run) | fixed |
| `Fixed` | no | `Fixed` | — |

`LastSeenRunId`, `LastSeenAt`, latest level and message are updated for every finding in `F`.
Triage state is independent of status and survives fix/regress. Run rows store the counts
(`TotalCount`, `NewCount`, `FixedCount`, `RegressedCount`, `SkippedCount`, `DuplicateCount`).
Lifecycle is a pure function in Core (`Lifecycle.Apply`) with table-driven unit tests; the service
only loads and saves.

Concurrency: `IngestService` runs each SARIF run in one transaction and first takes
`pg_advisory_xact_lock(hashtextextended(projectId || ':' || toolName, 0))`, so two uploads for the same
pair serialise and never both create a finding (also backed by the unique index in §6).
Idempotency (FR-011): unique `(ProjectId, ContentSha256, RunIndex)` on `Run`; a repeat upload returns
the existing runs with HTTP 200 and `"duplicate": true`.

## 6. Data model (PostgreSQL, EF Core code-first)

IDs are `uuid` from `Guid.CreateVersion7()` (time-ordered). Times are `timestamptz`, UTC, mapped to
`DateTimeOffset`, taken from an injected `TimeProvider`. Enums are stored as `text` (readable in psql).

| Table | Columns (type) | Constraints / indexes |
|---|---|---|
| `projects` | `id uuid` PK, `slug text`, `name text` (≤ 100), `created_at` | unique `slug` |
| `runs` | `id` PK, `project_id` FK, `run_index int`, `tool_name text`, `tool_version text?`, `tool_uri text?`, `commit_sha text?` (≤ 64, hex), `branch text?` (≤ 255), `execution_successful bool?`, `content_sha256 text`, `total_count`, `new_count`, `fixed_count`, `regressed_count`, `skipped_count`, `duplicate_count` (int), `created_at`, `uploaded_by_key_id uuid` FK | unique (`project_id`, `content_sha256`, `run_index`); index (`project_id`, `tool_name`, `created_at` desc) |
| `findings` | `id` PK, `project_id` FK, `tool_name`, `fingerprint text`, `rule_id text`, `title text`, `help_uri text?`, `security_severity numeric(3,1)?`, `tags text[]`, `level text`, `latest_message text`, `location_uri text?`, `start_line int?`, `status text`, `triage text` (default `Untriaged`), `triage_note text?`, `triaged_at timestamptz?`, `triaged_by_key_id uuid?`, `first_seen_run_id`, `last_seen_run_id`, `fixed_in_run_id uuid?`, `first_seen_at`, `last_seen_at` | unique (`project_id`, `tool_name`, `fingerprint`); index (`project_id`, `status`); index (`project_id`, `triage`) |
| `occurrences` | `run_id` FK, `finding_id` FK, `level`, `message`, `location_uri?`, `start_line?`, `start_column?` | PK (`run_id`, `finding_id`); index `finding_id` |
| `api_keys` | `id uuid` PK, `key_id text` (8 chars, base32 lowercase), `name text`, `secret_sha256 bytea` (32 bytes), `scopes text[]`, `created_at`, `last_used_at?`, `revoked_at?` | unique `key_id` |
| `notification_outbox` (stretch, M4-06) | `id` PK, `event_type`, `payload jsonb`, `idempotency_key text`, `created_at`, `attempts int`, `next_attempt_at`, `sent_at?`, `last_error text?` | index (`sent_at`, `next_attempt_at`) |

Text search (FR-009 `q`): case-insensitive `ILIKE` on `rule_id`, `title`, `location_uri` with the
input escaped for `%`/`_`; no full-text index in v1.

## 7. Security model

Threats and controls (requirement IDs in brackets):
| Threat | Control |
|---|---|
| Malicious SARIF: huge, deeply nested, zip-bomb-like | body cap, depth cap, count caps, streaming hash then parse [SEC-002] |
| Stored XSS via `message.markdown`, HTML in text, `javascript:` help URIs | markdown discarded; Razor auto-encoding only; `MarkupString` banned by an architecture test; `SafeLink` component allows only absolute http(s); strict CSP [SEC-003, SEC-006, SEC-011] |
| Trojan Source / terminal-style spoofing in messages | control and bidi characters stripped [SEC-004] |
| Path traversal via `artifactLocation.uri` (`../../etc/passwd`, `file:///`) | never resolved or fetched, text only [SEC-005] |
| Stolen or brute-forced API key | 256-bit secrets, hashed at rest, constant-time compare, scopes, revocation, rate limits [SEC-007..009] |
| CSRF on dashboard | cookie `SameSite=Strict`, antiforgery on login/logout forms, dashboard is otherwise read-only GET [SEC-010] |
| SQL injection | EF Core LINQ only; the one raw SQL (advisory lock) uses parameters; `ILIKE` input escaped |
| Secrets in repo or logs | env/user-secrets only, `.env.example` names only, key IDs only in logs [SEC-012, SEC-013] |
| Vulnerable dependencies | allow-list in AGENTS.md, CI vulnerability check [SEC-014] |
| SSRF | sarifdesk never fetches a URL from SARIF. The optional hookbastion URL is operator config, not user input |

Authentication schemes:
- `ApiKey` (default for `/api/v1/*`): header `Authorization: Bearer sdk_<keyId>_<secret>`. Handler
  parses, looks up `key_id`, checks `revoked_at is null`, computes SHA-256 of the secret and compares
  in constant time. Claims: `key_id`, one `scope` claim per scope. Updates `last_used_at` at most once a minute.
- `Cookie` (dashboard): `/login` form takes a key with `read` or `triage` scope; on success issues
  the cookie with the `key_id` claim. `OnValidatePrincipal` re-checks revocation (cached 60 s).
- Policies: `Ingest` (scope `ingest`), `Read` (`read` or `triage`), `Triage` (`triage`).
- Key secret: 32 random bytes, base64url without padding. Key ID: 8 chars from `[a-z2-7]`.
  SHA-256 (not PBKDF2) is correct here because the secret is high-entropy random, not a password;
  LEARNING.md must explain why.

## 8. Observability
- `ActivitySource("SarifDesk")` spans: `sarif.parse`, `sarif.ingest` (tags: `sarifdesk.tool`, `sarifdesk.results`, never message text).
- `Meter("SarifDesk")`: counter `sarifdesk.ingest.results` (tag `outcome`=new|fixed|regressed|unchanged), histogram `sarifdesk.ingest.duration` (s), counter `sarifdesk.ingest.rejected` (tag `reason`).
- ASP.NET Core instrumentation; logs through `ILogger` with the OTel logging provider. Exporter OTLP only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; compose has an optional `observability` profile with `jaegertracing/jaeger:2.23.0` (free, local).
- `/health/live` (process up), `/health/ready` (DB reachable and no pending migrations). Both anonymous, no detail in the body.

## 9. Integration with other projects
- **websec-audit (Rust, `~/Projects/Rust/websec-audit`)**: produces SARIF via its T6.3 (not yet built).
  sarifdesk's contract is "SARIF 2.1.0 subset" only; no code depends on websec-audit. Its
  `partialFingerprints.primaryLocationLineHash` excludes the volatile `detail`, so findings stay stable
  across runs. Upload: `curl -H "Authorization: Bearer $SARIFDESK_KEY" -H "Content-Type: application/sarif+json" --data-binary @report.sarif http://localhost:8080/api/v1/projects/<slug>/runs?commit=<sha>`.
- **Other scanners**: Semgrep, Trivy, CodeQL (`--format sarif`) through the same endpoint. Fixture-only in tests.
- **hookbastion (optional, stretch M4-06)**: sarifdesk is a *producer* only. After an ingest with
  `new_count + regressed_count > 0`, the ingest transaction writes a `notification_outbox` row; a
  `BackgroundService` POSTs it to hookbastion `POST /api/v1/messages` with `Idempotency-Key` = the
  outbox row ID and a hookbastion `publish` key from config. hookbastion owns delivery, signing and
  SSRF protection. sarifdesk owns the event schema (`docs/API_CONTRACTS.md` §6). Disabled unless
  `Hookbastion__BaseUrl` and `Hookbastion__ApiKey` are set. Neither repo depends on the other's code.

## 10. Configuration
| Key (env var form) | Default | Notes |
|---|---|---|
| `ConnectionStrings__SarifDesk` | none (required) | dev: `dotnet user-secrets`; compose: from `.env` |
| `SarifDesk__MaxUploadBytes` | 10485760 | SEC-002 |
| `SarifDesk__RateLimits__IngestPerMinute` / `ApiPerMinute` / `LoginPerMinute` | 10 / 120 / 5 | SEC-009 |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | unset | export disabled when unset |
| `Hookbastion__BaseUrl`, `Hookbastion__ApiKey` | unset | stretch only; key is a secret (env only) |
| `SarifDesk__PublicBaseUrl` | `http://localhost:8080` | used only in event payload links |
| `ASPNETCORE_URLS` | `http://+:8080` in the container | |

## 11. Deployment and demo
- Multi-stage `Dockerfile`: `mcr.microsoft.com/dotnet/sdk:10.0` build → `mcr.microsoft.com/dotnet/aspnet:10.0` runtime, non-root user (`USER app`), `ASPNETCORE_URLS=http://+:8080`.
- `docker-compose.yml`: `db` (postgres:17-alpine, healthcheck, named volume), `migrate` (one-shot `migrate` command, depends on healthy db), `app` (depends on `migrate` completed; port `127.0.0.1:8080:8080`), optional profile `observability` (Jaeger UI on `127.0.0.1:16686`). DB password from `.env` (copied from `.env.example`; README tells the user to set one).
- Demo: `docker compose up -d --build` then `docker compose run --rm app seed-demo`, which prints a freshly generated `read`-scope key once; log in with it at `http://localhost:8080`.
- No cloud deployment (NFR-007).

## 12. Testing strategy
- `SarifDesk.Core.Tests`: reader (every subset field, every cap, malformed input, hostile fixtures), sanitizer, fingerprinter (stability, ordering, fallback), lifecycle (table-driven), key format. No Docker.
- `SarifDesk.Web.Tests` (`[Trait("Category","Integration")]`): one Postgres Testcontainer per test collection, schema created by applying migrations, data reset per test (`TRUNCATE … CASCADE`). `WebApplicationFactory<Program>` with config overrides and `FakeTimeProvider`. Covers every endpoint, every error code, auth, rate limits, concurrency (two parallel uploads), dashboard pages (HTML assertions on encoded output), security headers, and the `MarkupString` architecture test.
- No test touches the network beyond the local container. Live scanner runs are never part of the suite.

## Dependencies
| Dependency | Version | Why (ADR) |
|---|---|---|
| See §2 | pinned | ADR 0001 |
