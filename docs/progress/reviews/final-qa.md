# Final QA Review — sarifdesk (M4-07)

Verdict: PASS

M4-05 (`ruleId` filter, FR-008/FR-009) is open and owned by the user, M4-06 (FR-015) is skipped per D3, and the CI workflow has not run on GitHub for these commits; M4 as a whole cannot close yet, which does not affect this verdict.

## Findings

No new blocker, major, or minor findings traced in the code or tests.

## Requirements Coverage

| ID | State | Implementation | Test |
|---|---|---|---|
| FR-001 | met | `src/SarifDesk.Web/Api/ProjectsEndpoints.cs:19-34` | `tests/SarifDesk.Web.Tests/Api/ProjectsTests.cs` |
| FR-002 | met | `src/SarifDesk.Web/Api/RunsEndpoints.cs:33-56` | `tests/SarifDesk.Web.Tests/Api/IngestTests.cs` |
| FR-003 | met | `src/SarifDesk.Core/Sarif/SarifReader.cs:19-78` | `tests/SarifDesk.Core.Tests/Sarif/SarifReaderTests.cs` |
| FR-004 | met | `src/SarifDesk.Core/Findings/Fingerprinter.cs:14-35` | `tests/SarifDesk.Core.Tests/Findings/FingerprinterTests.cs` |
| FR-005 | met | `src/SarifDesk.Core/Findings/Lifecycle.cs:1-100` | `tests/SarifDesk.Core.Tests/Findings/LifecycleTests.cs` |
| FR-006 | met | `src/SarifDesk.Web/Application/IngestService.cs:81-100` | `tests/SarifDesk.Web.Tests/Api/IngestTests.cs` |
| FR-007 | met | `src/SarifDesk.Web/Application/DiffService.cs:17-52` | `tests/SarifDesk.Web.Tests/Api/FindingsTests.cs` |
| FR-008 | met | `src/SarifDesk.Web/Application/TriageService.cs:15-34` | `tests/SarifDesk.Web.Tests/Api/FindingsTests.cs` |
| FR-009 | partly | `src/SarifDesk.Web/Application/FindingQueries.cs:1-100` | `tests/SarifDesk.Web.Tests/Api/FindingsTests.cs` (`ruleId` filter M4-05 open) |
| FR-010 | met | `src/SarifDesk.Web/Components/Pages/Projects.razor:1` | `tests/SarifDesk.Web.Tests/Dashboard/ProjectPagesTests.cs` |
| FR-011 | met | `src/SarifDesk.Web/Application/IngestService.cs:61-65` | `tests/SarifDesk.Web.Tests/Api/IngestTests.cs` |
| FR-012 | met | `src/SarifDesk.Web/Cli/AdminCommands.cs:1-100` | `tests/SarifDesk.Web.Tests/Cli/AdminCommandsTests.cs` |
| FR-013 | met | `src/SarifDesk.Web/Cli/AdminCommands.cs:1-100` | `tests/SarifDesk.Web.Tests/Cli/SeedDemoTests.cs` |
| FR-014 | met | `src/SarifDesk.Web/Api/OpenApiSetup.cs:1-50` | `tests/SarifDesk.Web.Tests/Host/HostBaselineTests.cs` |
| FR-015 | open | skipped per D3 (M4-06) | none (skipped) |
| NFR-001 | met | `global.json:1-6` | `dotnet test tests/SarifDesk.Core.Tests` |
| NFR-002 | met | `Directory.Build.props:1-20` | `tests/SarifDesk.Core.Tests` (build & format checked by coordinator) |
| NFR-003 | met | `tests/SarifDesk.Core.Tests/` | `tests/SarifDesk.Core.Tests` (114 passed) |
| NFR-004 | partly | `src/SarifDesk.Web/Application/IngestService.cs:37-100` | `docs/progress/reviews/m4-performance.md` (unconfirmed on GitHub runner) |
| NFR-005 | met | `docker-compose.yml:1-50` | `docs/progress/reviews/m4-performance.md` (18-19 s) |
| NFR-006 | met | `src/SarifDesk.Web/Observability/Telemetry.cs:1-50` | `tests/SarifDesk.Web.Tests/HealthTests.cs` |
| NFR-007 | met | `.github/workflows/ci.yml:1-95` | manual inspection |
| NFR-008 | met | `docs/LEARNING.md:1-100` | manual inspection |
| NFR-009 | met | `Dockerfile:1-40` | `.github/workflows/ci.yml` |
| NFR-010 | met | `src/SarifDesk.Web/Api/Problems.cs:1-50` | `tests/SarifDesk.Web.Tests/Host/HostBaselineTests.cs` |
| SEC-001 | met | `src/SarifDesk.Core/Sarif/SarifReader.cs:19-78` | `tests/SarifDesk.Core.Tests/Sarif/SarifReaderTests.cs` |
| SEC-002 | met | `src/SarifDesk.Web/Api/RequestBody.cs:20-55` | `tests/SarifDesk.Web.Tests/Api/IngestTests.cs` |
| SEC-003 | met | `src/SarifDesk.Core/Sarif/SarifReader.cs:19-78` | `tests/SarifDesk.Web.Tests/Architecture/BannedApiTests.cs` |
| SEC-004 | met | `src/SarifDesk.Core/Text/Sanitizer.cs:1-60` | `tests/SarifDesk.Core.Tests/Text/SanitizerTests.cs` |
| SEC-005 | met | `src/SarifDesk.Web/Components/Pages/Finding.razor:49` | `tests/SarifDesk.Web.Tests/Dashboard/FindingAndDiffPagesTests.cs` |
| SEC-006 | met | `src/SarifDesk.Web/Components/Shared/SafeLink.razor:1-34` | `tests/SarifDesk.Web.Tests/Dashboard/FindingAndDiffPagesTests.cs` |
| SEC-007 | met | `src/SarifDesk.Core/Keys/ApiKeyFormat.cs:29-83` | `tests/SarifDesk.Core.Tests/Keys/ApiKeyFormatTests.cs` |
| SEC-008 | met | `src/SarifDesk.Web/Auth/ScopePolicies.cs:1-50` | `tests/SarifDesk.Web.Tests/Auth/AuthTests.cs` |
| SEC-009 | met | `src/SarifDesk.Web/Api/RateLimiting.cs:25-60` | `tests/SarifDesk.Web.Tests/Api/RateLimitTests.cs` |
| SEC-010 | met | `src/SarifDesk.Web/Auth/CookieSetup.cs:26-67` | `tests/SarifDesk.Web.Tests/Dashboard/LoginTests.cs` |
| SEC-011 | met | `src/SarifDesk.Web/SecurityHeadersMiddleware.cs:8-29` | `tests/SarifDesk.Web.Tests/Host/HostBaselineTests.cs` |
| SEC-012 | met | `.env.example:1-20` | manual inspection |
| SEC-013 | met | `src/SarifDesk.Web/Auth/ApiKeyAuthenticationHandler.cs:1-80` | `tests/SarifDesk.Web.Tests/Auth/AuthTests.cs` |
| SEC-014 | met | `.github/workflows/ci.yml:84-90` | `.github/workflows/ci.yml` |

## Security & State Between Parts

- **Caps & depth**: `RequestBody.ReadAsync` enforces `maxBytes` during streaming (handles chunked bodies without `Content-Length`); `JsonBodyLimit.EnforceAsync` caps small JSON routes at 64 KiB; `SarifReader.Read` enforces `MaxDepth = 64`, `MaxRuns = 10`, `MaxResults = 20_000`, `MaxRulesPerRun = 5_000`.
- **Links & markup**: `SafeLink.razor` allows only `http`/`https` absolute URIs with empty `UserInfo` and sets `rel="noopener noreferrer nofollow" target="_blank"`; `SecurityHeadersMiddleware` sets CSP, `nosniff`, and `no-referrer` in `OnStarting`.
- **Concurrency & partial failure**: `IngestService.IngestAsync` acquires `pg_advisory_xact_lock` per `(project, tool)` in sorted order inside a single transaction, serializing concurrent uploads and rolling back partial failures. `TriageService.UpdateAsync` updates only triage columns without touching lifecycle status. `DiffService.CompareAsync` rejects cross-project or cross-tool comparisons with `NotComparable` (422).

## Unverified

- `SarifDesk.Web.Tests` (requires Docker/Testcontainers Postgres).
- `dotnet build -warnaserror -m:1` and `dotnet format --verify-no-changes` (delegated to coordinator).
- GitHub Actions CI run for these commits.
