# syntax=docker/dockerfile:1

# ---- build -------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so the layer is cached until a project file or package version changes.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Mawid.Domain/Mawid.Domain.csproj src/Mawid.Domain/
COPY src/Mawid.Application/Mawid.Application.csproj src/Mawid.Application/
COPY src/Mawid.Infrastructure/Mawid.Infrastructure.csproj src/Mawid.Infrastructure/
COPY src/Mawid.Api/Mawid.Api.csproj src/Mawid.Api/
RUN dotnet restore src/Mawid.Api/Mawid.Api.csproj

COPY src/ src/
RUN dotnet publish src/Mawid.Api/Mawid.Api.csproj \
    -c Release --no-restore -o /app/publish -p:UseAppHost=false

# ---- runtime -----------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Low-memory friendly GC (same settings as the production host): workstation, non-concurrent.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0 \
    DOTNET_gcConcurrent=0 \
    DOTNET_EnableDiagnostics=0

COPY --from=build /app/publish .

# Rolling log files go to /app/logs; the non-root "app" user must be able to write there.
RUN mkdir -p /app/logs && chown -R app:app /app/logs
USER app

EXPOSE 8080
ENTRYPOINT ["dotnet", "Mawid.Api.dll"]
