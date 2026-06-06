# OrderForge

A **.NET Aspire 13** cloud-native microservices reference implementation demonstrating production-grade distributed systems with full-stack observability via the **Grafana LGTM stack** (Loki · Grafana · Tempo · Mimir).

---

## Table of Contents

- [Overview](#overview)
- [Architecture](#architecture)
- [Prerequisites](#prerequisites)
- [Running Locally](#running-locally)
- [Project Structure](#project-structure)
- [API Reference](#api-reference)
- [Observability](#observability)
- [Configuration](#configuration)
- [Development Workflow](#development-workflow)
- [Production Deployment](#production-deployment)

---

## Overview

OrderForge processes customer orders through two cooperating services:

1. **ApiService** — REST API accepting order CRUD operations, backed by PostgreSQL and Redis
2. **WorkerService** — Background processor that advances orders through `Pending → Processing → Completed`

Every request emits OpenTelemetry traces, metrics, and structured logs. Grafana Alloy collects OTLP signals and routes them to Loki (logs), Tempo (traces), and Mimir (metrics). Three provisioned Grafana dashboards and a critical alerting rule are loaded automatically at startup.

**Runtime:** .NET 10 / C# 14  
**Framework:** .NET Aspire 13.42  
**Deployment:** Aspire CLI (local) · Azure Container Apps (production)

---

## Architecture

```
Client
  │  REST / JSON
  ▼
ApiService ──EF Core──► PostgreSQL
  │         ──Redis───► Redis Cache
  │         ──Channel─► WorkerService ──EF Core──► PostgreSQL
  │
  ├──OTLP──► Grafana Alloy ──► Loki   (logs, 30 days)
  │                        ──► Tempo  (traces, 14 days)
  │                        ──► Mimir  (metrics, 90 days)
  │                               └──► Grafana Dashboards
  │
WorkerService ──OTLP──► Grafana Alloy (same pipeline)
```

The entire stack — application services and the LGTM observability backend — is orchestrated by the Aspire AppHost. No separate Docker Compose step is needed.

---

## Prerequisites

| Tool | Version | Install |
|---|---|---|
| .NET SDK | 10.0+ (preview OK) | https://dotnet.microsoft.com/download/dotnet/10.0 |
| Aspire CLI | latest | `irm https://aspire.dev/install.ps1 \| iex` (Windows) |
| Docker Desktop | latest | https://www.docker.com/products/docker-desktop |

Verify your environment:

```bash
aspire doctor
dotnet --version
docker info
```

---

## Running Locally

```bash
# Clone the repo
git clone https://github.com/your-org/orderforge.git
cd orderforge

# Start the full stack (app services + LGTM observability)
aspire run
```

`aspire run` starts PostgreSQL, Redis, Loki, Tempo, Mimir, Grafana, Alloy, ApiService, and WorkerService — in the right dependency order. The Aspire Dashboard URL is printed in the terminal.

### Local Endpoints

| Service | URL |
|---|---|
| **Aspire Dashboard** | printed by `aspire run` |
| **ApiService** | http://localhost:8080 |
| **Grafana** | http://localhost:3000 |
| **Alloy UI** | http://localhost:12345 |
| **Loki** | http://localhost:3100 |
| **Tempo** | http://localhost:3200 |
| **Mimir** | http://localhost:9009 |

### Send a Test Order

```bash
curl -X POST http://localhost:8080/orders \
  -H "Content-Type: application/json" \
  -d '{
    "customerId": "cust-001",
    "region": "us-east-1",
    "customerTier": "premium",
    "items": [
      { "productId": "prod-42", "quantity": 2, "unitPrice": 29.99 }
    ]
  }'
```

### Useful Aspire CLI Commands

```bash
aspire ps                  # list running AppHosts and dashboard URLs
aspire logs                # stream logs from all resources
aspire otel traces         # view distributed traces in the terminal
aspire otel logs           # view structured logs in the terminal
aspire stop                # stop everything
aspire wait --resource apiservice --status healthy   # block until API is up (CI)
```

---

## Project Structure

```
OrderForge/
├── OrderForge.AppHost/              # Aspire orchestrator — wires all services & infra
│   └── Program.cs
├── OrderForge.ApiService/           # ASP.NET Core Minimal API
│   ├── Endpoints/OrderEndpoints.cs
│   ├── Events/OrderCreatedEvent.cs
│   ├── Metrics/OrderMetrics.cs
│   ├── Models/                      # Order, OrderItem, Customer, OrderStatus
│   ├── Models/Requests/             # CreateOrderRequest, UpdateOrderRequest
│   ├── Validators/
│   └── Data/                        # AppDbContext + EF Core migrations
├── OrderForge.WorkerService/        # .NET BackgroundService
│   ├── Workers/OrderProcessingWorker.cs
│   └── Metrics/WorkerMetrics.cs
├── OrderForge.ServiceDefaults/      # Shared OTEL + health check setup
│   └── Extensions.cs
├── config/
│   ├── alloy/config.alloy           # Grafana Alloy OTLP pipeline
│   ├── loki/config.yaml             # Loki — 30-day log retention
│   ├── tempo/config.yaml            # Tempo — 14-day trace retention
│   ├── mimir/config.yaml            # Mimir — 90-day metric retention
│   └── grafana/provisioning/
│       ├── datasources/             # Loki + Tempo + Mimir data sources
│       ├── dashboards/              # Business KPIs, HTTP Perf, Runtime Health
│       └── alerting/                # High error rate alert rule
├── diagrams/                        # Mermaid architecture diagrams (SRS §3, 6, 7, 11)
├── docs/
│   └── SRS - OrderForge.md         # Software Requirements Specification v1.0.3
├── infra/
│   └── orderforge.bicep             # Azure Container Apps Bicep templates
├── Directory.Packages.props         # Central Package Management — all NuGet versions here
├── Directory.Build.props            # Shared build properties (TFM, LangVersion, etc.)
└── global.json                      # SDK version policy
```

---

## API Reference

| Method | Path | Description | Auth |
|---|---|---|---|
| `GET` | `/health/live` | Liveness probe | None |
| `GET` | `/health/ready` | Readiness probe | None |
| `GET` | `/orders` | List all orders (paged) | Bearer |
| `POST` | `/orders` | Create a new order | Bearer |
| `GET` | `/orders/{id}` | Get order by ID | Bearer |
| `PUT` | `/orders/{id}` | Update order | Bearer |
| `DELETE` | `/orders/{id}` | Soft-delete order | Bearer |
| `GET` | `/metrics` | Prometheus scrape endpoint | Internal |

### Order Status Flow

```
Pending  ──►  Processing  ──►  Completed
```
Orders are never hard-deleted. The `is_deleted` flag and a global EF Core query filter implement soft deletes.

---

## Observability

### Grafana Dashboards

Navigate to **http://localhost:3000** → Dashboards → OrderForge folder.

| Dashboard | Key Panels |
|---|---|
| **Business KPIs** | Order creation rate, failure %, in-flight count, P99 processing duration, worker throughput, worker failure rate |
| **HTTP Performance** | Request rate by route/status, P50/P95/P99 latency, 5xx error rate |
| **Runtime Health** | .NET GC pause time, thread pool queue depth, working set memory |

### Alerting

**Order Failure Rate High** fires when the order failure rate exceeds 5% for 2 consecutive minutes (severity: critical, team: platform).

### Distributed Tracing

Each order creates a distributed trace spanning ApiService → WorkerService via W3C TraceContext propagated through the in-process `Channel<OrderCreatedEvent>`.

```
[POST /orders] ApiService ────────────── ~450ms
  ├── [db] INSERT orders ─────────────── ~30ms
  ├── [cache] SET cache:orders ──────── ~5ms
  └── [produce] Enqueue event ────────── ~1ms

[ProcessOrder] WorkerService ────────── ~380ms
  ├── [db] SELECT orders ─────────────── ~12ms
  ├── [db] UPDATE status=Processing ──── ~8ms
  └── [db] UPDATE status=Completed ───── ~8ms
```

Click any TraceID in Loki logs to jump directly to the trace in Tempo.

### Telemetry Pipeline

```
ApiService/WorkerService
    │  OTLP gRPC :4317
    ▼
Grafana Alloy
    ├──► Loki      (logs via loki.write)
    ├──► Tempo     (traces via otelcol.exporter.otlp)
    └──► Mimir     (metrics via prometheus.remote_write, tenant: orderforge)
```

### Business Metrics

| Metric | Type | Labels |
|---|---|---|
| `orders_created_total` | Counter | `region`, `customer.tier` |
| `orders_failed_total` | Counter | `region`, `failure.reason` |
| `orders_processing_duration_ms` | Histogram | `region` |
| `orders_in_flight` | UpDownCounter | — |
| `worker_jobs_success_total` | Counter | `region` |
| `worker_jobs_failed_total` | Counter | `region`, `exception.type` |
| `worker_job_duration_ms` | Histogram | `region` |
| `worker_jobs_in_flight` | UpDownCounter | — |

---

## Configuration

### Key Environment Variables

| Variable | Set By | Purpose |
|---|---|---|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | AppHost | OTLP gRPC endpoint (Alloy) |
| `OTEL_SERVICE_NAME` | AppHost / ACA | Service name in telemetry |
| `OTEL_RESOURCE_ATTRIBUTES` | ACA only | `service.namespace=orderforge,deployment.environment=production` |
| `OTEL_TRACES_SAMPLER` | ACA only | `parentbased_always_on` |
| `DEPLOYMENT_ENV` | AppHost / Alloy | `local` (dev) / `production` (ACA) |
| `ConnectionStrings__aspiredb` | AppHost / ACA secrets | PostgreSQL connection string |
| `ConnectionStrings__redis` | AppHost / ACA secrets | Redis connection string |

### Package Management

All NuGet versions are declared in **`Directory.Packages.props`** (Central Package Management). Individual `.csproj` files must never include `Version=""` on `PackageReference`. To add a package:

1. Add `<PackageVersion Include="..." Version="..." />` to `Directory.Packages.props`
2. Add `<PackageReference Include="..." />` (no version) to the relevant `.csproj`

---

## Development Workflow

This project is tracked in Jira under the **DP** project (epic DP-1).

### Branch Naming

```
feature/<task-key-lowercase>-<short-slug>
# Examples:
feature/dp-8-otel
feature/dp-11-aca-deployment
```

### Commit Format

```
<type>(<scope>): <summary> [<subtask-key>]

<body>

Refs: <subtask-key>
```

Types: `feat`, `fix`, `chore`, `refactor`, `test`, `docs`  
Scopes: `apphost`, `apiservice`, `workerservice`, `servicedefaults`, `lgtm`, `bicep`

### PR Format

```
<task-key>: <task title>

## Summary
## Changes
## Testing
## Jira
```

### Performance Targets

| Metric | Target |
|---|---|
| API P99 latency | < 500 ms |
| API P95 latency | < 200 ms |
| Throughput | ≥ 500 req/s per instance |
| Worker P95 job time | ≤ 1 s |
| DB query P95 | < 50 ms |
| Redis cache hit rate | ≥ 80% |

---

## Production Deployment

OrderForge deploys to **Azure Container Apps (ACA)** via Bicep.

```bash
# Login
az login
az account set --subscription "<subscription-id>"

# Create resource group
az group create --name orderforge-rg --location eastus

# Deploy infrastructure
az deployment group create \
  --resource-group orderforge-rg \
  --template-file infra/orderforge.bicep \
  --parameters environmentName=orderforge-prod

# Build and push images
az acr build --registry orderforgeacr \
  --image orderforge/apiservice:latest \
  --file src/OrderForge.ApiService/Dockerfile .

az acr build --registry orderforgeacr \
  --image orderforge/workerservice:latest \
  --file src/OrderForge.WorkerService/Dockerfile .
```

### ACA Scaling

| Service | Min | Max | Scale Rule |
|---|---|---|---|
| ApiService | 2 | 10 | HTTP concurrency ≥ 50 |
| WorkerService | 1 | 5 | Queue depth ≥ 20 messages |

Secrets (PostgreSQL connection string, Redis) are stored in Azure Key Vault and accessed via Managed Identity — no hardcoded credentials.

---

## Security

- **No secrets in telemetry** — passwords, tokens, and connection strings are never logged or traced
- **No PII in telemetry** — customer email addresses are excluded from all signals
- **Hashed customer IDs** — only opaque IDs appear in traces/logs (raw customer IDs are not used)
- **TLS in production** — all inter-service and Alloy→backend connections use TLS 1.2+
- **`tls.insecure = true`** — Alloy config is local dev only; production config enforces TLS

---

*OrderForge SRS v1.0.3 — see [docs/SRS - OrderForge.md](docs/SRS%20-%20OrderForge.md)*
