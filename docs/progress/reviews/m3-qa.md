# M3 Security & Quality Review

Verdict: PASS

## Findings

No blocker, major, or minor findings were identified in the M3 dashboard implementation.

## Requirement Coverage

- **FR-006 / FR-007 (Occurrences & Run Diff)**: `DiffService.CompareAsync` (`src/SarifDesk.Web/Application/DiffService.cs`) and `Diff.razor` (`src/SarifDesk.Web/Components/Pages/Diff.razor`) compute introduced, fixed, and unchanged findings between two runs of the same project and tool. `Diff.razor` verifies both `RunsBelongToProjectAsync` and matching `ProjectSlug` on the diff result, preventing cross-project run access.
- **FR-009 / FR-010 (Dashboard & Filters)**: `Projects.razor`, `Project.razor`, `Finding.razor`, `Diff.razor`, and `TrendChart.razor` implement static SSR Blazor pages with status, triage, tool, level, and text search filters, pagination (`Pager.razor`), finding history (capped at 50 occurrences), and a 30-run SVG trend chart (`TrendChartGeometry.cs`).
- **SEC-003 (No Raw Markup)**: `BannedApiTests.cs` scans all `.cs` and `.razor` files under `src/` for `MarkupString` and `Html.Raw`. All Razor components use standard `@` encoding. No `blazor.web.js` or client-side JavaScript is present.
- **SEC-004 / SEC-005 (Sanitizing & Display-Only Paths)**: File locations (`LocationUri`, `StartLine`, `StartColumn`) in `Project.razor`, `Finding.razor`, and `Diff.razor` are rendered as plain text only, never linked or resolved.
- **SEC-006 (SafeLink)**: `SafeLink.razor` (`src/SarifDesk.Web/Components/Shared/SafeLink.razor`) validates `Uri.TryCreate(value, UriKind.Absolute, out var uri)` with `http`/`https` schemes and empty `UserInfo`, rendering `target="_blank" rel="noopener noreferrer nofollow"`, and falling back to `<span>` otherwise. Blocks `javascript:`, `data:`, protocol-relative, and userinfo URIs.
- **SEC-007 / SEC-008 / SEC-010 (Auth, Scopes, Session)**:
  - `ApiKeyAuthenticationHandler.cs` ignores non-`/api` paths (`NoResult()`), preventing API key auth on dashboard pages.
  - `ScopePolicies.Dashboard` requires `CookieSetup.SchemeName` with `read` or `triage` scope; API policies require `ApiKeyAuthenticationHandler.SchemeName`.
  - `CookieSetup.cs` sets `HttpOnly = true`, `SameSite = SameSiteMode.Strict`, `SecurePolicy = Always` outside Development, 8h sliding expiry, and `ValidatePrincipalAsync` re-checks `KeyService.FindActiveByIdAsync` on non-`/api`/`/health` requests so revoked keys are signed out immediately.
  - `Program.cs` enforces antiforgery on `/session/login` and `/session/logout` via `app.UseAntiforgery()` and `[FromForm]` parameters, paired with `<AntiforgeryToken />` in `Login.razor` and `MainLayout.razor`.
  - `SanitizeReturnUrl` in `Program.cs` rejects non-root, protocol-relative (`//`, `/\`), control-character, `/login`, and `/session` return URLs.
  - `KeyService.ValidateAsync` uses `DummyHash` when a key ID is unknown so timing/work matches a wrong secret.
- **SEC-009 (Rate Limits)**: `RateLimiting.cs` configures 120/min (`api`), 10/min (`ingest`), and 5/min (`login` per client IP on `POST /session/login` only, not `GET /login`), returning `429` with `Retry-After`.
- **SEC-011 (Security Headers)**: `SecurityHeadersMiddleware.cs` sets `Content-Security-Policy` (`default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'`), `X-Content-Type-Options: nosniff`, and `Referrer-Policy: no-referrer` on all responses via `OnStarting`.
- **Error Handling**: `StatusCodePageHandler.cs` returns `ProblemDetails` JSON for `/api` and `/health` (and non-HTML requests) and HTML error pages for Razor/HTML requests.

## Missing Tests

- None identified in the reviewed test suite (`LoginTests.cs`, `ProjectPagesTests.cs`, `FindingAndDiffPagesTests.cs`, `TrendChartTests.cs`, `BannedApiTests.cs`).

## Unverified (Sandbox Limitations)

- `dotnet build` and `dotnet test` could not be executed in the read-only sandbox (NuGet restore failed on read-only `~/.nuget/NuGet/NuGet.Config`).
- Docker-based integration tests (`Testcontainers.PostgreSql`) were not run.

## Found after the review

Three issues were found in a browser check after the M3 review and missed by the review; the fixes are in the commit that adds this section:

- Sign-out (`POST /session/logout`) returned 400 because `.AllowAnonymous()` left `HttpContext.User` anonymous while the antiforgery token was generated for the cookie user; fixed with `.RequireAuthorization(ScopePolicies.Dashboard)`.
- `Project.razor` passed `ToolName="_chartTool"` without `@`, rendering the literal `_chartTool` in the trend heading instead of the tool name.
- Tables on `Projects.razor`, `Project.razor`, `Finding.razor`, `Diff.razor`, and `TrendChart.razor` overflowed a 360 px viewport; wrapped each in `.table-scroll` with `overflow-x: auto` and `:focus-visible` styling.
