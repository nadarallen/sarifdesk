# Learning `sarifdesk`: A Python/JS Developer's Guide to C# & .NET 10

This guide walks through how `sarifdesk` is built, written for someone comfortable with Python or JavaScript who is new to C# and .NET 10. Every concept below is anchored in the actual codebase—no generic textbook examples—and ends with an interview question you can answer out loud.

---

## 1. Project & Solution Structure (`.slnx`)

**What it is:** In Python you have a `pyproject.toml` and packages; in JS/TS you have `package.json` and workspaces. In .NET, a **project** (`.csproj`) compiles into one assembly (a `.dll`), and a **solution** (`.slnx`) groups projects together so your IDE and `dotnet build` know how they relate. `.slnx` is the new XML-based solution format in .NET 9/10, replacing the old noisy `.sln` GUID format.

**Where it is used:** `SarifDesk.slnx` groups five projects:
- `src/SarifDesk.Core/SarifDesk.Core.csproj` — pure domain logic (SARIF parsing, fingerprinting, lifecycle, key format). Zero database or web dependencies.
- `src/SarifDesk.Data/SarifDesk.Data.csproj` — EF Core `SarifDeskDbContext`, entities, and migrations. Depends on `Core`.
- `src/SarifDesk.Web/SarifDesk.Web.csproj` — ASP.NET Core minimal APIs, Blazor SSR pages, auth, CLI. Depends on `Core` and `Data`.
- `tests/SarifDesk.Core.Tests/SarifDesk.Core.Tests.csproj` and `tests/SarifDesk.Web.Tests/SarifDesk.Web.Tests.csproj`.

```xml
<Solution>
  <Folder Name="/src/">
    <Project Path="src/SarifDesk.Core/SarifDesk.Core.csproj" />
    <Project Path="src/SarifDesk.Data/SarifDesk.Data.csproj" />
    <Project Path="src/SarifDesk.Web/SarifDesk.Web.csproj" />
  </Folder>
```

**Why it was chosen (and its cost):** Splitting `Core` from `Data` and `Web` enforces a clean dependency boundary: `Core` can be unit-tested in milliseconds without Docker or ASP.NET. The cost is extra `.csproj` boilerplate and project references, though `.slnx` keeps the solution file readable.

**Interview question:** *Why did you split `SarifDesk.Core` out from `SarifDesk.Web` instead of putting everything in one project?*
> "Keeping `SarifDesk.Core` free of ASP.NET and EF Core dependencies lets us run pure unit tests on SARIF parsing, fingerprinting, and lifecycle state transitions in under a second without spinning up PostgreSQL. It also makes it impossible for domain logic to accidentally depend on HTTP context or database state."

---

## 2. `Directory.Build.props` & Central Package Management

**What it is:** Think of `Directory.Build.props` as a shared `pyproject.toml` `[tool.ruff]` / `tsconfig.json` that MSBuild automatically applies to every `.csproj` in the directory tree. `Directory.Packages.props` (Central Package Management, or CPM) is like a single `requirements.txt` or root `package.json` that pins dependency versions in one place so two projects cannot drift to different versions of EF Core.

**Where it is used:** `Directory.Build.props` enables .NET 10, nullable reference types, implicit usings, strict analyzers (`AnalysisLevel` = `latest-recommended`), and XML doc generation. `Directory.Packages.props` sets `<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>` and pins every NuGet package.

```xml
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
  <AnalysisLevel>latest-recommended</AnalysisLevel>
  <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
```

**Why it was chosen (and its cost):** With `TreatWarningsAsErrors` (or `-warnaserror` in CI) and `EnforceCodeStyleInBuild`, style and analyzer warnings fail the build just like `ruff` + `mypy --strict` in CI. The cost is that you must write `///` doc comments on public types in `src/` (suppressed in `*.Tests` via `NoWarn` `CS1591`).

**Interview question:** *How do you prevent version drift and enforce code quality across multiple .NET projects?*
> "We use Central Package Management in `Directory.Packages.props` so every package version is declared once, and `Directory.Build.props` to turn on nullable reference types, `latest-recommended` analyzers, and code-style enforcement across all five projects."

---

## 3. Nullable Reference Types (NRTs)

**What it is:** In Python, `None` can sneak into any variable unless you run `mypy` or `pyright`. In JS, `undefined` and `null` are everywhere unless TypeScript `strictNullChecks` is on. C# with `<Nullable>enable</Nullable>` works like TypeScript's `strictNullChecks`: `string` cannot be `null`, while `string?` might be `null`, and the compiler forces you to check before dereferencing.

**Where it is used:** Every file in `src/`. For example, in `src/SarifDesk.Core/Sarif/SarifModels.cs`, `SarifRule` marks `Id` as `string` (required) and `ShortDescription` or `HelpUri` as `string?` (optional). In `src/SarifDesk.Web/Application/KeyService.cs`, `[NotNullWhen(true)]` tells the compiler that if `IsValidName(name)` returns `true`, `name` is non-null afterward.

```csharp
public sealed record SarifRule(
    string Id,
    string? Name,
    string? ShortDescription,
    string? FullDescription,
    string? HelpUri,
```

**Why it was chosen (and its cost):** Untrusted SARIF JSON has many optional fields. NRTs catch `NullReferenceException` bugs at compile time instead of in production. The cost is occasional null-forgiving operators (`!`) or `[NotNullWhen]` attributes when the compiler cannot infer your guard.

**Interview question:** *How do nullable reference types in C# compare to TypeScript's `strictNullChecks`?*
> "They solve the same problem at compile time: `string` means non-null and `string?` means potentially null, and the compiler warns if you dereference a `string?` without checking. Unlike TypeScript, C# also has flow-analysis attributes like `[NotNullWhen(true)]` so helper methods can narrow nullability for the caller."

---

## 4. Records, `init`, Pattern Matching & `switch` Expressions

**What it is:**
- A `record` is an immutable data class with value-based equality (like Python `@dataclass(frozen=True)`).
- `init` properties can only be set during object construction, not mutated later.
- `switch` expressions and pattern matching replace verbose `if/elif` chains with exhaustive, expression-based matching (like Python 3.10 `match/case`, but checked by the compiler).

**Where it is used:** `src/SarifDesk.Core/Sarif/SarifModels.cs` uses `public sealed record` for `SarifLog`, `SarifRun`, `SarifRule`, and `SarifResult`. `src/SarifDesk.Core/Findings/Lifecycle.cs` uses a `switch` statement over `FindingStatus` to compute state transitions (`New`, `Open`, `Fixed`, `Regressed`).

```csharp
public sealed record SarifLog(IReadOnlyList<SarifRun> Runs);
```

**Why it was chosen (and its cost):** Immutable records make domain models safe to pass around without defensive copying, and value equality makes assertions in tests trivial. The cost is that updating a record requires `with` expressions (creating a copy), which is why EF Core entities in `src/SarifDesk.Data/Entities/` are regular mutable classes instead.

**Interview question:** *Why did you use `record` types in `SarifDesk.Core` but regular classes for EF Core entities in `SarifDesk.Data`?*
> "In `SarifDesk.Core`, `SarifLog` and `SarifResult` are pure immutable DTOs, so `record` gives us value equality and `init`-only safety for free. EF Core entities need parameterless constructors and mutable properties for change tracking and proxy/snapshot updates, so regular classes fit better there."

---

## 5. `async`/`await`, `Task`, and `CancellationToken`

**What it is:** Just like `async`/`await` in Python (`asyncio`) or JS (`Promise`), C# `async` methods return a `Task` (or `Task<T>`) and yield the thread while waiting on I/O (PostgreSQL queries, HTTP). Unlike JS `Promise`s, .NET passes a `CancellationToken` down the call stack so if a client disconnects or a request times out, the database query is cancelled immediately.

**Where it is used:** Every endpoint and service method, such as `KeyService.CreateAsync` in `src/SarifDesk.Web/Application/KeyService.cs` and `FindingsEndpoints.ListAsync` in `src/SarifDesk.Web/Api/FindingsEndpoints.cs`.

```csharp
public async Task<string> CreateAsync(string name, KeyScope scopes, CancellationToken cancellationToken = default)
```

**Why it was chosen (and its cost):** Thread-pool starvation happens fast if you block on I/O (`.Result` or `.Wait()`), and `CancellationToken` prevents wasted DB work when clients abort. The cost is threading `CancellationToken` through every async signature.

**Interview question:** *What is `CancellationToken` and why do you pass it into EF Core queries?*
> "It's a cooperative cancellation signal—similar to `AbortSignal` in JS `fetch`. When an HTTP client disconnects, ASP.NET Core cancels `HttpContext.RequestAborted`, and passing that token into EF Core tells Npgsql to cancel the in-flight PostgreSQL query instead of wasting database CPU."

---

## 6. LINQ and `IQueryable` vs `IEnumerable`

**What it is:** LINQ (`.Where(...)`, `.Select(...)`, `.OrderBy(...)`) is C#'s equivalent of Python list comprehensions / `itertools` or JS `.filter().map()`. The crucial distinction is:
- `IEnumerable<T>` executes **in memory** on objects already loaded.
- `IQueryable<T>` builds an **expression tree** that EF Core translates into SQL (`WHERE`, `ORDER BY`, `LIMIT`) and executes inside PostgreSQL.

**Where it is used:** `src/SarifDesk.Web/Application/FindingQueries.cs` builds an `IQueryable<Finding>` with optional filters (`status`, `triage`, `level`, `tool`, `q`) before calling `.ToListAsync(cancellationToken)`. Meanwhile, `src/SarifDesk.Web/Application/KeyService.cs` uses `IEnumerable` LINQ in memory to convert `KeyScope` flags into lowercase strings.

```csharp
Scopes = new[] { KeyScope.Ingest, KeyScope.Read, KeyScope.Triage }
    .Where(scope => scopes.HasFlag(scope))
    .Select(scope => scope.ToString().ToLowerInvariant())
```

**Why it was chosen (and its cost):** `IQueryable` lets you compose dynamic filters cleanly without string-concatenating SQL, while still running `OFFSET`/`LIMIT` and `WHERE` in Postgres. The cost is that calling a C# method EF Core cannot translate into SQL inside an `IQueryable` throws at runtime.

**Interview question:** *What happens if you accidentally cast an `IQueryable<Finding>` to `IEnumerable<Finding>` before calling `.Where(...)`?*
> "EF Core would pull the entire `findings` table into .NET memory and filter it in C# instead of sending a `WHERE` clause to PostgreSQL. Keeping the query as `IQueryable<T>` until `.ToListAsync()` ensures filtering and paging happen in the database."

---

## 7. Dependency Injection Lifetimes (Singleton, Scoped, Transient)

**What it is:** ASP.NET Core has a built-in DI container (no manual wiring like Python FastAPI `Depends` everywhere). Every service has a lifetime:
- **Singleton:** One instance for the whole app lifetime (like a module-level global).
- **Scoped:** One instance per HTTP request (like a request-scoped DB session).
- **Transient:** New instance every time it is requested.

**Where it is used:** In `src/SarifDesk.Web/Program.cs`:
- `TimeProvider.System` and `AuthFailureLimiter` are **Singletons** (stateless clock; shared in-memory sliding-window counter across requests).
- `SarifDeskDbContext`, `KeyService`, `IngestService`, `FindingQueries`, `TriageService`, and `DiffService` are **Scoped** (one DB context/transaction per HTTP request).

```csharp
builder.Services.AddSingleton(TimeProvider.System);
...
builder.Services.AddSingleton<AuthFailureLimiter>();
...
builder.Services.AddScoped<KeyService>();
builder.Services.AddScoped<IngestService>();
```

**Why it was chosen (and its cost):** `DbContext` is not thread-safe and tracks changes per request, so it *must* be Scoped. `AuthFailureLimiter` tracks failed IPs across requests, so it *must* be Singleton. Injecting a Scoped service into a Singleton causes a captive-dependency bug, which ASP.NET Core catches at startup in Development.

**Interview question:** *Why is `AuthFailureLimiter` registered as a Singleton while `IngestService` is Scoped?*
> "`AuthFailureLimiter` holds an in-memory rate-limit dictionary that must be shared across all incoming requests, so it has to be a Singleton. `IngestService` depends on `SarifDeskDbContext`, which represents a single unit of work per HTTP request and isn't thread-safe, so it must be Scoped."

---

## 8. Minimal APIs, Route Groups, Endpoint Filters & `TypedResults`

**What it is:** Minimal APIs are ASP.NET Core's lightweight alternative to heavy MVC Controllers—very similar to Python's FastAPI or Express.js route handlers. You map routes directly to static methods (`MapGet`, `MapPost`, `MapPatch`), group them with `MapGroup("/api/v1")`, and return `TypedResults` (or `IResult`) so OpenAPI metadata knows the exact response types.

**Where it is used:** `src/SarifDesk.Web/Api/FindingsEndpoints.cs`, `src/SarifDesk.Web/Api/ProjectsEndpoints.cs`, and `src/SarifDesk.Web/Api/RunsEndpoints.cs`.

```csharp
api.MapGet("/projects/{slug}/findings", ListAsync)
    .RequireAuthorization(ScopePolicies.Read)
    .Produces<Page<FindingSummary>>()
    .ProducesValidationProblem()
    .ProducesProblem(StatusCodes.Status404NotFound);
```

**Why it was chosen (and its cost):** Less ceremony than Controllers, explicit authorization policies per route, and native OpenAPI schema generation (`/openapi/v1.json`) via `.Produces<T>()`.

**Interview question:** *How do ASP.NET Core minimal APIs compare to FastAPI or Express?*
> "They feel very similar to FastAPI: you bind route parameters, query strings, and DI services directly as function parameters, and attach auth policies or OpenAPI metadata with fluent methods like `.RequireAuthorization()` and `.Produces<T>()`."

---

## 9. Validation & Problem Details (RFC 9457)

**What it is:** Instead of ad-hoc `{ "error": "bad input" }` JSON, `sarifdesk` returns standard **Problem Details** (`application/problem+json`) with `type`, `title`, `status`, and `detail`. Invalid query parameters or JSON bodies return `400` / `422` validation problems.

**Where it is used:** `src/SarifDesk.Web/Program.cs` registers `builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = Problems.Customize)` and `builder.Services.AddValidation()`. `src/SarifDesk.Web/Api/Problems.cs` customizes problem responses consistently.

**Why it was chosen (and its cost):** Clients (CI scripts, UI) get a predictable error shape on every 4xx/5xx, and `ThrowOnBadRequest = false` ensures malformed JSON turns into a clean 400 Problem Details response instead of an unhandled exception.

**Interview question:** *Why return RFC 9457 Problem Details instead of custom error JSON?*
> "Problem Details gives every error—whether from model binding, validation, or a 404—a standard `type`, `title`, `status`, and `detail` shape. That means CLI callers and tests can parse errors uniformly without guessing per-endpoint formats."

---

## 10. Middleware Order

**What it is:** Just like Express.js or ASGI middleware, ASP.NET Core middleware forms a pipeline: requests flow down through `app.Use...()` in registration order, and responses flow back up. Order is critical for security.

**Where it is used:** `src/SarifDesk.Web/Program.cs`:
1. `UseMiddleware<SecurityHeadersMiddleware>()` — registers `OnStarting` headers early so even error responses get CSP.
2. `UseExceptionHandler()` & `UseStatusCodePages(...)` — catches exceptions and formats 4xx/5xx.
3. `UseStaticFiles()` — serves `app.css` without hitting auth.
4. `AuthFailureLimiter` (on `/api` only) — **before** `UseAuthentication()`, so blocked IPs never trigger a database key lookup!
5. `UseAuthentication()` → `UseAuthorization()` → `UseAntiforgery()` → `UseRateLimiter()`.

```csharp
// Before authentication, so a blocked client causes no key lookup.
var authFailures = app.Services.GetRequiredService<AuthFailureLimiter>();
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api"),
    branch => branch.Use(next => context => authFailures.InvokeAsync(context, next)));
app.UseAuthentication();
```

**Why it was chosen (and its cost):** Putting `AuthFailureLimiter` before `UseAuthentication()` prevents brute-force callers from exhausting database connections. Putting `SecurityHeadersMiddleware` first ensures CSP is never stripped by an error-handler reset.

**Interview question:** *Why does `AuthFailureLimiter` run before `UseAuthentication()` in `Program.cs`?*
> "If an IP is already rate-limited for too many failed sign-ins, we want to reject it immediately in memory before `ApiKeyAuthenticationHandler` ever touches PostgreSQL to look up a key."

---

## 11. Authentication vs Authorisation, Schemes, Policies & Claims

**What it is:**
- **Authentication** ("who are you?"): handled by **schemes**. `sarifdesk` has two: `ApiKey` (`src/SarifDesk.Web/Auth/ApiKeyAuthenticationHandler.cs`) for `/api/*` Bearer tokens, and `Cookies` (`src/SarifDesk.Web/Auth/CookieSetup.cs`) for the Blazor dashboard.
- **Claims**: key-value pairs on the authenticated user (`scope`, `key_id`, `key_uid`).
- **Authorisation** ("what can you do?"): **policies** (`ScopePolicies.Read`, `ScopePolicies.Triage`, `ScopePolicies.Ingest`, `ScopePolicies.Dashboard` in `src/SarifDesk.Web/Auth/ScopePolicies.cs`) that check those claims.

**Why it was chosen (and its cost):** Separating schemes lets the API stay stateless (Bearer token) while the browser dashboard uses an `HttpOnly`, `SameSite=Strict` cookie.

**Interview question:** *How does `sarifdesk` keep API authentication separate from dashboard authentication?*
> "We register two authentication schemes: `ApiKeyAuthenticationHandler` only inspects `Authorization: Bearer` on `/api` paths, while `CookieSetup` manages an `HttpOnly` `SameSite=Strict` cookie for Blazor pages. Authorization policies then require specific `scope` claims."

---

## 12. Why SHA-256 Is Fine for Random API Keys (Not Passwords) & `FixedTimeEquals`

**What it is:** Passwords are human-chosen and low-entropy, so they need slow, salted hashes (Argon2/bcrypt) to resist offline brute-forcing. `sarifdesk` API keys (`sdk_<keyId>_<secret>`) are generated from a cryptographic RNG with high entropy, so a fast SHA-256 hash (`src/SarifDesk.Core/Keys/ApiKeyFormat.cs`) cannot be brute-forced.

When comparing hashes, `CryptographicOperations.FixedTimeEquals` compares every byte in constant time so attackers cannot use timing side-channels to guess bytes.

**Where it is used:** `src/SarifDesk.Core/Keys/ApiKeyFormat.cs` and `src/SarifDesk.Web/Application/KeyService.cs`.

**Interview question:** *Why use SHA-256 for API keys here when password storage requires Argon2 or bcrypt?*
> "Passwords have low entropy, so you need a slow, salted KDF to slow down offline guessing. Our API keys are high-entropy random secrets, so SHA-256 is irreversible in practice and fast enough to verify on every API request—and we compare the hashes with `FixedTimeEquals` to avoid timing leaks."

---

## 13. Rate Limiting

**What it is:** ASP.NET Core's built-in rate limiter (`Microsoft.AspNetCore.RateLimiting`) throttles requests per key (`ApiPerMinute` = 120, `IngestPerMinute` = 10), while `src/SarifDesk.Web/Auth/AuthFailureLimiter.cs` throttles failed sign-ins (`401`/`403`) per client IP (`AuthFailuresPerMinute` = 20).

**Where it is used:** `src/SarifDesk.Web/Api/RateLimiting.cs` and `src/SarifDesk.Web/Auth/AuthFailureLimiter.cs`.

**Interview question:** *Why have a separate `AuthFailureLimiter` in addition to the built-in per-key rate limiter?*
> "The per-key rate limiter only works after a key is authenticated. Unauthenticated callers sending bad keys would bypass it, so `AuthFailureLimiter` tracks `401`/`403` responses per client IP before authentication runs."

---

## 14. EF Core: `DbContext`, Change Tracking, Migrations, Transactions, Unique Indexes & Advisory Locks

**What it is:** Entity Framework Core (EF Core) is .NET's ORM (like SQLAlchemy in Python or Prisma in JS).
- **`SarifDeskDbContext`** (`src/SarifDesk.Data/SarifDeskDbContext.cs`): the database session.
- **Change tracking**: EF Core remembers what you loaded and generates minimal `UPDATE`s on `SaveChangesAsync()`.
- **Migrations**: versioned schema scripts (`src/SarifDesk.Data/Migrations/`).
- **Transactions & Advisory Locks**: In `src/SarifDesk.Web/Application/IngestService.cs`, ingesting a SARIF run opens a transaction and acquires a PostgreSQL transaction-scoped advisory lock:

```csharp
$"SELECT pg_advisory_xact_lock(hashtextextended({lockName}, 0))", cancellationToken);
```

**Why it was chosen (and its cost):** Two CI jobs pushing SARIF for the same `(project, tool)` at the same time would race when computing `New` / `Fixed` / `Regressed` lifecycle transitions. `pg_advisory_xact_lock` serializes ingests per `(project, tool)` inside Postgres and automatically releases when the transaction commits or rolls back.

**Interview question:** *Why does `IngestService` use `pg_advisory_xact_lock` instead of a C# `SemaphoreSlim`?*
> "A `SemaphoreSlim` only locks within one process, which breaks if you run multiple app instances. `pg_advisory_xact_lock` coordinates across all instances inside PostgreSQL and automatically releases when the transaction ends."

---

## 15. `System.Text.Json` and `JsonDocument` Depth Limits

**What it is:** `System.Text.Json` is .NET's built-in high-performance JSON parser. `JsonDocument` parses JSON into a read-only DOM without allocating classes for every node, and `JsonDocumentOptions.MaxDepth` rejects deeply nested JSON bombs before they blow the stack.

**Where it is used:** `src/SarifDesk.Core/Sarif/SarifReader.cs` sets `MaxDepth = limits.MaxDepth`, `AllowTrailingCommas = false`, and `AllowDuplicateProperties = false`.

```csharp
var options = new JsonDocumentOptions
{
    MaxDepth = limits.MaxDepth,
    CommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = false,
    AllowDuplicateProperties = false
};
```

**Why it was chosen (and its cost):** SARIF is untrusted input. Capping depth, upload bytes (`SarifLimits`), and result counts protects memory and CPU without pulling in a third-party JSON-schema library.

**Interview question:** *How does `SarifReader` protect against maliciously crafted SARIF JSON?*
> "It enforces strict `JsonDocumentOptions`—including `MaxDepth`, no trailing commas, and no duplicate properties—and caps total runs, rules, results, and string lengths via `SarifLimits`."

---

## 16. Blazor Static SSR vs Interactive Modes, Razor Encoding & Banning `MarkupString`

**What it is:** Blazor can run interactively (WebAssembly or SignalR WebSockets), or in **Static SSR** (Server-Side Rendering) where pages render plain HTML on the server per request—just like Jinja2 in Python or plain server-rendered React/HTML.

**Where it is used:** `src/SarifDesk.Web/Components/App.razor` and `src/SarifDesk.Web/Components/Routes.razor`. Razor automatically HTML-encodes `@value` expressions. `MarkupString` and `Html.Raw` are banned (and enforced by `tests/SarifDesk.Web.Tests/Architecture/BannedApiTests.cs`).

**Why it was chosen (and its cost):** Static SSR means zero client-side Blazor JS bundle, no SignalR circuit state, and works with a strict CSP (`script-src 'self'`). The cost is full-page form posts instead of SPA client-side state.

**Interview question:** *Why use Blazor Static SSR instead of Blazor Server or WebAssembly?*
> "Static SSR renders plain HTML on the server with zero client-side WebAssembly or SignalR overhead, which fits a security-focused triage dashboard and lets us keep a strict `script-src 'self'` CSP."

---

## 17. Content-Security-Policy (CSP)

**What it is:** An HTTP response header telling the browser which scripts, styles, frames, and form targets are allowed.

**Where it is used:** `src/SarifDesk.Web/SecurityHeadersMiddleware.cs`:

```csharp
private const string CspValue =
    "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
```

**Why it was chosen (and its cost):** Even if an XSS bug ever slipped into Razor, `script-src 'self'` blocks inline `<script>` execution, and `frame-ancestors 'none'` prevents clickjacking.

**Interview question:** *What does `frame-ancestors 'none'` and `script-src 'self'` in your CSP buy you?*
> "`script-src 'self'` blocks any inline or third-party scripts from running, and `frame-ancestors 'none'` stops other sites from embedding `sarifdesk` in an iframe for clickjacking."

---

## 18. OpenTelemetry (Traces, Metrics & Logs)

**What it is:** OpenTelemetry (OTel) is the vendor-neutral standard for observability. ASP.NET Core instruments HTTP requests automatically and exports traces/metrics over OTLP (e.g., to Jaeger).

**Where it is used:** `src/SarifDesk.Web/Observability/Telemetry.cs` and `builder.AddSarifDeskTelemetry()` in `src/SarifDesk.Web/Program.cs`.

**Why it was chosen (and its cost):** Gives production-ready tracing and metrics without vendor lock-in or third-party logging frameworks like Serilog.

**Interview question:** *How is observability wired up in `sarifdesk`?*
> "We use `OpenTelemetry.Extensions.Hosting` and `OpenTelemetry.Instrumentation.AspNetCore` in `Telemetry.cs` to export traces and metrics via OTLP, without needing a separate logging framework."

---

## 19. `TimeProvider` for Testable Time

**What it is:** Instead of calling `DateTimeOffset.UtcNow` directly (which makes time-dependent tests flaky or slow), .NET 8+ provides `TimeProvider`. In production we inject `TimeProvider.System`; in tests we inject `FakeTimeProvider` and advance the clock instantaneously.

**Where it is used:** `src/SarifDesk.Web/Program.cs` registers `TimeProvider.System`; `src/SarifDesk.Web/Application/KeyService.cs` and `src/SarifDesk.Web/Auth/AuthFailureLimiter.cs` inject `TimeProvider`.

**Interview question:** *How do you test rate-limit window expiration or key timestamps without `Task.Delay`?*
> "Services inject `TimeProvider` instead of calling `DateTimeOffset.UtcNow`. In tests we pass `FakeTimeProvider` from `Microsoft.Extensions.TimeProvider.Testing` and advance time deterministically."

---

## 20. xUnit Facts/Theories, Fixtures, `WebApplicationFactory` & Testcontainers

**What it is:**
- `[Fact]` = single test case (like `def test_...` in `pytest`).
- `[Theory]` + `[InlineData(...)]` = parameterized test (like `@pytest.mark.parametrize`).
- `WebApplicationFactory<Program>` = boots the real ASP.NET Core app in-memory for integration tests.
- `Testcontainers.PostgreSql` = spins up a real `postgres:17-alpine` Docker container for tests.

**Where it is used:** `tests/SarifDesk.Core.Tests/` for unit tests; `tests/SarifDesk.Web.Tests/Infrastructure/PostgresFixture.cs` and `tests/SarifDesk.Web.Tests/Infrastructure/SarifDeskFactory.cs` for integration tests.

**Interview question:** *Why use Testcontainers with real PostgreSQL instead of SQLite or an in-memory database for integration tests?*
> "SQLite and EF's in-memory provider don't support PostgreSQL-specific features like `pg_advisory_xact_lock`, unique filtered indexes, or `Guid.CreateVersion7` behavior. Testcontainers runs the exact `postgres:17-alpine` image we use in production."

---

## 21. Docker Multi-Stage Builds & Non-Root Images

**What it is:** `Dockerfile` uses two stages: `mcr.microsoft.com/dotnet/sdk:10.0` compiles and publishes the app, then `mcr.microsoft.com/dotnet/aspnet:10.0` copies only `/app/publish` and runs as `USER $APP_UID` (non-root).

**Where it is used:** `Dockerfile` and `docker-compose.yml`.

**Interview question:** *Why use a multi-stage Dockerfile with `USER $APP_UID`?*
> "The runtime image doesn't contain the .NET SDK or source code, which shrinks the image size and attack surface, and running as `$APP_UID` ensures the container process isn't root."

---

## 22. GitHub Actions

**What it is:** `.github/workflows/ci.yml` runs `dotnet restore`, `dotnet build -warnaserror`, `dotnet test`, and `dotnet format --verify-no-changes` on every push and PR.

**Interview question:** *What does your CI pipeline verify?*
> "It runs a strict build with `-warnaserror`, executes both unit and Testcontainers integration tests, and checks formatting with `dotnet format --verify-no-changes`."

---

## 23. Stories from Late Changes (Great for Interviews)

1. **Sign-out failing due to antiforgery token scheme mismatch:** When a user signed in with the cookie scheme, the antiforgery token was bound to that authenticated user. Signing out and immediately rendering or posting a form with a stale token failed validation until sign-out/redirect flow was aligned with the cookie lifecycle.
2. **Revoked key ending a browser session at once:** Because `CookieSetup.cs` hooks `OnValidatePrincipal = ValidatePrincipalAsync`, every dashboard request checks that the underlying `key_uid` in `SarifDeskDbContext` is still active and not revoked. Revoking a key via CLI immediately invalidates active browser sessions—no waiting 8 hours for cookie expiry.
3. **Re-ingesting an older upload (`0002_AllowReingestOfOlderUploads`):** Originally, a unique index on `runs` blocked re-ingesting an older upload with identical content. Migration `src/SarifDesk.Data/Migrations/20261223093349_0002_AllowReingestOfOlderUploads.cs` relaxed that index to non-unique so older scans can be re-uploaded without failing.

---

## 24. Your Next Exercise: M4-05 (`ruleId` Filter)

Task **M4-05** is left for you to implement by hand:
- **What to build:** Add an exact-match `ruleId` query parameter to `GET /api/v1/projects/{slug}/findings`.
- **Files to read first:** `src/SarifDesk.Web/Api/FindingsEndpoints.cs` and `src/SarifDesk.Web/Application/FindingQueries.cs`.
- **Test to write:** Add `Findings_FilterByRuleId_ReturnsOnlyThatRule` in `tests/SarifDesk.Web.Tests/Api/FindingsTests.cs`.

---

## How to explain this project in 60 seconds

> "`sarifdesk` is a self-hosted SARIF 2.1.0 findings-triage service I built in .NET 10, ASP.NET Core, EF Core, PostgreSQL, and static SSR Blazor. CI pipelines upload SARIF scan reports from tools like Semgrep, Trivy, or CodeQL over a Bearer-authenticated minimal API. `SarifDesk.Core` parses the untrusted JSON with strict depth and size limits, normalizes fingerprints, and computes lifecycle transitions—New, Open, Fixed, or Regressed—serialized per project and tool using PostgreSQL advisory locks. Security teams can then sign in to the Blazor dashboard with an `HttpOnly` cookie, filter findings, compare runs, and record triage decisions, all protected by a strict CSP and rate limiting."

---

## Ten questions an interviewer may ask about `sarifdesk`

1. **How do you prevent concurrent SARIF uploads from corrupting finding lifecycle states?**
   > "`IngestService` opens a database transaction and acquires `pg_advisory_xact_lock` keyed on the project and tool, so concurrent uploads for the same tool serialize cleanly inside PostgreSQL."
2. **Why treat SARIF files as untrusted input, and how do you defend against them?**
   > "SARIF files come from external scanners and repositories. We cap upload size, JSON nesting depth (`JsonDocumentOptions.MaxDepth`), and result counts in `SarifReader`, ban `MarkupString`/`Html.Raw`, and enforce a strict `script-src 'self'` CSP."
3. **Why did you choose static SSR Blazor over React or interactive Blazor?**
   > "Static SSR renders plain HTML on the server with zero client-side JS bundle or SignalR state, which keeps the attack surface small and works naturally with `script-src 'self'`."
4. **How do you handle API key revocation for active dashboard sessions?**
   > "`CookieSetup` registers `OnValidatePrincipal`, which checks the key's status in PostgreSQL on dashboard requests, so revoking a key ends the browser session immediately."
5. **Why use `IQueryable<T>` in `FindingQueries`?**
   > "It lets us compose optional filters (`status`, `triage`, `level`, `tool`, `q`) into a single SQL query with `OFFSET`/`LIMIT` executed by PostgreSQL rather than loading rows into memory."
6. **How do you test time-dependent logic like rate limiting?**
   > "We inject `TimeProvider` everywhere instead of calling `DateTimeOffset.UtcNow`, and use `FakeTimeProvider` in tests to advance time deterministically."
7. **Why use Testcontainers instead of an in-memory database?**
   > "In-memory providers don't support PostgreSQL advisory locks or real SQL constraint behavior. Testcontainers runs `postgres:17-alpine` so tests match production."
8. **Why is SHA-256 safe for your API keys?**
   > "The keys are high-entropy random secrets generated with a cryptographic RNG, not human passwords, and we compare hashes using `CryptographicOperations.FixedTimeEquals`."
9. **How do you separate domain logic from web/database concerns?**
   > "`SarifDesk.Core` has zero NuGet dependencies on ASP.NET or EF Core, so parsing, fingerprinting, and lifecycle rules are pure C# and unit-tested in milliseconds."
10. **What happens if a scanner fails mid-run and uploads a partial SARIF file?**
    > "`Lifecycle.Apply` takes `closeAbsent: false` when `ExecutionSuccessful` is `false`, so missing findings are not falsely marked as `Fixed`."
