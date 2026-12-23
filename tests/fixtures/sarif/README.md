# SARIF Test Fixtures

All fixtures in this directory are **hand-written; shapes modelled on public documentation of each tool**.
No real scan output, real repositories, real hosts, or personal data are included.

## Non-hostile fixtures
| File | What it exercises |
|---|---|
| `semgrep-basic.sarif` | `fingerprints` (`matchBasedId/v1`), rule `properties["security-severity"]`, `tags`, default level fallback |
| `semgrep-logged-out.sarif` | Logged-out Semgrep `fingerprints["matchBasedId/v1"] = "requires login"` across two files (triggers fallback) |
| `trivy-basic.sarif` | Real Trivy shape (no `partialFingerprints`, exercises fallback), `security-severity`, vulnerability + misconfiguration rules |
| `codeql-basic.sarif` | `partialFingerprints.primaryLocationLineHash`, `ruleIndex` resolution without `ruleId` |
| `websec-audit-basic.sarif` | `logicalLocations[0].name` URL (`https://demo.example.test/`), `primaryLocationLineHash`, `security-severity` |
| `no-fingerprints.sarif` | Fallback fingerprinting (`./` normalization), minimal rule/result shape |
| `multi-run.sarif` | Multiple runs (2 tools: Semgrep OSS and Trivy) in one SARIF log |

## Demo sequence (`demo/`)
| File | What it exercises |
|---|---|
| `demo/run1.sarif` | Baseline Semgrep OSS run with 4 `New` findings |
| `demo/run2.sarif` | Second run: fixes 2 findings and introduces 1 `New` finding |
| `demo/run3.sarif` | Third run: re-introduces one previously fixed finding (`Regressed`) |

## Hostile fixtures (`hostile/`)
| File | What it exercises |
|---|---|
| `hostile/deep-nesting.sarif` | JSON nesting depth 200 (exceeds `MaxDepth=64`) |
| `hostile/too-many-runs.sarif` | 11 runs (exceeds `MaxRuns=10`) |
| `hostile/markdown-xss.sarif` | `message.markdown` with `<script>` and `message.text` with `<img src=x onerror=alert(1)>` |
| `hostile/javascript-helpuri.sarif` | `javascript:` scheme in `helpUri` and `informationUri` |
| `hostile/bidi-and-control.sarif` | Unicode bidi override (`U+202E`) and ANSI escape (`\u001b[31m`) in text |
| `hostile/path-traversal.sarif` | `../../etc/passwd` and `file:///etc/shadow` in `artifactLocation.uri` |
| `hostile/wrong-version.sarif` | Unsupported SARIF version `"2.0.0"` |
| `hostile/result-without-rule.sarif` | Result missing both `ruleId` and `ruleIndex` |
| `hostile/not-json.sarif` | Malformed non-JSON payload |

Large logs (`too-many-results`, > 10 MiB) are generated dynamically in tests rather than committed.
