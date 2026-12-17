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

## Licence

MIT — see [LICENSE](LICENSE).
