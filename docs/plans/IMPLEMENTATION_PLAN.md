# Implementation plan: sarifdesk v1 (M0–M4)

Status: planning complete 2026-12-16 (architect). To be handed to **Google Antigravity** one milestone at a time.
Read first: `AGENTS.md`, `docs/progress/TASKS.md`, `docs/PROJECT_BRIEF.md`, `docs/REQUIREMENTS.md`,
`docs/ARCHITECTURE.md`, `docs/API_CONTRACTS.md`, `docs/decisions/0001-stack-and-scope.md`.

Work **milestone by milestone, task by task, in the order below**. Do not start a milestone until the
previous exit gate is ticked by the coordinator. **STOP at the end of each milestone. Do not start the
next one. Do not push.**
Tick a task's checkbox only after its acceptance command passed and its definition of done holds.

Estimated effort: M0 2 days, M1 3 days, M2 4 days, M3 3 days, M4 3 days ≈ 15 working days.

---

## Conventions used by every task

**Acceptance commands** (run from the repo root; Docker must be running for integration tests)
- `A-NET`: `dotnet build -warnaserror && dotnet test && dotnet format --verify-no-changes`
- `A-MIG` (tasks that add or change a migration): `A-NET` plus
  `dotnet tool restore && dotnet ef migrations has-pending-model-changes --project src/SarifDesk.Data --startup-project src/SarifDesk.Web`
  (must report no pending changes) and the integration test `Migrations_ApplyToEmptyDatabase_Succeed` passing.
- `A-DEMO`: `A-NET` plus `docker compose up -d --build --wait && docker compose run --rm app seed-demo && curl -fsS http://127.0.0.1:8080/health/ready && docker compose down -v`

**Definition of done (every task, in addition to its own DoD)**
1. Every listed test exists with the given name, asserts what is described, and passes. Tests never
   touch the internet and never use real secrets. Integration tests use Testcontainers Postgres only.
2. The acceptance command passes with zero failures and zero warnings.
3. No secret, real scan output, personal data or home-directory path is added to the repo, fixtures,
   logs or test output. Fixtures use fictional names (for example "Demo Shop", "Asha Example").
4. Only packages from AGENTS.md §5 are referenced, at the versions in `Directory.Packages.props`.
5. `README.md`, `.env.example` and the relevant `docs/` are updated when settings, commands or behaviour change.
6. One commit per task: `type(scope): <TASK-ID> <summary>` (for example `feat(sarif): M1-02 add SarifReader with caps`), with the task's checkbox ticked in the same commit. Never push.
7. New public types and non-obvious methods have XML doc comments (`///`) that explain *why*, written for a reader new to C#.

**Test layout and naming**
- Unit: `tests/SarifDesk.Core.Tests/<Area>/<Type>Tests.cs`. Integration: `tests/SarifDesk.Web.Tests/<Area>/<Type>Tests.cs`, class attribute `[Trait("Category", "Integration")]`.
- Test method names: `Method_Scenario_Expected` (for example `Read_VersionNot210_ThrowsUnsupportedVersion`).
- Fixtures: `tests/fixtures/sarif/`, copied to test output via `<None Include=… CopyToOutputDirectory=PreserveNewest />`.

---

## Open decisions (the user must answer; do not guess)

| ID | Question | Affects | Default until answered |
|---|---|---|---|
| D1 | Approve installing the .NET 10 SDK (10.0.405 or later) on the dev machine? | all | **Blocked**: M0 cannot start without it. |
| D2 | Start now, or after the earlier projects is public (critique §3 alt 1)? | start date | Do not start until the user says go. |
| D3 | Build the hookbastion integration (M4-06, stretch)? | M4-06 | Skip unless hookbastion M3 is done and M4-01..05 finished on schedule. |
| D4 | Accept ADR 0001 (stack and scope) as written? | all | Proceed with ADR 0001 once the user approves it. |

---

## Milestone overview

| Milestone | Scope | Tasks | Exit gate |
|---|---|---|---|
| M0 | Solution skeleton, host baseline, CI, licence | 3 | `A-NET` green locally; coordinator confirms CI green after the first push |
| M1 | SARIF core: fixtures, reader with caps, sanitiser, fingerprint, lifecycle, key format | 6 | Core coverage ≥ 80 %; independent QA review of parsing safety |
| M2 | Persistence, auth, ingest and query API | 5 | All API_CONTRACTS §3 routes and §2 errors covered by integration tests; QA review |
| M3 | Read-only Blazor dashboard | 4 | Hostile fixture renders inert; QA review incl. XSS and CSP |
| M4 | Demo, README, perf, LEARNING.md, user-written feature, (stretch) hookbastion events, final QA | 7 | Final QA PASS; user can walk through LEARNING.md |
| **Total** | | **25** | |

---

# M0: Skeleton, host baseline, CI

### [x] M0-01 Solution skeleton and build settings
- Requirements: NFR-001, NFR-002.
- Files: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `SarifDesk.slnx`, `.config/dotnet-tools.json`, `src/SarifDesk.Core/SarifDesk.Core.csproj`, `src/SarifDesk.Data/SarifDesk.Data.csproj`, `src/SarifDesk.Web/SarifDesk.Web.csproj`, `src/SarifDesk.Web/Program.cs`, `tests/SarifDesk.Core.Tests/*`, `tests/SarifDesk.Web.Tests/*`, `.gitignore`.
- Behaviour:
  - `global.json`: SDK `10.0.405`, `rollForward: latestFeature`.
  - `Directory.Build.props`: `TargetFramework net10.0`, `Nullable enable`, `ImplicitUsings enable`, `AnalysisLevel latest-recommended`, `EnforceCodeStyleInBuild true`, `GenerateDocumentationFile true` with `CS1591` suppressed only in test projects, `InvariantGlobalization true`.
  - `Directory.Packages.props`: `ManagePackageVersionsCentrally true`, every version from ARCHITECTURE §2.
  - Project references per ARCHITECTURE §3 (Web → Data → Core; tests reference what they test). `Program.cs` ends with `public partial class Program;` so tests can use `WebApplicationFactory<Program>`.
  - `Program.cs` maps only `/health/live` for now.
- Tests: `Core.Tests/SmokeTests.cs::Assembly_Loads_HasExpectedName`; `Web.Tests/HealthTests.cs::Live_Returns200` (WebApplicationFactory, no DB, not marked Integration).
- Edge cases: `dotnet format` must accept the generated code; no `bin/`/`obj/` committed.
- Acceptance: `A-NET`.
- DoD: `dotnet --version` output and the three command results in the commit message.

### [x] M0-02 Web host baseline: problem details, security headers, telemetry, time
- Requirements: NFR-006, NFR-010, SEC-011, SEC-013.
- Files: `src/SarifDesk.Web/Program.cs`, `src/SarifDesk.Web/Api/Problems.cs`, `src/SarifDesk.Web/SecurityHeadersMiddleware.cs`, `src/SarifDesk.Web/Observability/Telemetry.cs`, `src/SarifDesk.Web/appsettings.json`, `tests/SarifDesk.Web.Tests/Host/*`.
- Behaviour: `AddProblemDetails` with a customiser that sets `type` = `https://sarifdesk.dev/problems/<code>` and adds `traceId`; `UseExceptionHandler` returns `internal` with no stack trace outside Development; security headers middleware per SEC-011; `TimeProvider.System` registered as a singleton; OpenTelemetry tracing + metrics + logging with `ActivitySource`/`Meter` named `SarifDesk`, OTLP exporter added only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; Kestrel `AddServerHeader = false`.
- Tests: `SecurityHeaders_AnyResponse_HasCspNosniffReferrer`; `UnhandledException_Production_ReturnsProblemWithoutStackTrace` (test-only endpoint registered via `WebApplicationFactory.WithWebHostBuilder`); `Problem_HasTypeUriAndTraceId`; `Telemetry_NoOtlpEndpoint_DoesNotRegisterExporter`; `ServerHeader_IsAbsent`.
- Acceptance: `A-NET`.
- DoD: `curl -i localhost:<port>/health/live` shows the headers (pasted in the commit message).

### [x] M0-03 GitHub Actions CI, licence, README stub, env example
- Requirements: NFR-002, NFR-003, NFR-007, SEC-012, SEC-014.
- Files: `.github/workflows/ci.yml`, `LICENSE`, `README.md`, `.env.example`, `.dockerignore`.
- Behaviour:
  - CI on `push` and `pull_request` to `main`, `ubuntu-latest`, `permissions: contents: read`, `concurrency` cancel-in-progress. Steps: `actions/checkout@v4`, `actions/setup-dotnet@v4` with `global-json-file: global.json`, `dotnet restore`, `dotnet format --verify-no-changes --no-restore`, `dotnet build -warnaserror --no-restore`, `dotnet test --no-build --collect:"XPlat Code Coverage"`, upload coverage artifact, then a vulnerability step: `dotnet list package --vulnerable --include-transitive 2>&1 | tee vuln.txt` failing if the output contains `has the following vulnerable packages`. No secrets used. No deploy, no image push.
  - `LICENSE`: MIT, year 2026, copyright holder = the git author name from `git config user.name` (ask in the report if unset; never invent one).
  - `README.md` stub: one-line pitch, status "work in progress", build/test commands, licence.
  - `.env.example`: `POSTGRES_PASSWORD=` and `ConnectionStrings__SarifDesk=` with empty values.
- Tests: none new (workflow is verified by the coordinator after the first push). Validate YAML locally with `python3 -c "import yaml,sys; yaml.safe_load(open('.github/workflows/ci.yml'))"`; if `actionlint` exists, run it; otherwise write UNVERIFIED.
- Acceptance: `A-NET` and the YAML check.
- DoD: no secret names other than the two in `.env.example`.

**M0 exit gate:** [ ] 3 tasks ticked · [ ] coordinator pushed and CI is green · [ ] TASKS.md Handoff updated. **STOP.**

---

# M1: SARIF core (pure C#, no database)

### [ ] M1-01 SARIF fixtures with provenance notes
- Requirements: FR-002, FR-003, FR-013, SEC-001.
- Files: `tests/fixtures/sarif/README.md`, `tests/fixtures/sarif/*.sarif`, `tests/fixtures/sarif/hostile/*.sarif`.
- Behaviour: hand-written, fictional SARIF (no copied tool output, no real repos or hosts):
  - `semgrep-basic.sarif` (uses `fingerprints`), `trivy-basic.sarif` (uses `partialFingerprints`, `security-severity`), `codeql-basic.sarif` (uses `partialFingerprints.primaryLocationLineHash`, `ruleIndex` without `ruleId`), `websec-audit-basic.sarif` (follows websec-audit ARCHITECTURE §5: `logicalLocations[0]` URL `https://demo.example.test/`, `primaryLocationLineHash`), `no-fingerprints.sarif` (fallback path), `multi-run.sarif` (2 tools).
  - Demo sequence for `seed-demo`: `demo/run1.sarif`, `demo/run2.sarif`, `demo/run3.sarif` (same tool; run2 fixes 2 and adds 1; run3 brings one fixed finding back → `Regressed`).
  - Hostile: `deep-nesting.sarif` (depth 200), `too-many-runs.sarif` (11 runs), `markdown-xss.sarif` (`message.markdown` with `<script>`, `message.text` with `<img src=x onerror=alert(1)>`), `javascript-helpuri.sarif`, `bidi-and-control.sarif` (U+202E, `\u001b[31m`), `path-traversal.sarif` (`../../etc/passwd`, `file:///etc/shadow`), `wrong-version.sarif` (`2.0.0`), `result-without-rule.sarif`, `not-json.sarif`. Large files (`too-many-results`, > 10 MiB) are generated in tests, not committed.
  - `README.md` lists every file, what it exercises, and "hand-written; shapes modelled on public documentation of each tool".
- Tests: `Fixtures_AllNonHostile_AreValidJson` (parametrised over the folder).
- Acceptance: `A-NET`.
- DoD: total fixture size < 200 KiB.

### [ ] M1-02 `SarifReader` with the subset model and caps
- Requirements: FR-002, FR-003, SEC-001, SEC-002, SEC-005.
- Files: `src/SarifDesk.Core/Sarif/*`, `tests/SarifDesk.Core.Tests/Sarif/*`.
- Signatures: `public sealed record SarifLog(IReadOnlyList<SarifRun> Runs)`; `SarifRun`, `SarifRule`, `SarifResult`, `SarifLocation` records per ARCHITECTURE §5.1; `public sealed class SarifLimits { MaxDepth=64; MaxRuns=10; MaxResults=20000; MaxRulesPerRun=5000 }`; `public static class SarifReader { public static SarifLog Read(ReadOnlyMemory<byte> utf8Json, SarifLimits limits); }`; `public sealed class SarifParseException(string code, string detail) : Exception` with `Code` matching API_CONTRACTS §2 codes.
- Behaviour: `JsonDocument.Parse` with `MaxDepth`, `CommentHandling=Skip`, `AllowTrailingCommas=false`; walk only known properties; `ruleIndex` resolution; `kind` filter; level defaulting; discard markdown. Strings are returned raw here (sanitising is M1-03, applied by the caller).
- Tests: one per mapping row in §5.1 (`Read_RuleIdMissing_UsesRuleIndex`, `Read_LevelMissing_UsesRuleDefaultThenWarning`, `Read_KindPass_SkipsResult`, `Read_Markdown_IsDiscarded`, `Read_LogicalLocationOnly_UsesName`, …); every error code (`Read_VersionNot210_ThrowsUnsupportedVersion`, `Read_Depth200_ThrowsMalformed`, `Read_11Runs_ThrowsTooManyRuns`, `Read_20001Results_ThrowsTooManyResults` (generated), `Read_MissingToolName_Throws`, `Read_NotJson_ThrowsMalformed`); each non-hostile fixture parses with the expected counts.
- Edge cases: empty `results` array (valid, zero results); `results` missing (valid); BOM at start; numbers as strings in `security-severity` (`"7.5"` → 7.5; out of 0–10 → null).
- Acceptance: `A-NET`.

### [ ] M1-03 `Sanitizer`
- Requirements: SEC-004.
- Files: `src/SarifDesk.Core/Text/Sanitizer.cs`, `tests/SarifDesk.Core.Tests/Text/SanitizerTests.cs`.
- Signatures: `public static string Clean(string? input, int maxChars)`; `public static string? CleanOrNull(string? input, int maxChars)`.
- Behaviour: remove C0 (except `\n`, `\t`), DEL, C1, and bidi controls U+202A–U+202E, U+2066–U+2069, U+200E/U+200F; normalise `\r\n` → `\n`; truncate by text elements (`StringInfo`) so surrogate pairs are never split; append `…` when truncated (counted in `maxChars`).
- Tests: `Clean_AnsiEscape_Removed`, `Clean_BidiOverride_Removed`, `Clean_EmojiAtBoundary_NotSplit`, `Clean_LongInput_TruncatedWithEllipsis`, `Clean_Null_ReturnsEmpty`, `Clean_NewlinesAndTabs_Kept`.
- Acceptance: `A-NET`.

### [ ] M1-04 `Fingerprinter`
- Requirements: FR-004.
- Files: `src/SarifDesk.Core/Findings/Fingerprinter.cs`, `tests/SarifDesk.Core.Tests/Findings/FingerprinterTests.cs`.
- Signature: `public static string Compute(string toolName, string ruleId, SarifResult result)`.
- Behaviour: exactly ARCHITECTURE §5.3.
- Tests: `Compute_SameInputs_SameValue`; `Compute_FingerprintsKeyOrder_DoesNotMatter`; `Compute_PrefersFingerprintsOverPartial`; `Compute_Fallback_IgnoresLineNumbers`; `Compute_Fallback_BackslashAndDotSlash_Normalised`; `Compute_DifferentTool_DifferentValue`; `Compute_Format_IsV1Prefix64Hex`; `Compute_KnownVector_MatchesExpected` (hard-coded expected hex for a fixed input, so the algorithm can never drift silently).
- Acceptance: `A-NET`.

### [ ] M1-05 `Lifecycle.Apply`
- Requirements: FR-005.
- Files: `src/SarifDesk.Core/Findings/Lifecycle.cs`, `src/SarifDesk.Core/Findings/Enums.cs`, `tests/SarifDesk.Core.Tests/Findings/LifecycleTests.cs`.
- Signature: `public static LifecycleResult Apply(IReadOnlyDictionary<string, FindingStatus> existing, IReadOnlySet<string> current)` returning per-fingerprint new status and the counts.
- Tests: `[Theory]` over every row of ARCHITECTURE §5.4; `Apply_EmptyRun_FixesAllActive`; `Apply_FirstRun_AllNew`; `Apply_ThreeRunDemoSequence_MatchesExpectedCounts` (mirrors the demo fixtures).
- Acceptance: `A-NET`.

### [ ] M1-06 `ApiKeyFormat`
- Requirements: SEC-007, SEC-008.
- Files: `src/SarifDesk.Core/Keys/*`, `tests/SarifDesk.Core.Tests/Keys/*`.
- Signatures: `public static (string FullKey, string KeyId, byte[] SecretHash) Generate()`; `public static bool TryParse(string? presented, out string keyId, out byte[] secretHash)`; `public static bool Verify(byte[] storedHash, byte[] presentedHash)` (uses `CryptographicOperations.FixedTimeEquals`); `[Flags] enum KeyScope { None=0, Ingest=1, Read=2, Triage=4 }` with `Parse("ingest,read")`.
- Tests: `Generate_Format_MatchesPattern`; `Generate_TwoKeys_Differ`; `TryParse_WrongPrefix_False`; `TryParse_BadBase64_False`; `TryParse_ValidKey_ReturnsHashOfSecret`; `Verify_DifferentLength_False`; `Scope_Parse_UnknownScope_Throws`; `Scope_TriageImpliesRead` (helper `HasRead`).
- Acceptance: `A-NET`.

**M1 exit gate:** [ ] 6 tasks ticked · [ ] Core line coverage ≥ 80 % (coverage report path in the report) · [ ] independent QA review (`docs/progress/reviews/m1-qa.md`) PASS. **STOP.**

---

# M2: Persistence, auth and API

### [ ] M2-01 DbContext, entities, initial migration, test database fixture
- Requirements: FR-001, FR-006, NFR-006.
- Files: `src/SarifDesk.Data/**`, `src/SarifDesk.Web/Program.cs` (DbContext registration, readiness check), `tests/SarifDesk.Web.Tests/Infrastructure/PostgresFixture.cs`, `tests/SarifDesk.Web.Tests/Infrastructure/SarifDeskFactory.cs`, `tests/SarifDesk.Web.Tests/Data/*`.
- Behaviour: entities and configurations exactly per ARCHITECTURE §6 (snake_case names via explicit `ToTable`/`HasColumnName` or a naming convention written in the context; no extra package). Migration `0001_Initial`. `/health/ready` uses `AddDbContextCheck`. Test fixture: one `PostgreSqlContainer` (`postgres:17-alpine`) per collection, migrations applied once, `ResetAsync()` truncates all tables.
- Tests: `Migrations_ApplyToEmptyDatabase_Succeed`; `Findings_DuplicateFingerprintSameTool_ViolatesUniqueIndex`; `Runs_DuplicateContentHashAndIndex_ViolatesUniqueIndex`; `Ready_DatabaseUp_Returns200`; `Ready_DatabaseDown_Returns503` (stop the container or bad connection string).
- Acceptance: `A-MIG`.

### [ ] M2-02 API-key authentication, scopes and admin CLI
- Requirements: FR-012, SEC-007, SEC-008, SEC-012, SEC-013.
- Files: `src/SarifDesk.Web/Auth/*`, `src/SarifDesk.Web/Application/KeyService.cs`, `src/SarifDesk.Web/Cli/AdminCommands.cs`, `src/SarifDesk.Web/Program.cs`, `tests/SarifDesk.Web.Tests/Auth/*`, `tests/SarifDesk.Web.Tests/Cli/*`.
- Behaviour: ARCHITECTURE §7 `ApiKey` scheme and policies; `Program.Main` dispatches `migrate`, `keys create|list|revoke` before building the web app (exit codes per API_CONTRACTS §5). 401 body identical for missing/malformed/unknown/revoked. `last_used_at` throttled to once a minute.
- Tests: `NoHeader_Returns401`; `MalformedKey_Returns401SameBody`; `RevokedKey_Returns401`; `IngestKeyOnReadRoute_Returns403`; `TriageKey_CanRead`; `KeysCreate_PrintsKeyOnce_StoresOnlyHash` (assert DB row has no plaintext and the stdout key verifies); `KeysList_NeverPrintsSecret`; `Logs_NeverContainAuthorizationHeader` (capture logs with an in-memory `ILoggerProvider` while calling with a key; assert the secret string is absent).
- Acceptance: `A-NET`.

### [ ] M2-03 Projects endpoints, validation and rate limiting
- Requirements: FR-001, SEC-009, NFR-010.
- Files: `src/SarifDesk.Web/Api/ProjectsEndpoints.cs`, `src/SarifDesk.Web/Api/Dtos.cs`, `src/SarifDesk.Web/Program.cs` (rate limiter), `tests/SarifDesk.Web.Tests/Api/ProjectsTests.cs`, `tests/SarifDesk.Web.Tests/Api/RateLimitTests.cs`.
- Behaviour: routes and schemas per API_CONTRACTS; .NET 10 minimal-API validation (`builder.Services.AddValidation()` with DataAnnotations on DTO records; if it cannot express the slug rule, use an endpoint filter and say so in the commit). Rate limiter: `AddRateLimiter` with fixed-window policies partitioned by `key_id` claim (`ingest`, `api`) and by remote IP (`login`); rejection writes the `rate-limited` problem and `Retry-After`.
- Tests: `Create_Valid_Returns201WithLocation`; `Create_DuplicateSlug_Returns409`; `Create_BadSlug_Returns400WithErrors` (theory: `A`, `-x`, 64 chars, `a_b`); `List_OrderedBySlug_Paginated`; `Get_Unknown_Returns404`; `Api_121stRequestInWindow_Returns429WithRetryAfter` (limits lowered via config in the test).
- Acceptance: `A-NET`.

### [ ] M2-04 SARIF ingest endpoint and `IngestService`
- Requirements: FR-002..006, FR-011, SEC-001, SEC-002, SEC-004, NFR-004.
- Files: `src/SarifDesk.Web/Api/RunsEndpoints.cs`, `src/SarifDesk.Web/Application/IngestService.cs`, `tests/SarifDesk.Web.Tests/Api/IngestTests.cs`.
- Behaviour: ARCHITECTURE §5 end to end: size cap (413), content type (415), read body, SHA-256, duplicate check (200 + `duplicate: true`), `SarifReader.Read` (map `SarifParseException.Code` to the problem), sanitise every string with the §5.2 caps, then per run: advisory lock, load existing findings for (project, tool), `Lifecycle.Apply`, upsert findings, insert occurrences, set run counts, commit. Metrics and span from ARCHITECTURE §8.
- Tests: `Upload_SemgrepFixture_Returns201AndCounts`; `Upload_SameBytesTwice_SecondIs200Duplicate_NoNewRows`; `Upload_DemoSequence_ProducesNewFixedRegressed`; `Upload_MultiRun_CreatesTwoRuns`; `Upload_11MiB_Returns413`; `Upload_TextPlain_Returns415`; `Upload_WrongVersion_Returns422`; `Upload_DeepNesting_Returns400`; `Upload_BidiFixture_StoredWithoutControlChars`; `Upload_MarkdownFixture_NoMarkdownStored`; `Upload_TwoConcurrentSameTool_NoDuplicateFindings` (`Task.WhenAll` of two different SARIF bodies sharing results); `Upload_UnknownProject_Returns404`; `Upload_BadCommitQuery_Returns400`; `Upload_5000Results_CompletesUnder5s` (`[Trait("Category","Perf")]`, logs duration, asserts < 15 s to avoid CI flakiness; NFR-004 target recorded in the report).
- Acceptance: `A-NET`.

### [ ] M2-05 Runs, findings, triage, diff and trend endpoints; OpenAPI
- Requirements: FR-006..009, FR-014.
- Files: `src/SarifDesk.Web/Api/RunsEndpoints.cs`, `src/SarifDesk.Web/Api/FindingsEndpoints.cs`, `src/SarifDesk.Web/Application/FindingQueries.cs`, `src/SarifDesk.Web/Application/DiffService.cs`, `src/SarifDesk.Web/Application/TriageService.cs`, `src/SarifDesk.Web/Program.cs` (`AddOpenApi`/`MapOpenApi`), `tests/SarifDesk.Web.Tests/Api/*`.
- Behaviour: API_CONTRACTS §3 and §4 exactly; `q` escaped for `ILIKE`; diff of non-comparable runs → 422.
- Tests: `Findings_FilterByStatusAndLevel_ReturnsMatching`; `Findings_Q_WithPercent_IsLiteral`; `Findings_Order_SeverityThenLastSeen`; `FindingDetail_HasOccurrencesNewestFirst`; `Triage_Update_PersistsStateNoteTimestampAndKey`; `Triage_Note2001Chars_Returns400`; `Triage_SurvivesFixAndRegress`; `Diff_DemoRun1VsRun2_IntroducedAndFixedCorrect`; `Diff_DifferentTools_Returns422`; `Trend_Returns30OldestFirst`; `OpenApi_Document_ListsAllV1Routes`.
- Acceptance: `A-NET`.

**M2 exit gate:** [ ] 5 tasks ticked · [ ] every route in API_CONTRACTS §3 and every code in §2 has at least one integration test (list them in the report) · [ ] QA review `docs/progress/reviews/m2-qa.md` PASS. **STOP.**

---

# M3: Read-only Blazor dashboard (static SSR)

### [ ] M3-01 Cookie login, layout, `SafeLink`, banned-markup test
- Requirements: FR-010, SEC-003, SEC-006, SEC-010, SEC-011.
- Files: `src/SarifDesk.Web/Components/App.razor`, `Routes.razor`, `Layout/*`, `Pages/Login.razor`, `Shared/SafeLink.razor`, `src/SarifDesk.Web/Auth/CookieSetup.cs`, `src/SarifDesk.Web/Program.cs`, `src/SarifDesk.Web/wwwroot/app.css`, `tests/SarifDesk.Web.Tests/Dashboard/LoginTests.cs`, `tests/SarifDesk.Web.Tests/Architecture/BannedApiTests.cs`.
- Behaviour: `AddRazorComponents()` (no interactive render modes), `UseAntiforgery`, cookie scheme per SEC-010, login form posts a key, logout form posts; `returnUrl` must satisfy `Url.IsLocalUrl`. `SafeLink` renders `<a href>` only for absolute http(s) URIs, else `<span>`. Styles only from `app.css` (no inline `style` attributes, CSP).
- Tests: `Login_ValidReadKey_SetsHttpOnlyStrictCookie`; `Login_IngestOnlyKey_Rejected`; `Login_WithoutAntiforgery_Rejected`; `Login_ExternalReturnUrl_RedirectsHome`; `Dashboard_Anonymous_RedirectsToLogin`; `Dashboard_KeyRevoked_SessionEnds`; `Login_SixthAttemptPerMinute_429`; `SafeLink_JavascriptUri_RendersSpan`; `BannedApis_SrcContainsNoMarkupStringOrHtmlRaw` (scans `src/**/*.razor` and `*.cs` text for `MarkupString` and `Html.Raw`).
- Acceptance: `A-NET`.

### [ ] M3-02 Projects page and findings page with filters
- Requirements: FR-009, FR-010.
- Files: `src/SarifDesk.Web/Components/Pages/Projects.razor`, `Pages/Project.razor`, `Shared/Pager.razor`, `Shared/StatusBadge.razor`, `tests/SarifDesk.Web.Tests/Dashboard/ProjectPagesTests.cs`.
- Behaviour: pages call the same Application services as the API (no HTTP self-calls). Filters are a GET form with `[SupplyParameterFromQuery]`; invalid filter values are ignored, not errors. Shows counts per status, a table with level, severity, status, triage, rule, title, location text.
- Tests: `Projects_ListsSeededProjectsWithCounts`; `Project_FilterStatusNew_OnlyNewRows`; `Project_PageBeyondEnd_ShowsEmptyState`; `Project_UnknownSlug_Returns404Page`.
- Acceptance: `A-NET`.

### [ ] M3-03 Finding detail and run diff pages
- Requirements: FR-006, FR-007, FR-010, SEC-003..006.
- Files: `src/SarifDesk.Web/Components/Pages/Finding.razor`, `Pages/Diff.razor`, `tests/SarifDesk.Web.Tests/Dashboard/FindingAndDiffPagesTests.cs`.
- Behaviour: finding detail shows message (preserving newlines with CSS `white-space: pre-wrap`), help link via `SafeLink`, location as text, triage state and note, occurrence history. Diff page has two run pickers (GET form) and the introduced/fixed lists.
- Tests: `Finding_XssFixture_RendersEncoded` (response HTML contains `&lt;img` and no `<img src=x`); `Finding_JavascriptHelpUri_NotALink`; `Finding_PathTraversalUri_RenderedAsTextOnly` (no `href` containing `etc/passwd`); `Diff_DemoRuns_ShowsIntroducedAndFixed`; `Diff_NonComparable_ShowsMessage`.
- Acceptance: `A-NET`.

### [ ] M3-04 Trend chart (hand-rendered SVG)
- Requirements: FR-010.
- Files: `src/SarifDesk.Web/Components/Shared/TrendChart.razor`, `src/SarifDesk.Web/Components/Shared/TrendChartGeometry.cs`, `tests/SarifDesk.Web.Tests/Dashboard/TrendChartTests.cs`.
- Behaviour: pure geometry class maps `TrendPoint[]` to polyline points (open = total, new, fixed series) in a fixed viewBox; component renders `<svg>` with `<title>` and an accessible table fallback. No JS, no chart library, no inline styles.
- Tests: `Geometry_Empty_NoPoints`; `Geometry_SinglePoint_Centered`; `Geometry_ScalesToMax`; `TrendChart_RendersSvgWithTitle`.
- Acceptance: `A-NET`.

**M3 exit gate:** [ ] 4 tasks ticked · [ ] coordinator opens the dashboard with the hostile fixtures loaded and confirms nothing executes (browser console has no CSP violations from app code) · [ ] QA review `docs/progress/reviews/m3-qa.md` PASS. **STOP.**

---

# M4: Demo, documentation, interview readiness

### [ ] M4-01 Dockerfile, compose and `seed-demo`
- Requirements: FR-012, FR-013, NFR-005, NFR-009.
- Files: `Dockerfile`, `.dockerignore`, `docker-compose.yml`, `src/SarifDesk.Web/Cli/AdminCommands.cs` (`seed-demo`), `src/SarifDesk.Web/SarifDesk.Web.csproj` (embed or copy demo fixtures), `tests/SarifDesk.Web.Tests/Cli/SeedDemoTests.cs`, `.env.example`.
- Behaviour: ARCHITECTURE §11. `seed-demo` is idempotent (second run creates no duplicate project or runs, prints a new key only if asked with `--new-key`).
- Tests: `SeedDemo_CreatesProjectRunsAndKey`; `SeedDemo_SecondRun_NoDuplicates`.
- Acceptance: `A-DEMO`.
- DoD: image runs as non-root (`docker compose exec app id -u` ≠ 0, recorded); port bound to `127.0.0.1` only.

### [ ] M4-02 CI hardening: coverage gate, docker build job
- Requirements: NFR-003, SEC-014.
- Files: `.github/workflows/ci.yml`, `coverage.runsettings` (if needed).
- Behaviour: fail CI if Core line coverage < 80 % (parse Cobertura XML with a short inline `python3` step; no new action); add a `docker` job that runs `docker build .` (no push).
- Tests: none new; run the coverage parse script locally against a local coverage file.
- Acceptance: `A-NET` and the local coverage check.

### [ ] M4-03 README with screenshots, quickstart and security notes
- Requirements: NFR-005, NFR-007, SEC-012.
- Files: `README.md`, `docs/screenshots/*.png` (and optional `docs/screenshots/demo.gif`).
- Behaviour: sections: pitch; screenshots (projects, findings with filters, finding detail, diff); quickstart (`cp .env.example .env`, set a password, `docker compose up -d --build`, `docker compose run --rm app seed-demo`, log in); uploading SARIF from Semgrep, Trivy, CodeQL and websec-audit (`curl` example from ARCHITECTURE §9); API summary linking `docs/API_CONTRACTS.md`; security model summary; "Why not DefectDojo or GitHub code scanning?"; limitations (subset only, fallback fingerprint limitation, not production-hardened); licence. Screenshots taken from the seeded demo at 1280×800; if the GIF cannot be recorded by Antigravity, leave a TODO line for the coordinator and say so in the report.
- Tests: `Readme_LinksResolve` is not required; instead run `grep -n "TODO" README.md` and list results in the report.
- Acceptance: `A-NET`.

### [ ] M4-04 `docs/LEARNING.md` interview walkthrough
- Requirements: NFR-008.
- Files: `docs/LEARNING.md`.
- Behaviour: written for someone who knows Python/JS but no C#. For each concept: what it is, where it is used (file and type names), why it was chosen, and one likely interview question with a short answer. Must cover at least: project/solution structure and `.slnx`; `Directory.Build.props` and central package management; nullable reference types; records, `init`, pattern matching, `switch` expressions; `async`/`await`, `Task`, `CancellationToken`; LINQ and `IQueryable` vs `IEnumerable`; dependency injection lifetimes (singleton/scoped/transient) with examples from `Program.cs`; minimal APIs, route groups, endpoint filters, `TypedResults`; validation; problem details; middleware order; authentication vs authorisation, schemes, policies, claims; why SHA-256 is fine for random API keys but not passwords; `FixedTimeEquals`; rate limiting; EF Core: `DbContext`, change tracking, migrations, transactions, unique indexes, the advisory lock and why; `System.Text.Json` and `JsonDocument` depth limits; Blazor static SSR vs interactive modes, Razor encoding and why `MarkupString` is banned; CSP; OpenTelemetry traces/metrics/logs; `TimeProvider` for testable time; xUnit facts/theories, fixtures, `WebApplicationFactory`, Testcontainers; Docker multi-stage builds and non-root images; GitHub Actions. End with "How to explain this project in 60 seconds" and "Ten questions an interviewer may ask about sarifdesk" with answers.
- Tests: none; the coordinator and user review it.
- Acceptance: `A-NET` (unchanged code) and every file path mentioned in LEARNING.md exists (`grep -o 'src/[^ )`]*' docs/LEARNING.md | xargs ls` passes).

### [ ] M4-05 User-written feature: `ruleId` filter (owner: **the user**, not Antigravity)
- Requirements: NFR-008 (critique §4: learning goal).
- Files: `src/SarifDesk.Web/Api/FindingsEndpoints.cs`, `src/SarifDesk.Web/Application/FindingQueries.cs`, `tests/SarifDesk.Web.Tests/Api/FindingsTests.cs`, `docs/NOTES.md` (user's own design notes).
- Behaviour: add the exact-match `ruleId` query filter reserved in API_CONTRACTS §3, with one integration test `Findings_FilterByRuleId_ReturnsOnlyThatRule`. The user writes it by hand with LEARNING.md open; Claude may explain but does not write the code; Antigravity does not touch this task.
- Acceptance: `A-NET`.

### [ ] M4-06 (Stretch, needs D3) Publish `sarifdesk.findings.changed` to hookbastion
- Requirements: FR-015.
- Files: `src/SarifDesk.Data/Entities/NotificationOutbox.cs`, a new migration, `src/SarifDesk.Web/Notifications/*`, `src/SarifDesk.Web/Application/IngestService.cs` (outbox insert in the same transaction), `tests/SarifDesk.Web.Tests/Notifications/*`.
- Behaviour: ARCHITECTURE §9 and API_CONTRACTS §6. `OutboxWorker : BackgroundService` polls every 5 s, claims rows with `FOR UPDATE SKIP LOCKED`, POSTs via a typed `HttpClient` (`HookbastionClient`) with a 10 s timeout, retries with exponential backoff (5 s × 2^n, cap 10 min, max 10 attempts), then leaves `last_error`. Registered only when both settings are present.
- Tests (fake `HttpMessageHandler`, no real hookbastion): `Ingest_WithNewFindings_WritesOutboxRowInSameTransaction`; `Ingest_NoChanges_NoOutboxRow`; `Worker_Success_MarksSent`; `Worker_503_SchedulesRetryWithBackoff`; `Worker_SendsIdempotencyKeyAndBearer`; `Payload_MatchesSchemaV1_NoMessagesOrLocations`; `Worker_NotConfigured_NotRegistered`.
- Acceptance: `A-MIG`.

### [ ] M4-07 Final QA gate
- Requirements: all.
- Files: `docs/progress/reviews/final-qa.md` (written by Claude's `qa-reviewer`), `docs/progress/TASKS.md`.
- Behaviour: Antigravity updates TASKS.md Handoff and stops; the reviewer runs `A-DEMO`, checks every requirement ID against the coverage table below, and reviews security controls SEC-001..014.
- Acceptance: `A-DEMO`; review verdict PASS.

**M4 exit gate:** [ ] M4-01..05, 07 ticked (M4-06 ticked or marked skipped by D3) · [ ] final QA PASS · [ ] user confirms they can explain the code using LEARNING.md. **STOP.**

---

## Requirement coverage

| Requirement | Tasks |
|---|---|
| FR-001 | M2-01, M2-03 |
| FR-002, FR-003 | M1-01, M1-02, M2-04 |
| FR-004 | M1-04, M2-04 |
| FR-005 | M1-05, M2-04 |
| FR-006, FR-007 | M2-04, M2-05, M3-03 |
| FR-008, FR-009 | M2-05, M3-02, M4-05 |
| FR-010 | M3-01..04 |
| FR-011 | M2-04 |
| FR-012, FR-013 | M2-02, M4-01 |
| FR-014 | M2-05 |
| FR-015 | M4-06 (stretch) |
| NFR-001, NFR-002 | M0-01, M0-03 |
| NFR-003 | M0-03, M4-02 |
| NFR-004 | M2-04 |
| NFR-005 | M4-01, M4-03 |
| NFR-006 | M0-02, M2-01 |
| NFR-007 | M0-03, M4-03 |
| NFR-008 | M4-04, M4-05 |
| NFR-009 | M4-01 |
| NFR-010 | M0-02, M2-03 |
| SEC-001..006 | M1-01..03, M2-04, M3-01, M3-03 |
| SEC-007, SEC-008 | M1-06, M2-02 |
| SEC-009 | M2-03, M3-01 |
| SEC-010, SEC-011 | M0-02, M3-01 |
| SEC-012, SEC-013 | M0-03, M2-02, M4-03 |
| SEC-014 | M0-03, M4-02 |
