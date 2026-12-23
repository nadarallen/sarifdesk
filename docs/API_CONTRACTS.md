# API Contracts — sarifdesk

_Owner: architect. Contracts change first, in their own task, and before any dependent work starts._
_Version: v1 (Proposed 2026-12-16, ADR 0001)._

## 1. Conventions
- Base path `/api/v1`. A breaking change means `/api/v2`; additive fields do not bump the version.
- JSON: UTF-8, `camelCase` properties, enums as strings (`JsonStringEnumConverter`), `null` fields omitted.
- Times: ISO 8601 UTC with `Z` (`2026-12-16T09:30:00Z`). IDs: UUID strings (version 7).
- Auth: `Authorization: Bearer sdk_<keyId>_<secret>` on every `/api/v1` route. Scope per route below.
- Pagination: `page` (1-based, default 1), `pageSize` (default 50, max 200). Response envelope:
  `{ "items": [...], "page": 1, "pageSize": 50, "total": 123 }`. Ordering is stated per route.
- Rate limits (per key): `POST …/runs` 10/min; every other route 120/min. 429 sets `Retry-After` (seconds).
- Failed authentication (401 and 403) is limited per client address, 20/min by default. Once a client has used it up, every `/api` request from that address gets 429 until the window ends, before any key lookup.
- Request bodies: `POST /api/v1/projects` and `PATCH …/triage` accept at most 64 KiB; uploads at most `MaxUploadBytes` (413).
- Security headers on every response: see REQUIREMENTS SEC-011.

## 2. Errors (RFC 9457 problem details, `application/problem+json`)
`{ "type": "https://sarifdesk.dev/problems/<code>", "title": "...", "status": 422, "detail": "...", "traceId": "...", "errors": { "field": ["msg"] } }`
(`errors` is present on every `validation-failed` response, and only there; an unreadable JSON body is reported under `body`. `type` URIs are identifiers, not fetched. `detail` never echoes input longer than 200 chars.)

| HTTP | `<code>` | When |
|---|---|---|
| 400 | `validation-failed` | bad query/body fields (with `errors`) |
| 400 | `malformed-sarif` | not JSON, depth > 64, wrong shape for a required field |
| 401 | `unauthenticated` | missing, malformed, unknown or revoked key (same response for all four) |
| 403 | `forbidden` | key lacks the scope |
| 404 | `not-found` | project, run or finding does not exist |
| 409 | `conflict` | project slug already exists |
| 413 | `payload-too-large` | upload > `MaxUploadBytes`, or another JSON body > 64 KiB |
| 415 | `unsupported-media-type` | upload not `application/json` or `application/sarif+json` |
| 422 | `unsupported-sarif-version` | `version` ≠ `2.1.0` |
| 422 | `too-many-runs` / `too-many-results` / `too-many-rules` | SEC-002 caps |
| 422 | `result-without-rule` | a result has no resolvable rule ID |
| 422 | `missing-tool-name` | a run lacks `tool.driver.name` |
| 422 | `runs-not-comparable` | diff of runs from different projects or tools |
| 429 | `rate-limited` | per-key limit, or per-client failed-authentication limit, hit |
| 500 | `internal` | unexpected; body has `traceId` only |

## 3. Endpoints

| Method | Path | Scope | Request | Success | Errors |
|---|---|---|---|---|---|
| GET | `/health/live` | none | — | 200 `Healthy` (text) | — |
| GET | `/health/ready` | none | — | 200 / 503 | — |
| GET | `/openapi/v1.json` | none | — | 200 OpenAPI 3.1 (bearer security scheme and error responses) | — |
| POST | `/api/v1/projects` | triage | `ProjectCreate` | 201 `Project`, `Location` header | 400, 401, 403, 409, 413, 415, 429 |
| GET | `/api/v1/projects` | read | `page`, `pageSize`; order `slug` asc | 200 `Page<ProjectSummary>` | 400, 401, 403 |
| GET | `/api/v1/projects/{slug}` | read | — | 200 `ProjectSummary` | 401, 403, 404 |
| POST | `/api/v1/projects/{slug}/runs` | ingest | body: SARIF log; query `commit` (optional, 7–64 hex), `branch` (optional, ≤ 255, no control chars) | 201 `IngestResult` (new), 200 `IngestResult` with `duplicate: true` (FR-011) | 400, 401, 403, 404, 413, 415, 422, 429 |
| GET | `/api/v1/projects/{slug}/runs` | read | `tool?`, `page`, `pageSize`; order `createdAt` desc | 200 `Page<Run>` | 400, 401, 403, 404 |
| GET | `/api/v1/runs/{runId}` | read | — | 200 `Run` | 401, 403, 404 |
| GET | `/api/v1/runs/{baseRunId}/diff/{headRunId}` | read | `page`, `pageSize` apply to each list | 200 `RunDiff` | 401, 403, 404, 422 `runs-not-comparable` |
| GET | `/api/v1/projects/{slug}/findings` | read | `status?` (repeatable), `triage?` (repeatable), `tool?`, `level?` (repeatable), `q?` (≤ 100 chars), `page`, `pageSize`; order `securitySeverity` desc nulls last, then `lastSeenAt` desc | 200 `Page<FindingSummary>` | 400, 401, 403, 404 |
| GET | `/api/v1/findings/{findingId}` | read | — | 200 `FindingDetail` (last 50 occurrences, newest first) | 401, 403, 404 |
| PATCH | `/api/v1/findings/{findingId}/triage` | triage | `TriageUpdate` | 200 `FindingDetail` | 400, 401, 403, 404, 413, 415, 429 |
| GET | `/api/v1/projects/{slug}/findings?ruleId=` | read | reserved: exact-match `ruleId` filter, added by the **user by hand** in M4-05 (learning goal) | as above | as above |
| GET | `/api/v1/projects/{slug}/trend` | read | `tool?`, `limit` (default 30, max 100) | 200 `TrendPoint[]` oldest first | 400, 401, 403, 404 |

Every `/api/v1` route can also answer 429.

Dashboard routes (HTML, cookie auth, not part of the versioned API): `GET /login`, `POST /login`,
`POST /logout`, `GET /` (projects), `GET /projects/{slug}` (findings + filters + trend),
`GET /findings/{id}`, `GET /projects/{slug}/diff?base=&head=`. Unauthenticated requests redirect to
`/login?returnUrl=<local path only>` (open-redirect safe: `returnUrl` must be a local URL).

## 3a. Ingest semantics
- **One run per tool.** SARIF runs in one log with the same (sanitised) tool name, such as a CodeQL language matrix, are merged into one result set and stored as one `Run`. `runIndex` is the position of the tool's first SARIF run in the file; `toolVersion` and `toolUri` come from that run. Results with the same fingerprint count once (the rest are `duplicates`); `skipped` is the sum. `executionSuccessful` is `false` if any part is `false`, `true` if all are `true`, otherwise absent.
- **Duplicate upload (FR-011).** An upload is a duplicate only when, for every tool in it, the latest stored run of that project and tool has the same SHA-256 of the bytes. The answer is then 200 with those runs and nothing changes (`commit` and `branch` of the repeat are ignored). Otherwise it is ingested as new runs, even if the same bytes were uploaded earlier, so a reverted change shows up as `Regressed`.
- **Failed scan.** When `executionSuccessful` is `false`, the run is recorded and the findings it contains are updated as usual, but findings absent from it keep their status; nothing is marked `Fixed`.
- A log is stored in one transaction: all of its runs or none. A log with no runs is 400 `malformed-sarif`.

## 4. Shared schemas

```text
ProjectCreate   { slug: string /^[a-z0-9][a-z0-9-]{1,62}$/, name: string 1..100 }
Project         { id, slug, name, createdAt }
ProjectSummary  { id, slug, name, createdAt, openCount: int, newCount: int, regressedCount: int, fixedCount: int,
                  lastRunAt?: time, tools: string[] }
Run             { id, projectSlug, runIndex: int, toolName, toolVersion?, toolUri?, commit?, branch?,
                  executionSuccessful?: bool, createdAt,
                  counts: { total, new, fixed, regressed, skipped, duplicates } }
IngestResult    { duplicate: bool, runs: Run[] }        // one Run per distinct tool, in order of first appearance
Level           "error" | "warning" | "note" | "none"
FindingStatus   "New" | "Open" | "Fixed" | "Regressed"
TriageState     "Untriaged" | "Confirmed" | "AcceptedRisk" | "FalsePositive"
FindingSummary  { id, toolName, ruleId, title, level: Level, securitySeverity?: number 0.0..10.0,
                  status: FindingStatus, triage: TriageState, locationUri?, startLine?,
                  firstSeenAt, lastSeenAt }
FindingDetail   FindingSummary + { fingerprint, helpUri?, tags: string[], latestMessage, triageNote?, triagedAt?,
                  firstSeenRunId, lastSeenRunId, fixedInRunId?,
                  occurrences: [{ runId, runCreatedAt, level, message, locationUri?, startLine?, startColumn? }] }
TriageUpdate    { state: TriageState, note?: string 0..2000 }   // state is case-insensitive; note replaces the old note; omitted or null clears it
RunDiff         { base: Run, head: Run, introduced: Page<FindingSummary>, fixed: Page<FindingSummary>,
                  unchangedCount: int }
TrendPoint      { runId, createdAt, toolName, total, new, fixed, regressed }
```
Diff semantics: `introduced` = fingerprints in head's occurrences but not base's; `fixed` = in base but
not head; `unchangedCount` = in both. Base and head must share `projectId` and `toolName`; order does
not have to be chronological.

## 5. Admin commands (run as `dotnet SarifDesk.Web.dll <command>` or `docker compose run --rm app <command>`)
| Command | Effect | Output |
|---|---|---|
| `migrate` | apply EF Core migrations | exit 0 / 1 |
| `keys create --name <n> --scope <ingest\|read\|triage>[,…]` | create key | prints the full key **once** to stdout; nothing else logs it |
| `keys list` | list keys | `keyId name scopes createdAt lastUsedAt revokedAt` (never secrets) |
| `keys revoke <keyId>` | set `revoked_at` | exit 0; 1 if unknown |
| `seed-demo` | create project `demo-shop`, ingest the demo fixture sequence, create one `read` key | prints the key once |
Exit codes: 0 success, 1 failure, 2 usage error.

## 6. Events published to hookbastion (stretch, FR-015)
sarifdesk owns this schema. Transport contract: hookbastion `POST /api/v1/messages` (see
`~/Projects/DotNet/hookbastion/docs/API_CONTRACTS.md`).
```json
{
  "eventType": "sarifdesk.findings.changed",
  "payload": {
    "schemaVersion": 1,
    "project": { "slug": "demo-shop", "name": "Demo Shop" },
    "run": { "id": "…", "toolName": "Semgrep OSS", "commit": "abc1234", "branch": "main", "createdAt": "…" },
    "counts": { "new": 2, "regressed": 1, "fixed": 3 },
    "findings": [ { "id": "…", "ruleId": "…", "title": "…", "level": "error", "status": "New", "securitySeverity": 7.5 } ],
    "dashboardUrl": "http://localhost:8080/projects/demo-shop"
  }
}
```
- `findings` lists at most 20 new or regressed findings (highest `securitySeverity` first); never messages or locations (keep payloads small, avoid leaking code paths to receivers).
- `Idempotency-Key` header = outbox row ID. `dashboardUrl` uses `SarifDesk__PublicBaseUrl` (default `http://localhost:8080`).
- Breaking changes bump `schemaVersion`; additive fields do not.
