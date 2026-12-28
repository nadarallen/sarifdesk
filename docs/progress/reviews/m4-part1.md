# M4 Part 1 Review (Demo, CI, README, Learning Guide)

Verdict: PASS

## Summary

Reviewed the M4 part 1 deliverables against FR-012, FR-013, NFR-003, NFR-005, NFR-007, NFR-008, NFR-009, SEC-006, SEC-012, and SEC-014.

- **Container & Compose (`Dockerfile`, `docker-compose.yml`, `.env.example`)**:
  - `Dockerfile` uses `mcr.microsoft.com/dotnet/aspnet:10.0`, runs as non-root `USER $APP_UID`, and copies only `tests/fixtures/sarif/demo/` alongside `src/`.
  - `docker-compose.yml` binds ports to `127.0.0.1` only (`8080`, `16686`, `4317`), requires `POSTGRES_PASSWORD` from `.env`, and sets `SarifDesk__AllowInsecureCookies: "true"` only for the local HTTP demo.
  - `.env.example` contains variable names with empty values only.
  - `src/SarifDesk.Web/Auth/CookieSetup.cs` defaults `alwaysSecure` to `true` outside Development unless `SarifDesk:AllowInsecureCookies` is `"true"`, and `src/SarifDesk.Web/Program.cs` logs a warning when enabled.
- **Demo seeding (`src/SarifDesk.Web/Cli/AdminCommands.cs`, `tests/SarifDesk.Web.Tests/Cli/SeedDemoTests.cs`)**:
  - `SeedDemoAsync` reuses an existing `demo` project without overwriting it, deduplicates runs by `ContentSha256`, and only creates a `demo-read` key on initial seed or `--new-key`.
  - `SeedDemoTests` verifies 3 runs are created, a valid `sdk_` key is printed, and re-running `seed-demo` produces no duplicates.
- **CI (`.github/workflows/ci.yml`)**:
  - Runs `dotnet restore`, `dotnet format --verify-no-changes --no-restore`, `dotnet build -warnaserror --no-restore`, `dotnet test --no-build --collect:"XPlat Code Coverage"`, core coverage >= 80% check on `SarifDesk.Core`, `dotnet list package --vulnerable --include-transitive`, and `docker build .`.
- **Docs (`README.md`, `docs/LEARNING.md`)**:
  - `README.md` quickstart, curl upload, admin CLI, security model, and build/test commands match the codebase.
  - Spot-checked `docs/LEARNING.md` references against `SarifDesk.slnx`, `Directory.Build.props`, `Directory.Packages.props`, `src/SarifDesk.Core/Sarif/SarifModels.cs`, `src/SarifDesk.Core/Findings/Lifecycle.cs`, `src/SarifDesk.Web/Application/KeyService.cs`, `src/SarifDesk.Web/Application/FindingQueries.cs`, `src/SarifDesk.Web/Program.cs`, `src/SarifDesk.Web/Api/RateLimiting.cs`, and `src/SarifDesk.Web/Auth/AuthFailureLimiter.cs`; all match.

## Findings

None.

## Unverified

- `git diff 96af6ca..HEAD` (`.git` is a gitfile pointing outside the sandbox).
- `tests/SarifDesk.Web.Tests` (`SeedDemoTests`, `LoginTests`) and `docker compose up` (no Docker in sandbox).
- `dotnet list package --vulnerable --include-transitive` and GitHub Actions CI execution (no network in sandbox).
