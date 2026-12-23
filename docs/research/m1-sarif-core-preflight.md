# M1 (SARIF core) pre-milestone research

- **Slug:** m1-sarif-core-preflight · **Date:** 2026-12-23 · **Author role:** researcher
- **Decision it feeds:** the M1 resume brief for Antigravity (M1-01..06); possible edits to ARCHITECTURE §5
- **Code inspected:** `main` at `439a89b`; `t3/m1-sarif-core` at `f2ad161` plus its uncommitted M1-04 `Fingerprinter`

All URLs were accessed on 2026-12-23. The date beside each source is its publication or last-change date where one was available.

## Summary
- **Recommendation:** keep `System.Text.Json` `JsonDocument`, SDK 10.0.405 and all current pins. No package changes are needed for M1.
- **Fix before merging `t3/m1-sarif-core`:** malformed Unicode in a SARIF string escapes `SarifReader` as `InvalidOperationException` (reproduced). M2 would turn that into a 500.
- **Fix before M1-04 is accepted:** Semgrep writes the literal fingerprint `"requires login"` when logged out, so every hit of one rule collapses into one finding (reproduced). This needs a change to ARCHITECTURE §5.3.
- **Security:** two High `System.Text.Json` DoS advisories were published in December 2026. Runtime 10.0.16 fixes both, and the dev machine has it.
- **CI:** the three `@v4` actions target Node 20, which GitHub scheduled for removal from runners on 2026-09-23. Plan a bump, separate from M1.
- **Confidence:** high on versions, advisories and reproduced bugs; medium on how often real tools hit the less common SARIF shapes.

## Requirements considered
FR-002, FR-003, FR-004, FR-005, SEC-001, SEC-002, SEC-004, SEC-005, SEC-007, SEC-008, SEC-014.

## 1. Versions

| Item | Pinned | Latest seen | Verdict |
|---|---|---|---|
| .NET SDK / runtime | 10.0.405 / 10.0.16 | 10.0.405 / 10.0.16 (2026-12-08), supported to 2028-11-14 [R1] | current |
| ASP.NET Core and EF Core packages | 10.0.16 | 10.0.16 in 10.x; 11.0.1 overall [R2] | current for .NET 10 |
| Npgsql EF provider | 10.0.4 | 10.0.4 in 10.x; 11.0.0 overall [R2] | current for .NET 10 |
| xunit.v3 / VS runner / Test SDK | 4.0.4 / 4.0.2 / 18.13.0 | same [R2] | current |
| coverlet.collector / Testcontainers.PostgreSql | 10.1.1 / 4.17.0 | same [R2] | current |
| TimeProvider.Testing | 10.11.1 | 11.1.0 [R2] | stay on 10.x |
| OpenTelemetry hosting / OTLP exporter | 1.22.0 / 1.22.0 | same [R2] | current |
| OpenTelemetry ASP.NET Core instrumentation | 1.21.0 | 1.22.0 (2026-12-18) [R3] | not an M1 concern |

- .NET 11 packages exist, but the plan targets .NET 10. Nothing found here justifies moving during M1.
- xUnit 4.0.0 (2026-08-14) dropped Microsoft Testing Platform v1 and defaults to v2. Its notes warn about the VSTest target on .NET 10 SDKs [R4]. M0 already passes with `IsTestingPlatformApplication=false`, so **leave that setting alone**.
- `dotnet list package --vulnerable --include-transitive` and `--deprecated`, run today on a scratch copy of `main`, reported nothing for all 5 projects.

## 2. Security advisories

| Advisory | Effect | Fixed in | Relevance to M1 |
|---|---|---|---|
| CVE-2026-128145 / GHSA-jhxf-6qff-p2jg, High 7.5 (2026-12-08) [A1] | Validating crafted JSON or CBOR uses excessive CPU | 10.0.16, 11.0.1 | direct: we parse untrusted JSON |
| CVE-2026-136570 / GHSA-mr7c-36pq-2g89, High 7.5 (2026-12-08) [A2] | Unbounded caching of JSON property names exhausts memory | 10.0.16, 11.0.1 | same library; the advisory does not say which APIs are affected |
| CVE-2026-136567 (2026-12-08) [A3] | NuGet client remote code execution involving package source mapping | SDK 10.0.405 / 10.0.116 | build tooling; already on the fixed SDK |

- `dotnet --list-runtimes` on the dev machine shows only 10.0.16, so it is patched.
- **Scan gap (inference):** `System.Text.Json` comes from the shared framework here, not a package reference. The advisories say to check the *deployed runtime* as well as packages [A1]. A clean `dotnet list package --vulnerable` therefore does not prove the runtime is patched. The runtime version needs its own check; the Docker image in M4 is where this matters most.
- `Sarif.Sdk`, `xunit.v3`, `coverlet.collector` and `Testcontainers.PostgreSql` returned no entries in the GitHub Advisory Database [A4].

## 3. SARIF specification and schema

- The current text is **SARIF 2.1.0 plus Errata 01**, dated 2023-08-28 [S1]. The version string is still `"2.1.0"`, so the reader's check is right.
- Official schema: `https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json` (JSON Schema draft-04) [S2]. Use this as `$schema` in fixtures. Never fetch it at runtime or in tests.

| Spec rule [S1] | Plan or branch today | Impact |
|---|---|---|
| §3.52.4: `rule.id` may identify the rule when `ruleId` is absent | only `ruleId` and `ruleIndex` are read | valid SARIF is rejected as `result-without-rule` (reproduced) |
| §3.27.5: `ruleId` may add components to the rule ID (`CA5350/md5`) | exact match on `ruleId`; `ruleIndex` is ignored when `ruleId` is present | rule title, default level and severity are lost |
| §3.11.7: `message.id` is looked up in the rule's `messageStrings` | `message.id` is discarded by design (§5.1) | message becomes `""` (reproduced), so fallback fingerprints get weaker |
| §3.27.9: `kind` defaults to `fail` | implemented; other kinds are skipped and counted | correct |
| §3.27.10: level comes from the rule default, then `warning` | implemented, except configuration overrides | acceptable subset |
| §3.27.16: use the latest fingerprint version common to both results | all entries are hashed together | adding a `/v2` key changes every finding's identity; document it |

## 4. What real tools emit

- **Semgrep.** For users who are not logged in, `fingerprints["matchBasedId/v1"]` is set to a constant [T1], and that constant is `"requires login"` [T2]. Gated output began in 1.100.0 (December 2024) [T3].
  - The §5.3 algorithm prefers `fingerprints`, so all hits of one rule share one identity. Two results in different files gave **1** distinct fingerprint with the branch code.
  - `semgrep-basic.sarif` uses realistic-looking unique IDs, so current tests cannot catch this.
- **Trivy.** Its SARIF writer sets rule ID, rule index, message, level and locations, and no `partialFingerprints` (file last changed 2026-03-12) [T4]. The planned `trivy-basic.sarif` uses invented `trivy/...` keys. Real Trivy files take the **fallback** path.
- **CodeQL.** `partialFingerprints` always includes `primaryLocationLineHash` [T5]. With `--sarif-group-rules-by-pack`, rules move to `tool.extensions` [T6], which the reader ignores. Findings still import through `ruleId`, without rule metadata.
- **GitHub's limits, for comparison:** 10 MB gzip-compressed, 20 runs per file, 25,000 results per run, 25,000 rules per run [T7]. Our caps (10 MiB raw, 10 runs, 20,000 results, 5,000 rules) are stricter and reasonable.

## 5. Parsing options

| Criterion | A: `JsonDocument` (current) | B: `Sarif.Sdk` 5.10.0 | C: `JsonSerializer` with source generation |
|---|---|---|---|
| Maintenance | in-box, serviced with .NET | active: 5.10.0 on 2026-12-08 [P1] | in-box |
| Dependencies | none | Newtonsoft.Json, TraceEvent and others; targets .NET Standard 2.0 and .NET Framework [P1] | none |
| Security | explicit depth and count caps, known properties only | full object model, larger surface | depth cap; count caps need extra work |
| Trimming / AOT | no serializer metadata needed | not evaluated | designed for it [P2] |
| Fit | already written | breaks AGENTS.md §5 allowed list | rewrite for no M1 gain |

**Keep A.** Source generation solves reflection metadata cost and trimming for `JsonSerializer` [P2]. M1 does not call `JsonSerializer`, and the plan does not call for trimming.

## 6. Reproduced parser behaviour

Run on runtime 10.0.16 against a scratch copy of the branch code, in Release. Timings are single runs, indicative only.

| Input | Result |
|---|---|
| `"\ud800"` (lone surrogate) in `message.text` | **unhandled `InvalidOperationException`** |
| the same in a `fingerprints` key | **unhandled `InvalidOperationException`** |
| raw byte `0xFF` inside a string | **unhandled `InvalidOperationException`** |
| `{"version":"9","version":"2.1.0",...}` | accepted; the last value wins |
| depth 64 / depth 65 with `MaxDepth=64` | accepted / `JsonException` |
| 20,001 results | `too-many-results` |
| 20,000 results, 9.3 MiB | accepted, 152 ms, about 26 MiB allocated |
| 9.7 MiB of `[]` in an unknown property | accepted, 0.7–2.1 s, about 240 MiB allocated |
| one result with 600,000 fingerprint entries (7.9 MiB) | accepted, 603 ms, about 79 MiB allocated |

- **Cause of the exceptions:** `JsonDocument.Parse` accepts these bytes, and the failure comes later at `GetString()` or `prop.Name`. The branch catches only `JsonException`, and only around `Parse`.
- **Duplicates:** `JsonDocumentOptions.AllowDuplicateProperties` defaults to `true`; `false` throws `JsonException` [P3]. On a 600,000-property object it raised parse time from 53 ms to 327 ms. With a lone-surrogate key, `Parse` itself threw `InvalidOperationException`, so the wider catch is needed either way.
- **Allocation:** the count caps run after the whole document is parsed. The 10 MiB body limit is what bounds memory, so M2 must enforce it before reading the body.
- **Sanitizer gaps:** U+061C is in Unicode's `Bidi_Control` set [P4] but not in the SEC-004 list, and it survives `Clean`. Separately, a message that is one huge combining sequence truncates to just `…`; that is harmless.

## 7. CI actions and runners (outside M1's owned files)

- `checkout@v4`, `setup-dotnet@v4` and `upload-artifact@v4` all declare `node20` [C1]. GitHub's notice made Node 24 the default on 2026-06-16 and set Node 20 removal for 2026-09-23 [C2]. M0's CI was green on 2026-12-17, so this is not blocking today.
- Current majors, all on Node 24: `checkout@v7` (7.0.1, 2026-07-20), `setup-dotnet@v6` (6.1.0, 2026-11-03), `upload-artifact@v7` (7.0.2, 2026-10-07) [C1]. AGENTS.md §5 pins `@v4`, so the bump needs coordinator approval.
- `ubuntu-latest` is now Ubuntu 26.04 [C3]. .NET 9 leaves the runner images from 2027-01-04 [C4]. That does not affect us, because CI installs the SDK from `global.json`.

## Recommendations for the brief

1. **Adopt:** in `SarifReader.Read`, map `InvalidOperationException` from JSON string and property-name access to `SarifParseException("malformed-sarif")`, as well as `JsonException`. Cover the whole walk, not just `Parse`. Add tests for a lone surrogate in a value, a lone surrogate in a fingerprint key, and a raw `0xFF` byte.
2. **Adopt (after the §5.3 edit):** ignore a `fingerprints` or `partialFingerprints` entry whose value is blank or exactly `requires login`. If none remain, use the next source. Test: two results, same rule, different files, both `requires login` → two fingerprints.
3. **Adopt:** make fixtures match real tools. Add a logged-out Semgrep case, and remove the invented `partialFingerprints` from `trivy-basic.sarif` so it exercises the fallback path. Keep `partialFingerprints` coverage in the CodeQL fixture.
4. **Adopt:** set `AllowDuplicateProperties = false` in `JsonDocumentOptions`, with a duplicate-`version` test expecting `malformed-sarif`.
5. **Adopt:** keep SDK 10.0.405 / runtime 10.0.16 as the minimum, and record `dotnet --list-runtimes` in the milestone report. The package vulnerability check does not cover the shared runtime.
6. **Adopt:** keep `JsonDocument`. Add no `Sarif.Sdk`, schema validator, source generation or other package. Do not change `IsTestingPlatformApplication` or any pin.
7. **Consider (needs a §5.1 edit):** resolve rules by `ruleId`, then `rule.id`, then `ruleIndex`/`rule.index`. When `ruleId` has no exact match, use a valid index for metadata if that rule's ID is a component-wise prefix.
8. **Consider (needs a SEC-004 edit):** add U+061C to the characters `Sanitizer` removes, with a test.
9. **Consider (separate CI task, not M1):** move to `checkout@v7`, `setup-dotnet@v6` and `upload-artifact@v7`, and update AGENTS.md §5.
10. **Ignore for M1:** .NET 11, OpenTelemetry instrumentation 1.22.0, `tool.extensions` rules, `messageStrings` lookup and configuration overrides. List the last three as known subset limits.

## Facts, inferences and unknowns
- **Facts:** everything with a source tag, and the results in §6.
- **Inferences:** the scan gap in §2; that M2 would return 500 for the unhandled exceptions, since the endpoint does not exist yet.
- **Unknowns:** whether either `System.Text.Json` CVE is reachable through `JsonDocument` specifically; whether the `@v4` actions currently produce warnings in this repo's CI (logs not checked); how common `rule.id`-only results are in practice.

## Sources
- [R1] .NET 10 release metadata, 2026-12-08: https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json
- [R2] NuGet version index, live data (one file per package, same URL pattern): https://api.nuget.org/v3-flatcontainer/xunit.v3/index.json
- [R3] OpenTelemetry ASP.NET Core changelog, 1.22.0 on 2026-12-18: https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/main/src/OpenTelemetry.Instrumentation.AspNetCore/CHANGELOG.md
- [R4] xUnit v3 4.0.0 release notes, 2026-08-14: https://xunit.net/releases/v3/4.0.0
- [A1] CVE-2026-128145, 2026-12-08: https://github.com/advisories/GHSA-jhxf-6qff-p2jg
- [A2] CVE-2026-136570, 2026-12-08: https://github.com/advisories/GHSA-mr7c-36pq-2g89
- [A3] .NET 10.0.16 release notes, 2026-12-08: https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.16/10.0.16.md
- [A4] GitHub Advisory Database, NuGet, live data: https://github.com/advisories?query=ecosystem%3Anuget
- [S1] SARIF 2.1.0 plus Errata 01, 2023-08-28: https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/sarif-v2.1.0-errata01-os-complete.html
- [S2] SARIF schema, 2023-08-28: https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json
- [T1] Semgrep SARIF writer, last changed 2026-11-17: https://github.com/semgrep/semgrep/blob/develop/src/osemgrep/reporting/Sarif_output.ml
- [T2] Semgrep gated-data constant, copyright 2024, change date not checked: https://github.com/semgrep/semgrep/blob/develop/src/osemgrep/reporting/Gated_data.ml
- [T3] Semgrep issue 10734, 2024-12-16: https://github.com/semgrep/semgrep/issues/10734
- [T4] Trivy SARIF writer, last changed 2026-03-12: https://github.com/aquasecurity/trivy/blob/main/pkg/report/sarif.go
- [T5] CodeQL SARIF output, undated live page: https://docs.github.com/en/code-security/reference/code-scanning/codeql/codeql-cli/sarif-output
- [T6] CodeQL `database analyze`, undated live page: https://docs.github.com/en/code-security/reference/code-scanning/codeql/codeql-cli-manual/database-analyze
- [T7] GitHub SARIF support, undated live page: https://docs.github.com/en/code-security/reference/code-scanning/sarif-files/sarif-support
- [P1] Sarif.Sdk 5.10.0, 2026-12-08: https://www.nuget.org/packages/Sarif.Sdk/5.10.0
- [P2] Reflection versus source generation, 2026-08-18: https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/reflection-vs-source-generation
- [P3] `AllowDuplicateProperties`, undated live page: https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsondocumentoptions.allowduplicateproperties
- [P4] Unicode 18.0 PropList, 2026-08-07: https://www.unicode.org/Public/UCD/latest/ucd/PropList.txt
- [C1] Action releases and their `action.yml` files: https://github.com/actions/checkout/releases · https://github.com/actions/setup-dotnet/releases · https://github.com/actions/upload-artifact/releases
- [C2] Node 20 deprecation, 2025-09-19, last edited 2026-08-25: https://github.blog/changelog/2025-09-19-deprecation-of-node-20-on-github-actions-runners/
- [C3] Runner image list, live README: https://github.com/actions/runner-images
- [C4] .NET 9 removal notice, 2026-12-17: https://github.com/actions/runner-images/issues/15552
