# CLAUDE.md — OrderForge

## Project Overview

OrderForge is a **.NET Aspire 13+** cloud-native microservices reference implementation demonstrating production-grade distributed systems with full-stack observability via the Grafana LGTM stack (Loki, Grafana, Tempo, Mimir).

**Runtime:** .NET 10 / C# 14  
**Framework:** .NET Aspire 13.42  
**Deployment:** Aspire CLI (local), Azure Container Apps (production)

---

## Project Structure

```
OrderForge/
├── OrderForge.AppHost/          # Aspire orchestrator — wires all services & infra
├── OrderForge.ApiService/       # ASP.NET Core Web API (orders CRUD)
│   ├── Endpoints/
│   ├── Models/
│   └── Data/                    # EF Core DbContext, migrations
├── OrderForge.WorkerService/    # .NET BackgroundService (order processing)
│   └── Workers/
├── OrderForge.ServiceDefaults/  # Shared OpenTelemetry + health check setup
│   └── Extensions.cs
├── config/
│   ├── alloy/config.alloy       # Grafana Alloy OTLP pipeline config
│   ├── loki/
│   ├── tempo/
│   ├── mimir/
│   └── grafana/provisioning/
└── infra/
    └── orderforge.bicep         # Azure Container Apps Bicep templates
```

---

## Architecture

### Services

| Service | Role | Key Dependencies |
|---------|------|-----------------|
| `ApiService` | REST API for order CRUD | PostgreSQL (EF Core), Redis cache, Alloy (OTLP) |
| `WorkerService` | Background order processor | PostgreSQL (EF Core), `Channel<OrderCreatedEvent>`, Alloy (OTLP) |
| `AppHost` | Aspire orchestrator | Wires all services, sets `OTEL_EXPORTER_OTLP_ENDPOINT` env vars |

### Data Flow

1. Client → `POST /orders` → ApiService validates, writes to PostgreSQL, sets Redis cache, enqueues `OrderCreatedEvent`
2. WorkerService dequeues event, updates order status `Pending → Processing → Completed`
3. Both services emit OTLP traces/metrics/logs → Grafana Alloy → Loki / Tempo / Mimir → Grafana

### Telemetry Pipeline

```
Services → OTLP gRPC (:4317) → Alloy → Loki (logs)
                                      → Tempo (traces)
                                      → Mimir (metrics via remote_write)
                                           → Grafana dashboards
```

---

## Running Locally

The entire stack (app services + LGTM observability) is orchestrated by the AppHost. No separate Docker Compose step needed.

```bash
# Install the Aspire CLI (one-time)
irm https://aspire.dev/install.ps1 | iex   # Windows
# curl -sSL https://aspire.dev/install.sh | bash  # macOS/Linux

# Run everything
aspire run

# Aspire Dashboard: URL printed in terminal output
# Grafana:          http://localhost:3000
# Alloy UI:         http://localhost:12345
```

Useful commands:
```bash
aspire ps              # list running AppHosts
aspire logs            # stream logs
aspire otel traces     # view traces in terminal
aspire stop            # stop everything
```

Test with:
```bash
curl -X POST http://localhost:8080/orders \
  -H "Content-Type: application/json" \
  -d '{"customerId":"cust-001","region":"us-east-1","customerTier":"premium","items":[{"productId":"prod-42","quantity":2,"unitPrice":29.99}]}'
```

---

## Key Conventions

### Package Management

This solution uses **Central Package Management (CPM)**. All NuGet package versions are declared in `Directory.Packages.props` — individual `.csproj` files must **never** include `Version=""` on a `PackageReference`.

- To add a package: add `<PackageVersion Include="..." Version="..." />` to `Directory.Packages.props`, then add `<PackageReference Include="..." />` (no version) in the relevant `.csproj`.
- Current key versions: **Aspire 13.42.0**, OpenTelemetry 1.12.0, .NET 10.0.0 extensions.
- When upgrading, update `Directory.Packages.props` only — never touch `.csproj` version attributes.

### OpenTelemetry

- **Never** use vendor-specific telemetry SDKs — OpenTelemetry only
- All services configure OTEL via `AddServiceDefaults()` from `OrderForge.ServiceDefaults`
- Exporters are configured via `OTEL_EXPORTER_OTLP_ENDPOINT` env var (set by AppHost)
- Meter names: `"OrderForge.ApiService"` and `"OrderForge.WorkerService"`
- Activity source: `"OrderForge.*"` (matches both services)

### Span Naming

Use `"<Verb><Noun>"` in PascalCase:
```csharp
// Correct
_activitySource.StartActivity("ProcessOrder", ActivityKind.Consumer);

// Always set these tags on custom spans
activity?.SetTag("order.id", orderId);
activity?.SetTag("order.region", region);

// Always record errors this way
activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
activity?.RecordException(ex);
```

### Trace Context Propagation

HTTP is automatic. For `Channel<T>` messages, manually carry context:
```csharp
// Producer: embed Activity.Current?.Context in the event record
// Consumer: pass evt.TraceContext as parent to StartActivity()
```

### Metrics Naming

| Pattern | Example |
|---------|---------|
| Counters | `orders.created`, `orders.failed`, `worker.jobs.success` |
| Histograms | `orders.processing.duration` (unit: `ms`), `worker.job.duration` (unit: `ms`) |
| UpDownCounters | `orders.in_flight`, `worker.jobs.in_flight` |

Always include a `region` tag. Failure counters also tag `failure.reason` or `exception.type`.

### Structured Logging

Use `ILogger` message templates with named parameters — never string interpolation:
```csharp
// Correct
_logger.LogInformation("Order {OrderId} processed in {ElapsedMs}ms", evt.OrderId, ms);

// Wrong
_logger.LogInformation($"Order {evt.OrderId} processed");
```

### Database

- EF Core with `AppDbContext` — shared between ApiService and WorkerService
- Connection string name: `"aspiredb"` (registered in AppHost as `postgres.AddDatabase("aspiredb")`)
- Soft deletes: `Order` has `IsDeleted` with a global query filter — never hard-delete orders
- All migrations must be **idempotent**
- `Order.TotalAmount`: precision (18, 2)

### Caching

- Redis client name: `"redis"`
- Cache key pattern: `cache:orders` (TTL: 60 seconds)
- Pattern: read-through cache in ApiService only

---

## Security Constraints

These are hard requirements — never violate them:

1. **Secrets never in telemetry** — no passwords, tokens, or connection strings in logs, span attributes, metric labels, or dashboard queries
2. **PII never in telemetry** — customer email addresses must not appear anywhere in traces or logs
3. **Customer IDs in telemetry** — use hashed/opaque IDs only (not raw customer IDs)
4. **Order IDs** — safe to use in traces and logs
5. **TLS in production** — all inter-service and Alloy→backend connections must use TLS 1.2+; `tls.insecure = true` is local dev only

---

## Performance Targets (from SRS)

| Metric | Target |
|--------|--------|
| API P99 latency | < 500 ms |
| API P95 latency | < 200 ms |
| Throughput | ≥ 500 req/s per instance |
| Worker P95 job time | ≤ 1 s |
| DB query P95 | < 50 ms |
| Redis cache hit rate | ≥ 80% |

---

## API Endpoints

| Method | Path | Auth |
|--------|------|------|
| GET | `/health/live` | None |
| GET | `/health/ready` | None |
| GET | `/orders` | Bearer |
| POST | `/orders` | Bearer |
| GET | `/orders/{id}` | Bearer |
| PUT | `/orders/{id}` | Bearer |
| DELETE | `/orders/{id}` | Bearer (soft-delete) |
| GET | `/metrics` | Internal only |

---

## Resource Attributes (Required on All Telemetry)

| Attribute | Example |
|-----------|---------|
| `service.name` | `apiservice` |
| `service.version` | `1.2.0` |
| `service.namespace` | `orderforge` |
| `deployment.environment` | `production` |
| `host.name` | `pod-xyz-123` |

---

## Environment Variables

| Variable | Set By | Purpose |
|----------|--------|---------|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | AppHost | OTLP gRPC endpoint for Alloy |
| `OTEL_SERVICE_NAME` | AppHost / ACA | Service name in telemetry |
| `OTEL_RESOURCE_ATTRIBUTES` | ACA only | `service.namespace=orderforge,deployment.environment=production` |
| `OTEL_TRACES_SAMPLER` | ACA only | `parentbased_always_on` |
| `DEPLOYMENT_ENV` | Alloy container | Injected as `deployment.environment` label |
| `ConnectionStrings__aspiredb` | AppHost / ACA secrets | PostgreSQL |
| `ConnectionStrings__redis` | AppHost / ACA secrets | Redis |

---

## Production Deployment (Azure Container Apps)

- Bicep templates: `infra/orderforge.bicep`
- ApiService: external ingress, min 2 / max 10 replicas, scales on HTTP concurrency (50)
- WorkerService: internal only, min 1 / max 5 replicas, scales on queue depth (20 messages)
- Secrets via Azure Key Vault + Managed Identity (no hardcoded credentials)
- Images built and pushed via `az acr build` to ACR `orderforgeacr`

---

## Development Workflow

This project is tracked in Jira under the **DP** project (epic DP-1). Each Jira task (DP-4 through DP-12) has subtasks. Follow this workflow for every task.

### 1. Implementation Plan (before writing any code)

Before starting a Jira task, produce a written implementation plan covering:

- **Goal** — one sentence summary of what this task delivers
- **Affected files** — list every file to be created or modified
- **Approach** — step-by-step description of the implementation
- **Subtask mapping** — which subtask each step corresponds to
- **Risks / open questions** — anything that needs a decision before proceeding

Post the plan and **wait for explicit approval** before writing any code. Do not proceed until the user confirms.

**Upon approval**, transition the Jira task and all its subtasks to **In Progress**:
- Use `transitionJiraIssue` to move the parent task to `In Progress`
- Use `transitionJiraIssue` to move every subtask to `In Progress`

**Create a feature branch** from `main` using the naming convention:
```
feature/<task-key-lowercase>-<short-slug>
```
Examples: `feature/dp-5-apiservice`, `feature/dp-7-database-layer`, `feature/dp-8-otel`

All commits for this task go on this branch. Merge into `main` only after PR approval.

### 2. Subtask Commits

Implement one subtask at a time. When a subtask is complete:

1. Create a Git commit with a message that follows this structure:

```
<type>(<scope>): <short summary> [<subtask-key>]

<body — what was done and why, including any non-obvious decisions>

Refs: <subtask-key>
```

Rules:
- `<type>`: `feat`, `fix`, `chore`, `refactor`, `test`, or `docs`
- `<scope>`: the project or area affected (e.g. `apphost`, `apiservice`, `workerservice`, `servicedefaults`, `lgtm`, `bicep`)
- First line (header) must be ≤ 72 characters
- Full message must be ≤ 2000 characters
- Body must explain *what* changed and *why* — not just repeat the summary

Example:
```
feat(apiservice): add Redis read-through cache for orders [DP-19]

Implemented read-through cache in GET /orders and GET /orders/{id}
using the "redis" named client. Cache key: "cache:orders", TTL: 60s.
Write-through on POST /orders. No cache in WorkerService (DB only).

Refs: DP-19
```

2. **After committing**, post the commit message as a comment on the corresponding Jira subtask (e.g. DP-19). Use the full commit message — header + body — as the comment body.

3. **After posting the comment**, transition the subtask to **In Review** using `transitionJiraIssue`.

### 3. Pull Request (after all subtasks for a task are done)

When all subtasks for a Jira task are complete:

1. Create a PR with:

```
<task-key>: <task title>

## Summary
<2–4 sentences describing what the PR delivers>

## Changes
<bullet list of the key changes made>

## Testing
<how to verify the changes work locally>

## Jira
Task: <task-key>
Subtasks: <comma-separated list of subtask keys>
```

Rules:
- PR title format: `DP-X: <task title>`
- Full PR description must be ≤ 2000 characters
- Include `aspire run` verification steps where applicable

2. **After the PR is merged**, post the full PR description as a comment on the corresponding Jira task (e.g. DP-4). Use the PR title as the comment heading and the PR body as the comment body.

3. **After posting the PR comment**, transition the Jira task to **In Review** using `transitionJiraIssue`.

4. **Ask the user to review the PR** — say explicitly: "Please review the PR for `<task-key>`. Reply 'approved' when ready to merge."

5. **Upon approval**, merge the PR into `main`:
   - Use the GitHub MCP tool or `git merge` to merge the feature branch into `main`

6. **After merging**, transition the Jira task and all its subtasks to **Done**:
   - Use `transitionJiraIssue` to move every subtask to `Done`
   - Use `transitionJiraIssue` to move the parent task to `Done`
