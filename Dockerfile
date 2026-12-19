# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

# Copy solution/build metadata first for deterministic layer caching.
COPY global.json Directory.Build.props Directory.Packages.props TavoSoft.slnx ./
COPY src/Contracts/Contracts.csproj src/Contracts/
COPY src/App/App.csproj src/App/

RUN dotnet restore src/App/App.csproj

COPY src/ src/

RUN dotnet publish src/App/App.csproj \
    -c Release \
    --no-restore \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0 \
    DataProtection__KeysPath=/var/lib/tavosoft/dpkeys \
    Storage__RootPath=/var/lib/tavosoft/uploads

# Prepare writable persistent mount points owned by the built-in non-root 'app' user.
RUN mkdir -p /var/lib/tavosoft/dpkeys /var/log/tavosoft /var/lib/tavosoft/uploads \
    && chown -R app:app /var/lib/tavosoft /var/log/tavosoft /app

COPY --from=build --chown=app:app /app/publish ./

USER app
EXPOSE 8080

ENTRYPOINT ["dotnet", "TavoSoft.App.dll"]
