# sarifdesk

A self-hosted SARIF 2.1.0 findings-triage service built with ASP.NET Core 10, EF Core 10, PostgreSQL, and static SSR Blazor. Upload scan results from CI, track findings across runs, triage them, and compare runs.

## Screenshots

![Projects list showing Demo Project with New, Open, Regressed, and Fixed counts](docs/screenshots/projects.png)

![Demo Project findings table with Status, Triage, Level, Tool, and Search filters above a trend chart](docs/screenshots/project.png)

![Finding detail page showing severity, rule, message, and occurrences](docs/screenshots/finding.png)

![Run diff page comparing base and head runs with introduced and fixed findings](docs/screenshots/diff.png)

![Sign-in page prompting for an API key](docs/screenshots/sign-in.png)

## Quickstart

Start from a fresh clone with Docker:

```bash
cp .env.example .env
openssl rand -hex 24   # copy the output into POSTGRES_PASSWORD= in .env
docker compose up -d --build
docker compose run --rm app seed-demo
```

`seed-demo` prints a demo API key once to stdout. Open `http://127.0.0.1:8080` and sign in with that key.

To stop and delete all containers and database volumes:

```bash
docker compose down -v
```

## Uploading SARIF

Create an API key with the `ingest` scope (or use the demo key), then upload a SARIF 2.1.0 file:

```bash
curl -H "Authorization: Bearer $SARIFDESK_KEY" \
  -H "Content-Type: application/sarif+json" \
  --data-binary @report.sarif \
  "http://localhost:8080/api/v1/projects/<slug>/runs?commit=<sha>"
```

Semgrep, Trivy, CodeQL, and `websec-audit` are tested with small hand-written SARIF files only.

## API and CLI

The REST API is documented in [docs/API_CONTRACTS.md](docs/API_CONTRACTS.md) and served at `/openapi/v1.json` (projects, runs, findings, triage, run diff, and trend under `/api/v1`).

For a walkthrough of the C# and .NET 10 concepts used in this repository, see [docs/LEARNING.md](docs/LEARNING.md).

Admin CLI commands (set `ConnectionStrings__SarifDesk` via environment variable or `dotnet user-secrets` when running outside Docker):

```bash
dotnet run --project src/SarifDesk.Web -- migrate
dotnet run --project src/SarifDesk.Web -- keys create --name dev --scope read,triage   # printed once
dotnet run --project src/SarifDesk.Web -- keys list
dotnet run --project src/SarifDesk.Web -- keys revoke <keyId>
dotnet run --project src/SarifDesk.Web
```

## Security model

- **Untrusted SARIF input**: SARIF content is treated as hostile. `MarkupString` and `Html.Raw` are not used, external URLs are rendered only through `SafeLink`, and `artifactLocation.uri` values are never fetched or opened.
- **CSP and cookies**: A strict Content-Security-Policy is enforced. `SarifDesk__AllowInsecureCookies` is `true` in `docker-compose.yml` only for the local `127.0.0.1` HTTP demo; never set it on a server.
- **API keys**: Keys are hashed before storage and shown once on creation.
- **Rate limits**: Per-key limits apply to `SarifDesk__RateLimits__ApiPerMinute` (default 120) and `SarifDesk__RateLimits__IngestPerMinute` (default 10). Failed sign-ins (401/403) are limited per client address before key lookup via `SarifDesk__RateLimits__AuthFailuresPerMinute` (default 20). Upload size is capped by `SarifDesk__MaxUploadBytes` (default 10 MiB).

## Why not DefectDojo or GitHub code scanning?

Both do far more than `sarifdesk`. Choose **DefectDojo** if you need an enterprise vulnerability management platform with dozens of scanner integrations, SLA tracking, and Jira/Slack workflows. Choose **GitHub code scanning** if your repositories live on GitHub and you want inline PR annotations without hosting a service. Choose **sarifdesk** if you want a small, self-hosted SARIF-only triage service you can run locally or in a private network.

## Limitations

- **SARIF subset only**: Supports a focused subset of SARIF 2.1.0; extensions and complex graphs are ignored.
- **Fallback fingerprints**: When a scanner omits `partialFingerprints`, `sarifdesk` computes a fallback fingerprint from rule and location, which can treat moved code as a new finding.
- **Not production-hardened**: Designed for local or small-team use. `X-Forwarded-For` is ignored (clients behind a reverse proxy share the failed-auth rate limit), and migration `0002_AllowReingestOfOlderUploads` is one-way once data has been re-ingested.

## Build and test

```bash
dotnet restore && dotnet tool restore
dotnet build -warnaserror
dotnet test
dotnet format --verify-no-changes
```

Integration tests start PostgreSQL with Testcontainers, so Docker must be running.

## Licence

MIT — see [LICENSE](LICENSE).
