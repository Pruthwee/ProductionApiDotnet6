# 🚀 ProductionApi — ASP.NET Core 6 Web API

A **production-grade**, **single `.csproj`** ASP.NET Core 6 Web API addressing **25+ containerization blockers**.

---

## 📋 Containerization Blockers Addressed

| # | Blocker | Solution | File |
|---|---------|----------|------|
| 1 | Unstructured / missing logs | Serilog with Console + File sinks, structured JSON | `Program.cs` |
| 2 | Hardcoded secrets | Environment variable injection; no secrets in image | `Dockerfile`, `docker-compose.yml` |
| 3 | No JWT authentication | Full JWT Bearer authentication + authorization policies | `Program.cs` |
| 4 | No API versioning | `Microsoft.AspNetCore.Mvc.Versioning` with URL segment versioning | `Program.cs` |
| 5 | No API documentation | Swagger/OpenAPI with versioning + Bearer auth support | `Program.cs` |
| 6 | Wildcard CORS in production | Environment-aware CORS — wildcard only in dev | `Program.cs` |
| 7 | No rate limiting | IP + Client rate limiting via `AspNetCoreRateLimit` | `Program.cs`, `appsettings.json` |
| 8 | No response compression | Gzip + Brotli compression enabled | `Program.cs` |
| 9 | No health checks | Liveness, readiness, memory health checks | `HealthChecks/HealthChecks.cs` |
| 10 | No input validation | FluentValidation with auto-validation | `Program.cs`, `Models/Models.cs` |
| 11 | No response caching | `ResponseCaching` middleware + per-endpoint cache headers | `Program.cs` |
| 12 | Unhandled exceptions leak details | Global exception filter + middleware returning ProblemDetails | `Filters/`, `Middleware/` |
| 13 | Missing security headers | X-Content-Type-Options, X-Frame-Options, HSTS, etc. | `Program.cs` |
| 14 | No request tracing across replicas | Correlation ID middleware propagated via headers | `Middleware/CorrelationIdMiddleware.cs` |
| 15 | No per-request structured logging | Request/response logging middleware with timing | `Middleware/RequestLoggingMiddleware.cs` |
| 16 | Global exception swallows context | GlobalExceptionMiddleware with env-aware detail | `Middleware/GlobalExceptionMiddleware.cs` |
| 17 | Single-stage Docker build (huge image) | Multi-stage Dockerfile: SDK → publish → Alpine runtime | `Dockerfile` |
| 18 | Root user in container | Non-root user (uid 1001) created and switched to | `Dockerfile` |
| 19 | No Docker HEALTHCHECK | `HEALTHCHECK` directive pointing to `/health/live` | `Dockerfile` |
| 20 | SIGTERM not handled (zombie processes) | Exec-form `ENTRYPOINT`, graceful shutdown with drain sleep | `Dockerfile`, `Program.cs` |
| 21 | Secrets baked into image | All secrets via `ENV` / K8s secrets at runtime | `Dockerfile`, `k8s-deployment.yaml` |
| 22 | No OCI labels (untraceability) | `org.opencontainers.image.*` labels with build args | `Dockerfile` |
| 23 | Resource starvation | CPU/Memory limits in `docker-compose.yml` and K8s manifest | `docker-compose.yml`, `k8s-deployment.yaml` |
| 24 | Build cache invalidated every run | `.csproj`-first COPY pattern for layer caching | `Dockerfile` |
| 25 | Dev artifacts in production image | `.dockerignore` excludes `bin/`, `obj/`, IDE files, secrets | `.dockerignore` |
| 26 | K8s liveness/readiness probes missing | Dedicated `/health/live` and `/health/ready` endpoints + K8s YAML | `k8s-deployment.yaml` |
| 27 | No auto-scaling | HorizontalPodAutoscaler (CPU + memory based) | `k8s-deployment.yaml` |
| 28 | No CI/CD pipeline | GitHub Actions: build → scan → docker build → push | `.github/workflows/ci-cd.yml` |

---

## 🏗️ Project Structure

```
ProductionApi/
├── ProductionApi.csproj          ← Single .csproj (all dependencies here)
├── Program.cs                    ← App entry point, all middleware wired up
├── appsettings.json              ← Default config
├── appsettings.Development.json  ← Dev overrides
├── Dockerfile                    ← Multi-stage build
├── docker-compose.yml            ← Local dev / integration
├── .dockerignore                 ← Clean image builds
├── k8s-deployment.yaml           ← Kubernetes manifests
├── Configuration/
│   └── Settings.cs               ← Typed config models
├── Controllers/
│   ├── AuthController.cs         ← POST /api/v1/auth/login
│   ├── WeatherController.cs      ← GET  /api/v1/weather
│   └── DiagnosticsController.cs  ← GET  /api/v1/diagnostics/info
├── Filters/
│   └── GlobalExceptionFilter.cs  ← Controller-level exception filter
├── HealthChecks/
│   └── HealthChecks.cs           ← Liveness, Readiness, Memory checks
├── Middleware/
│   ├── CorrelationIdMiddleware.cs ← Request tracing
│   ├── GlobalExceptionMiddleware.cs
│   └── RequestLoggingMiddleware.cs
├── Models/
│   └── Models.cs                 ← DTOs, responses, FluentValidation validators
└── Services/
    └── Services.cs               ← TokenService, WeatherService
```

---

## 🚀 Quick Start

### Run with Docker Compose

```bash
# Clone and enter directory
git clone https://github.com/yourorg/production-api.git
cd production-api

# Set your JWT secret (required)
export JWT_SECRET="your-super-secret-at-least-32-characters-long!!"

# Build and run
docker compose up --build

# API is available at http://localhost:5000
# Swagger UI:         http://localhost:5000/swagger
# Health (all):       http://localhost:5000/health
# Liveness probe:     http://localhost:5000/health/live
# Readiness probe:    http://localhost:5000/health/ready
# System info:        http://localhost:5000/api/v1/diagnostics/info
```

### Run locally (dotnet CLI)

```bash
dotnet restore
dotnet run
```

---

## 🔑 Authentication

```bash
# Login (Admin)
curl -X POST http://localhost:5000/api/v1/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@example.com","password":"Admin@123"}'

# Login (User)
curl -X POST http://localhost:5000/api/v1/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"user@example.com","password":"User@123"}'

# Use the returned token:
curl http://localhost:5000/api/v1/weather \
  -H "Authorization: Bearer <TOKEN>"
```

---

## 🐳 Build Docker Image Manually

```bash
docker build \
  --build-arg BUILD_DATE=$(date -u +"%Y-%m-%dT%H:%M:%SZ") \
  --build-arg VCS_REF=$(git rev-parse HEAD) \
  --build-arg VERSION=1.0.0 \
  -t production-api:1.0.0 \
  .

docker run -d \
  -p 5000:80 \
  -e JwtSettings__Secret="your-secret-32-chars-minimum!!" \
  -e ASPNETCORE_ENVIRONMENT=Production \
  production-api:1.0.0
```

---

## ☸️ Deploy to Kubernetes

```bash
# Create the JWT secret
kubectl create secret generic api-secrets \
  --from-literal=jwt-secret="your-production-secret-at-least-32-chars!!"

# Apply manifests
kubectl apply -f k8s-deployment.yaml

# Check pods
kubectl get pods -l app=production-api
kubectl logs -l app=production-api -f
```

---

## 🔐 Production Checklist

- [ ] Replace `JwtSettings__Secret` with a 32+ character random secret
- [ ] Set `AllowedOrigins` to your actual frontend domain
- [ ] Restrict Swagger to non-production environments
- [ ] Enable HTTPS and configure TLS termination at ingress/load balancer
- [ ] Set up a real user store (DB + password hashing) in `AuthController`
- [ ] Configure external log aggregation (Seq, ELK, Azure Monitor, etc.)
- [ ] Enable `read_only: true` in docker-compose once log path uses volume

---

## 📄 License

MIT
