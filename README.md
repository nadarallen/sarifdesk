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

Integration tests start PostgreSQL with Testcontainers, so Docker must be running.

## Licence

MIT — see [LICENSE](LICENSE).
