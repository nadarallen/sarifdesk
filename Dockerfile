FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props SarifDesk.slnx ./
COPY src/SarifDesk.Core/SarifDesk.Core.csproj src/SarifDesk.Core/
COPY src/SarifDesk.Data/SarifDesk.Data.csproj src/SarifDesk.Data/
COPY src/SarifDesk.Web/SarifDesk.Web.csproj src/SarifDesk.Web/
RUN dotnet restore src/SarifDesk.Web/SarifDesk.Web.csproj

COPY src/ src/
COPY tests/fixtures/sarif/demo/ tests/fixtures/sarif/demo/
RUN dotnet publish src/SarifDesk.Web/SarifDesk.Web.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "SarifDesk.Web.dll"]
