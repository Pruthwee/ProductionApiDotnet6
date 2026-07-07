# =============================================================================
# CONTAINERIZATION BLOCKER 1: Multi-stage build
# Stage 1 (sdk) is ~700 MB; final runtime image is ~200 MB.
# SDK tools (compiler, debugger) are NOT included in the production image.
# =============================================================================

# ── Stage 1: Restore ──────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:6.0-alpine AS restore

# BLOCKER 2: Use BuildKit cache mount to speed up repeated builds
WORKDIR /source

# Copy ONLY the project file first — restores are cached unless .csproj changes
COPY ProductionApi.csproj .
RUN dotnet restore ProductionApi.csproj \
    --runtime linux-musl-x64 \
    --no-cache

# ── Stage 2: Build & publish ──────────────────────────────────────────────────
FROM restore AS build

COPY . .

RUN dotnet publish ProductionApi.csproj \
    --configuration Release \
    --runtime linux-musl-x64 \
    --self-contained false \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# ── Stage 3: Runtime (final) ───────────────────────────────────────────────────
# BLOCKER 3: Use the smallest possible base image (Alpine/chiseled)
# aspnet:6.0-alpine is ~105 MB vs aspnet:6.0 at ~210 MB
FROM mcr.microsoft.com/dotnet/aspnet:6.0-alpine AS final

# BLOCKER 4: Install curl for the HEALTHCHECK command
RUN apk add --no-cache curl

# BLOCKER 5: Set working directory
WORKDIR /app

# BLOCKER 6: Copy published output from build stage — no SDK tools in final image
COPY --from=build /app/publish .

# BLOCKER 7: Create a non-root user and group (never run as root in prod)
RUN addgroup --system --gid 1001 appgroup && \
    adduser  --system --uid 1001 --ingroup appgroup --no-create-home appuser

# BLOCKER 8: Create and own the logs directory as non-root
RUN mkdir -p /app/logs && chown -R appuser:appgroup /app

# BLOCKER 9: Switch to non-root user
USER appuser

# BLOCKER 10: Expose port (Kestrel default for .NET 6 containers)
EXPOSE 80
EXPOSE 443

# BLOCKER 11: Environment variables (override secrets via Docker/K8s at runtime)
# NEVER bake secrets into the image
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:80 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

# BLOCKER 12: OCI / image metadata labels (traceability, audit)
ARG BUILD_DATE
ARG VCS_REF
ARG VERSION=1.0.0
LABEL org.opencontainers.image.created="${BUILD_DATE}" \
      org.opencontainers.image.revision="${VCS_REF}" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.title="ProductionApi" \
      org.opencontainers.image.description="Production-grade ASP.NET Core 6 Web API" \
      org.opencontainers.image.vendor="YourOrg" \
      org.opencontainers.image.licenses="MIT"

# BLOCKER 13: Docker HEALTHCHECK — maps to /health/live (liveness probe)
# Docker will restart the container if this fails
HEALTHCHECK --interval=30s \
            --timeout=10s \
            --start-period=20s \
            --retries=3 \
    CMD curl --fail --silent --show-error http://localhost:80/health/live || exit 1

# BLOCKER 14: Use exec form (not shell form) to handle SIGTERM correctly
# Shell form wraps command in /bin/sh -c which doesn't forward signals → zombie processes
ENTRYPOINT ["dotnet", "ProductionApi.dll"]
