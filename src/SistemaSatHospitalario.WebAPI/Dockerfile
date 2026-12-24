# ══════════════════════════════════════════════════════════════════════════════
# Dockerfile — Sistema Sat Hospitalario WebAPI (.NET 10)
# Multi-stage: SDK (build) → ASP.NET Runtime (final)
# ══════════════════════════════════════════════════════════════════════════════

# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /app

# Copiar csproj y restaurar dependencias (cache layer optimization)
COPY ["SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj", "SistemaSatHospitalario.WebAPI/"]
COPY ["SistemaSatHospitalario.Core.Application/SistemaSatHospitalario.Core.Application.csproj", "SistemaSatHospitalario.Core.Application/"]
COPY ["SistemaSatHospitalario.Core.Domain/SistemaSatHospitalario.Core.Domain.csproj", "SistemaSatHospitalario.Core.Domain/"]
COPY ["SistemaSatHospitalario.Infrastructure/SistemaSatHospitalario.Infrastructure.csproj", "SistemaSatHospitalario.Infrastructure/"]
COPY ["SistemaSatHospitalario.ServiceDefaults/SistemaSatHospitalario.ServiceDefaults.csproj", "SistemaSatHospitalario.ServiceDefaults/"]

RUN dotnet restore "SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj"

# Copiar código fuente y compilar
COPY . .
WORKDIR "/app/SistemaSatHospitalario.WebAPI"
RUN dotnet build "SistemaSatHospitalario.WebAPI.csproj" -c Release -o /app/build

# Stage Dev: Auto-reload with dotnet watch for local live updates
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS dev
WORKDIR /app
ARG DEV_ENVIRONMENT=Development
ENV ASPNETCORE_ENVIRONMENT=${DEV_ENVIRONMENT}
ENV ASPNETCORE_HTTP_PORTS=8080
ENV DOTNET_USE_POLLING_FILE_WATCHER=1
EXPOSE 8080
ENTRYPOINT ["dotnet", "watch", "--project", "SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj", "run", "--no-launch-profile"]

# Stage 2: Publish
FROM build AS publish
RUN dotnet publish "SistemaSatHospitalario.WebAPI.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Stage 3: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final

ARG TZ=America/Caracas
ARG LAST_PR=""
ARG LAST_PR_TITLE=""

LABEL maintainer="SistemaSatHospitalario" \
      description="Hospital System WebAPI" \
      version="4.0.0"

WORKDIR /app

# Instalar curl (healthcheck), configurar timezone Venezuela y añadir libfontconfig1 + fuentes TrueType (QuestPDF / ClosedXML)
RUN apt-get update && apt-get install -y --no-install-recommends curl tzdata libfontconfig1 fonts-dejavu-core fonts-liberation \
    && rm -rf /var/lib/apt/lists/*

ENV TZ=America/Caracas
ENV ASPNETCORE_HTTP_PORTS=8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV SYSTEM_LAST_PR="${LAST_PR}"
ENV SYSTEM_LAST_PR_TITLE="${LAST_PR_TITLE}"

# Directorios para logs y llaves DataProtection persistentes con permisos para el usuario no-root 'app'
RUN mkdir -p /app/Logs /home/app/.aspnet/DataProtection-Keys \
    && chown -R app:app /app/Logs /home/app

COPY --from=publish /app/publish .

# Seguridad: ejecutar como usuario no-root (la imagen base de ASP.NET incluye el usuario 'app')
USER app

EXPOSE 8080

# Health check nativo Docker — verifica endpoint /health del sistema (90s de gracia para recuperación post-apagón de MySQL)
HEALTHCHECK --interval=30s --timeout=10s --retries=5 --start-period=90s \
    CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "SistemaSatHospitalario.WebAPI.dll"]
