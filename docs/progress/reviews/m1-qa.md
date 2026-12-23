# M1 QA review: SARIF core (branch t3/m1-sarif-core, head bd1b6a2)

Verdict: **PASS WITH FIXES** (approve with fixes). No blockers, no majors. The fixes below are minor.

## Verification (run in this review, .NET SDK 10.0.405)
| Check | Result |
|---|---|
| `dotnet build -warnaserror` | 0 warnings, 0 errors |
| `dotnet test` | 101 passed, 0 failed, 0 skipped (Core 95, Web 6) |
| `dotnet format --verify-no-changes` | exit 0 |
| Core coverage (XPlat Code Coverage) | **line 89.3 %**, branch 84.0 % (gate: line >= 80 %) |
| Fixtures | 34,920 bytes; README covers every `.sarif` file; fictional |
| `quality.sh --reuse` | format, test, build, gitleaks, trivy PASS; semgrep FAIL: 3 findings, all mutable action tags in `.github/workflows/ci.yml` (not in this diff; AGENTS §5 names `@v4`) |
| History grep (home paths, emails, key-shaped strings) | only fake test keys and co-author trailers |
| Plan-listed tests | all M1-01..06 names present |

Hostile probes (scratch copy, since deleted): empty, BOM only, double BOM, UTF-16, array/null root, trailing data,
lone surrogates (value, version, key, duplicate key, fingerprint key), raw 0xFF (value, level, severity, tags,
fingerprint key, duplicate key), duplicate keys (plain and escaped), `1e400`, 5001 rules: all map to a
`SarifParseException` code. A 0xFF or other junk in an ignored property is accepted, which is harmless.
300,000 random byte mutations of the fixtures, including fingerprinting of accepted inputs: no unhandled exception.
API keys: non-canonical last character, padding, whitespace, `+` and `/` are all rejected. CSPRNG and FixedTimeEquals confirmed by reading.
`Lifecycle.Apply` matches all §5.4 rows; triage is independent of status, so it is correctly absent.

## Findings

### 1. minor: a tool name or rule ID made only of control/bidi characters is accepted
`src/SarifDesk.Core/Sarif/SarifReader.cs:104` (tool name), `:204` and `:345` (rule ID).
`"name":"\u0001\u202e"` passes `IsNullOrWhiteSpace`; after SEC-004 cleaning it is empty, so M2 would store an
empty `tool_name`, and all such tools would share one lifecycle scope. Reproduced.
```csharp
[Fact]
public void Read_ToolNameOnlyControlChars_ThrowsMissingToolName()
{
    var json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"\u0001\u202e"}}}]}"""u8.ToArray();
    Assert.Equal("missing-tool-name", Assert.Throws<SarifParseException>(() => SarifReader.Read(json, new())).Code);
}
```

### 2. minor: one oversized text element erases the whole string on truncation
`src/SarifDesk.Core/Text/Sanitizer.cs:83-91`. If the first grapheme exceeds the budget (`a` plus 2,000 combining
marks), `Clean(x, 1024)` returns only the ellipsis. Messages or fingerprint values that differ after it get the
same fingerprint, so findings merge. Reproduced for both. Needs crafted input. Fix: fall back to rune-boundary
truncation when a single element does not fit.
```csharp
[Fact]
public void Clean_OversizedFirstElement_KeepsContent()
    => Assert.True(Sanitizer.Clean("a" + new string('\u0301', 2000), 10).Length > 1);
```

### 3. minor: fingerprint depends on input order when two keys clean to the same text
`src/SarifDesk.Core/Findings/Fingerprinter.cs:62-67`. Keys `a` and `a\u0001` both become `a`; the stable sort keeps
document order, so swapping them changes the hash. Reproduced. Fix: `.ThenBy(pair => pair.Value, StringComparer.Ordinal)`.
```csharp
[Fact]
public void Compute_KeysEqualAfterCleaning_OrderDoesNotMatter()
{
    static SarifResult R(params (string K, string V)[] e) => new("r", "error", "m", null,
        e.ToDictionary(x => x.K, x => x.V), new Dictionary<string, string>());
    Assert.Equal(Fingerprinter.Compute("T", "r", R(("a", "1"), ("a\u0001", "2"))),
                 Fingerprinter.Compute("T", "r", R(("a\u0001", "2"), ("a", "1"))));
}
```

### 4. minor (test gaps): mutations that survive all 95 Core tests
| Mutation | Where | Missing test |
|---|---|---|
| `totalResults = count` instead of `+=` | SarifReader.cs:251 | SEC-002 "results per log (sum)": two runs that only together exceed the cap |
| sort descending | Fingerprinter.cs:66 | known vector with two keys, to pin §5.3 ordinal order |
| no tool-name sanitising | Fingerprinter.cs:31 | long or control-bearing tool name |
| no 1,024 cap on fallback message | Fingerprinter.cs:52 | §5.2 cap on fingerprint input |
| comments disallowed | SarifReader.cs:39 | commented JSON |

Also no test asserts `ToolVersion`, `ToolUri` or `ExecutionSuccessful` (SarifRun line coverage 62 %), which are §5.1 rows.
Highest value first:
```csharp
[Fact]
public void Read_ResultsAcrossRunsExceedCap_Throws()
{
    var run = """{"tool":{"driver":{"name":"T"}},"results":[{"ruleId":"r"},{"ruleId":"r"}]}""";
    var json = Encoding.UTF8.GetBytes($$"""{"version":"2.1.0","runs":[{{run}},{{run}}]}""");
    var ex = Assert.Throws<SarifParseException>(() => SarifReader.Read(json, new SarifLimits { MaxResults = 3 }));
    Assert.Equal("too-many-results", ex.Code);
}
```
(This one passes on current code; it closes the gap.) Other surviving mutation, `Length !=` loosened in
`ApiKeyFormat.TryParse`, is equivalent (decode still rejects).

### 5. nit
- `Fingerprinter.cs:36,74`: values may contain `\n`, so `{a:"1\nb=2"}` and `{a:"1",b:"2"}` hash alike. This follows §5.3 as written; architect's call for a `v2`.
- `ApiKeyFormat.cs:77`: `Verify([], [])` is true; consider requiring 32 bytes.
- `Sanitizer.cs`: U+061C (Arabic letter mark) is not stripped; SEC-004 does not list it.
- `docs/progress/TASKS.md`: the stale HOLD section was removed, but AGENTS §7 asks for a Handoff update with M1 results.

## For M2
- The reader returns raw strings by design. M2-04 must run `Sanitizer.Clean` with the §5.2 caps on every stored string,
  using the same 255-character cleaning for tool name and rule ID as `Fingerprinter`.
- `startLine`/`startColumn` may be zero or negative; decide whether to null them before persistence.

## Unverified
- Peak memory and time on a 10 MiB worst-case body (M2 ingest, NFR-004).
- Behaviour against real scanner output (fixtures are hand-written).

## Re-check (head e060ecf, commits 1b7a1f5..4f1a6b6 and e060ecf)

Gate verdict: **PASS**.

- `dotnet build -warnaserror`: 0 warnings, 0 errors. `dotnet test`: 115 passed, 0 failed (Core 109, Web 6). `dotnet format --verify-no-changes`: exit 0.
- Core coverage: **line 90.4 %**, branch 85.3 %.
- `quality.sh` and the random-mutation fuzz run were not repeated.

Mutations in a scratch copy (since deleted); every one now fails at least one test:

| Item | Mutation | Failing test(s) |
|---|---|---|
| Finding 1 | revert tool name, driver rule ID, result rule ID checks (each) | `Read_ToolNameOnlyControlChars_…`, `Read_DriverRuleIdOnlyControlChars_…`, both `Read_RuleIdOnlyControlChars…` |
| Finding 2 | remove oversized-element fallback; remove surrogate back-off | `Clean_OversizedFirstElement…` |
| Finding 3 | remove `ThenBy` | `Compute_KeysEqualAfterCleaning_…` |
| Finding 4 | results sum, sort direction, tool-name cleaning, message cap, comment skipping, ToolVersion, ToolUri, ExecutionSuccessful | one dedicated test each |
| Nits | revert U+061C; revert 32-byte check | `Clean_BidiOverride_Removed`; `Verify_EmptyHashes_False` |

Sanitizer: truncation inside an oversized first element backs off before a high surrogate, so no pair is split.
Fingerprinter: ordinal sort by cleaned key then cleaned value matches the new §5.3 wording; SEC-004 matches the stripped set.
A control-only `ruleId` now falls back to `ruleIndex`, else `result-without-rule`, which is consistent with §5.1.

Residual (nit, from reading the code, not gating): the fallback applies only when nothing was kept
(`Sanitizer.cs:96`). With an oversized **second** element (`x` plus `a` and 2,000 combining marks) the result
is still `x…`, so such crafted values can collide. Using the code-unit truncation whenever the next element
exceeds the whole budget, or always filling the remaining budget, would close it.

The TASKS.md Handoff nit remains with the coordinator.
