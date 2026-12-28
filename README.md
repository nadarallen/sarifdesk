# sarifdesk

A self-hosted SARIF 2.1.0 findings-triage service built with ASP.NET Core 10, EF Core 10, PostgreSQL, and static SSR Blazor.

Status: work in progress.

## Build and test

```bash
dotnet restore && dotnet tool restore
dotnet build -warnaserror
dotnet test
dotnet format --verify-no-changes
```

## Database and API keys

Set `ConnectionStrings__SarifDesk` (environment variable or `dotnet user-secrets`), then:

```bash
dotnet run --project src/SarifDesk.Web -- migrate
dotnet run --project src/SarifDesk.Web -- keys create --name dev --scope read,triage   # printed once
dotnet run --project src/SarifDesk.Web -- keys list
dotnet run --project src/SarifDesk.Web -- keys revoke <keyId>
dotnet run --project src/SarifDesk.Web
```

API rate limits are per key and per minute: `SarifDesk__RateLimits__ApiPerMinute` (default 120) and
`SarifDesk__RateLimits__IngestPerMinute` (default 10).
Failed sign-ins (401 and 403) are limited per client address, before any key lookup:
`SarifDesk__RateLimits__AuthFailuresPerMinute` (default 20).

Upload a scan (key with the `ingest` scope; limit `SarifDesk__MaxUploadBytes`, default 10 MiB):

```bash
curl -H "Authorization: Bearer $SARIFDESK_KEY" -H "Content-Type: application/sarif+json" \
  --data-binary @report.sarif "http://localhost:8080/api/v1/projects/<slug>/runs?commit=<sha>"
```

The API is described at `/openapi/v1.json`: projects, runs, findings, triage, run diff and trend
under `/api/v1`.

Integration tests start PostgreSQL with Testcontainers, so Docker must be running.

## Deployment notes

- The failed sign-in limit is per client address. Clients behind one reverse proxy, NAT or Docker's port
  proxy share that address, so one of them sending bad keys blocks all of them until the minute ends.
  `X-Forwarded-For` is ignored.
- Migration `0002_AllowReingestOfOlderUploads` is one-way once data has been re-ingested: its Down step
  restores a unique index that the repeated uploads violate, so it fails.
- `SarifDesk:AllowInsecureCookies` (`SarifDesk__AllowInsecureCookies`): set to `true` only for a local
  demo over plain HTTP (such as `docker-compose.yml`, where the port is bound to `127.0.0.1`). Never
  set it on a server.

## Licence

MIT — see [LICENSE](LICENSE).
