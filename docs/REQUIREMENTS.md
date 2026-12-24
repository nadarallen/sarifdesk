# Requirements — sarifdesk

_Owner: coordinator. IDs are stable. Never drop a requirement during compaction. Change one only with the user's approval, and log the change below._
_Priority: **M** = must (v1), **S** = should (v1 if on schedule), **C** = could (stretch)._

## Functional
| ID | Requirement | Priority | Source |
|---|---|---|---|
| FR-001 | Create and list projects identified by a slug (`^[a-z0-9][a-z0-9-]{1,62}$`). | M | research §3.3 |
| FR-002 | Accept a SARIF 2.1.0 log upload for a project, with optional `commit` and `branch` metadata, and store it as one run per SARIF `run` (per tool). | M | research §3.3 feature 1 |
| FR-003 | Parse only the documented SARIF subset (ARCHITECTURE §5); ignore unknown properties; reject logs whose `version` is not `2.1.0`. | M | critique §1 C7, §5 |
| FR-004 | Compute a stable fingerprint for every result (ARCHITECTURE §5.3) so the same issue across runs maps to one finding. | M | research feature 2 |
| FR-005 | Maintain a lifecycle status per finding: `New`, `Open`, `Fixed`, `Regressed`, evaluated per project and tool on every ingest. | M | research feature 3 |
| FR-006 | Record per-run occurrences (level, message, location) so history and diffs are reproducible. | M | research feature 4 |
| FR-007 | Diff two runs of the same project and tool: introduced, fixed and unchanged findings. | M | research feature 4 |
| FR-008 | Set a triage state (`Untriaged`, `Confirmed`, `AcceptedRisk`, `FalsePositive`) and a plain-text note on a finding through the API. | M | research feature 5 (scoped) |
| FR-009 | List findings with filters (status, triage, tool, level, text search) and pagination. | M | research feature 6 |
| FR-010 | Read-only Blazor dashboard: projects list, project findings table with filters, finding detail with history, run diff page, trend chart of the last 30 runs. | M | research feature 6, critique §6 |
| FR-011 | Uploading a SARIF log that is byte-identical to the latest upload for the same project and tool returns the existing runs and creates nothing new. Bytes seen only in an older upload are ingested again. | M | architect, M2 QA review |
| FR-012 | Admin commands: `migrate`, `keys create`, `keys list`, `keys revoke`, `seed-demo`. | M | architect |
| FR-013 | `seed-demo` loads fixture runs that show at least one new, fixed and regressed finding. | M | critique §4 operability |
| FR-014 | OpenAPI document at `/openapi/v1.json`. | S | research feature 10 (scoped) |
| FR-015 | Optional: when configured, publish a `sarifdesk.findings.changed` event to hookbastion after an ingest that produced new or regressed findings. | C | brief (integration), critique §3 alt 4 |

## Non-functional
| ID | Requirement | Target | Source |
|---|---|---|---|
| NFR-001 | Runtime and SDK | `net10.0`, SDK pinned in `global.json` (10.0.4xx, rollForward `latestFeature`) | research §4.2 |
| NFR-002 | Build hygiene | `dotnet build -warnaserror` clean; `Nullable` enabled; `dotnet format --verify-no-changes` clean | brief |
| NFR-003 | Tests | Every task ships tests; Core line coverage ≥ 80 % (reported in CI, not gated before M4) | brief |
| NFR-004 | Ingest performance | A 5 MiB SARIF log with 5,000 results ingests in < 5 s on a GitHub-hosted runner (integration test, measured, not gated) | architect |
| NFR-005 | Demo time-to-value | `docker compose up` then `seed-demo` shows a populated dashboard in < 2 min on a clean checkout | critique §4 |
| NFR-006 | Observability | OpenTelemetry traces and metrics; OTLP export only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; health endpoints `/health/live`, `/health/ready` | brief, critique §4 |
| NFR-007 | Cost | Free tools and free GitHub Actions minutes for a public repo only; no cloud deploy | user rule |
| NFR-008 | Explainability | `docs/LEARNING.md` covers every C#/.NET concept used, with file references | brief, critique §4 |
| NFR-009 | Portability | Runs on Linux x64 (dev machine and `ubuntu-latest`); container image based on the official `mcr.microsoft.com/dotnet/aspnet:10.0` | architect |
| NFR-010 | Errors | All API errors are RFC 9457 problem details with a stable `type` URI (API_CONTRACTS §2) | research feature 8 |

## Security
| ID | Requirement | Target | Source |
|---|---|---|---|
| SEC-001 | Treat every SARIF upload as untrusted input. | All caps in SEC-002..006 enforced before persistence | critique §4 |
| SEC-002 | Size and depth caps | Request body ≤ 10 MiB (413); JSON depth ≤ 64 (400); ≤ 10 runs, ≤ 20,000 results per log, ≤ 5,000 rules per run (422) | critique §4 |
| SEC-003 | No raw markup rendering | `MarkupString`, `Html.Raw` and markdown renderers are banned; `message.markdown` and any `*.markdown` fields are discarded at parse time; an architecture test fails the build if `MarkupString` appears in `src/` | critique §4 |
| SEC-004 | Text sanitising | Strip C0/C1 control characters (except `\n`, `\t`) and Unicode bidi controls (U+202A–U+202E, U+2066–U+2069, U+200E/U+200F, U+061C) from all stored SARIF strings; truncate to the field caps in ARCHITECTURE §5.2 | architect (Trojan Source) |
| SEC-005 | Paths are display-only | `artifactLocation.uri` is stored and displayed as text, never resolved against a filesystem, never fetched, never rendered as a link | critique §4 |
| SEC-006 | Links | A SARIF `helpUri` is rendered as a link only if it is an absolute `https` or `http` URI; links carry `rel="noopener noreferrer nofollow"` and `target="_blank"`; otherwise shown as text | architect |
| SEC-007 | API keys | Format `sdk_<keyId>_<secret>`; only the SHA-256 of the secret is stored; compared with `CryptographicOperations.FixedTimeEquals`; shown once at creation; revocable | critique §4 |
| SEC-008 | Scopes | `ingest` (upload only), `read` (all GET + dashboard), `triage` (read + triage + project create) | critique §5 |
| SEC-009 | Rate limits | Per key: ingest 10/min, other API 120/min; dashboard login 5/min per client IP; 429 with `Retry-After` | critique §4 |
| SEC-010 | Dashboard session | Cookie auth: `HttpOnly`, `SameSite=Strict`, `Secure` outside Development, 8 h sliding expiry; key revocation invalidates the session on the next request; antiforgery on the login and logout forms | architect |
| SEC-011 | Security headers | CSP `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` on every response | architect |
| SEC-012 | Secrets | No secret in the repo, fixtures, logs or test output. Connection strings and keys come from environment variables or `dotnet user-secrets`; `.env.example` holds names only | user rule |
| SEC-013 | Logging | Never log API keys, `Authorization` headers, cookies or full SARIF bodies; log key IDs only | architect |
| SEC-014 | Dependencies | Only the packages listed in AGENTS.md §5; CI runs `dotnet list package --vulnerable --include-transitive` and fails on any result | architect |

## Open questions
- Q1 (user): start sarifdesk now, or only after the earlier projects (hostpulse, websec-audit, pinhttpx public)? The critique recommends after. Default: start when the user says so.
- Q2 (user): approve installing the .NET 10 SDK (10.0.405 or later) on the dev machine. Needed for M0.

## Change log
- 2026-12-16: Project created.
- 2026-12-16: Requirements written by the architect from the approved research and critique (scoped to the critique's 5-feature cut).
- 2026-12-23: FR-011 narrowed to the latest upload per project and tool (M2 QA finding M1, coordinator decision).
