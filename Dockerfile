# syntax=docker/dockerfile:1.7

FROM mcr.microsoft.com/dotnet/sdk:11.0-alpine AS build
WORKDIR /src

COPY EtlTelemetryService.sln ./
COPY src/EtlTracker.Core/EtlTracker.Core.csproj src/EtlTracker.Core/
COPY src/EtlTracker.Infrastructure/EtlTracker.Infrastructure.csproj src/EtlTracker.Infrastructure/
COPY src/EtlTracker.Api/EtlTracker.Api.csproj src/EtlTracker.Api/

RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore "src/EtlTracker.Api/EtlTracker.Api.csproj"

COPY src/ src/

RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish "src/EtlTracker.Api/EtlTracker.Api.csproj" \
      -c Release \
      -o /app/publish \
      --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS final
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080

COPY --from=build --chown=app:app /app/publish ./
USER app

HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=5 \
  CMD wget -qO- http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "EtlTracker.Api.dll"]