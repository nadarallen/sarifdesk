# M2 exit-gate QA review (7ef8e00..cde30da, HEAD cde30da)

**Verdict: BLOCK** (one narrow blocker, B1; about 20 lines to fix).

## Verification run by QA
- `dotnet build -m:1 -warnaserror`: 0 warnings, 0 errors.
- `dotnet test -m:1 --no-build`: Core 110/110, Web 129/129 (Testcontainers).
- `dotnet format --verify-no-changes`: exit 0. `dotnet ef migrations has-pending-model-changes`: none.
- Probes and mutations ran on a scratch copy; no source file was edited.
- Mutations, all caught by existing tests: advisory lock removed (2 fail, 3 of 3 runs), duplicate re-check, triage-note sanitiser,
  `_` escaping, revoked check, project-name sanitiser, branch sanitiser, scope removed from trend, scope weakened on run get.
- UNVERIFIED: gitleaks, semgrep, vulnerable-package check, remote CI, container build.

## Routes and scopes (all correct)
| Route | Policy |
|---|---|
| POST /projects; PATCH /findings/{id}/triage | Triage |
| GET /projects, /projects/{slug}, .../runs, .../trend, .../findings, /runs/{id}, /runs/{a}/diff/{b}, /findings/{id} | Read |
| POST /projects/{slug}/runs | Ingest |
| /health/live, /health/ready, /openapi/v1.json | anonymous (per contract) |

Keys: SHA-256 only at rest, `FixedTimeEquals`, dummy hash for unknown IDs, one 401 body, revocation checked.
CLI prints a key once and reports only the exception type on database failure.
No SQL injection found (the one raw statement is parameterised).

## Blocker

### B1. Quadratic sanitising: a small upload pins a CPU for minutes to hours
`src/SarifDesk.Web/Application/IngestService.cs:199` passes the raw `run.ToolName` to `Fingerprinter.Compute`, which cleans the
whole string per result (`src/SarifDesk.Core/Findings/Fingerprinter.cs:27-28`). `IngestService.cs:206-214` likewise cleans
`result.RuleId` (the full `rules[i].id` when `ruleIndex` is used), rule `shortDescription`/`name`, `helpUri` and tags once per result.
`Sanitizer.Clean` processes the whole input before truncating, and the reader does not cap these strings.

Scenario: any ingest key uploads one long shared string referenced by many tiny results. Measured (end to end):
| long field (1 MB) | results | body | time |
|---|---|---|---|
| none (1 KB tool name) | 2,000 | 84 KB | 1.6 s |
| tool name | 2,000 | 1.08 MB | 48.6 s |
| rule id via ruleIndex | 2,000 | 1.08 MB | 75.7 s |
| shortDescription | 2,000 | 1.08 MB | 34.2 s |
Cost is length x results. At about 9 MB and 20,000 results it extrapolates to over an hour per request (not measured),
at 10 requests per minute per key. `Parse` takes no cancellation token, so disconnecting does not stop it.

Fix: clean each shared value once: tool name once per run (pass the cleaned value to `Fingerprinter.Compute`), and rule id,
title, help URI and tags once per rule (cache by rule id). Cleaning is idempotent for values within the cap, but add a test
that fingerprints for over-long tool names and rule ids are unchanged, or note the change (nothing is deployed).
Failing test (IngestTests):
```csharp
[Fact]
public async Task Upload_LongSharedStrings_IsLinear()
{
    var id = new string('a', 1_000_000);
    var results = Enumerable.Range(0, 2000).Select(i => (object)new { ruleIndex = 0, message = new { text = "m" + i } });
    var bytes = Sarif.Log(Sarif.Run("t", results, [new { id }]));
    var sw = Stopwatch.StartNew();
    var response = await client.UploadAsync("demo", bytes);
    Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");   // today: about 75 s
}
```

## Major (needs an architect decision, not a builder deviation)

### M1. Re-introducing a finding is silently dropped when the SARIF bytes match an older upload
`IngestService.cs:41-46,69-74`. Verified: upload A (finding), B (empty), then A again with a new `?commit=` returns 200 and the
finding stays `Fixed`. A revert or a re-added vulnerability with deterministic scanner output never becomes `Regressed`.
FR-011 and ARCHITECTURE §5.4 specify this. Fix options: treat as duplicate only if it matches the latest upload for that
(project, tool), or include commit/branch in the idempotency key. Both change the unique index on `runs`.
Failing test: the A, B, A sequence; assert 201 and status `Regressed`.

### M2. A failed scan closes every finding
`IngestService.cs:133-150`, `src/SarifDesk.Core/Findings/Lifecycle.cs`. Verified: a run with `executionSuccessful:false` and
`results:[]` reports `fixed: 1`. A crashed scanner makes the dashboard look clean. Fix: when `ExecutionSuccessful == false`,
do not mark absent findings `Fixed` (contract §5.4 change). Failing test: that sequence, assert `fixed == 0`.

## Minor
- m1. OpenAPI (`Api/*Endpoints.cs`, `Program.cs:49`), verified from the served document: no bearer security scheme; no error
  responses (contract §3 lists them per route); `TriageUpdate.note` is `required` although optional in §4; `state` is a nullable
  string with no enum. Test: assert `components.securitySchemes`, a 401 on each route, and `note` absent from `required`.
- m2. 403 responses are never rate limited (`Program.cs`: authorization runs before `UseRateLimiter`). Include this in the
  planned failed-auth limiter. Test: `ApiPerMinute=1`, ingest key on a read route twice, expect 429.
- m3. (Not run) JSON routes (create project, triage) keep Kestrel's default body limit of about 30 MB. Cap at about 16 KB.
  Test: a 1 MB triage body expects 413.

## Nit
- A body with a lone surrogate or broken JSON gives 400 `validation-failed` without the `errors` map that contract §2 describes.
- Query enum filters ignore case; `TriageUpdate.state` does not.

## Already decided, not re-litigated
All-or-nothing upload and zero runs 400; same-tool run merge (fix-up); pre-lookup failed-auth rate limit (fix-up).
