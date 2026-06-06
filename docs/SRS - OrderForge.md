# Software Requirements Specification (SRS)
## OrderForge

**Document Version:** 1.0.3  
**Date:** 2026-06-03  
**Status:** Draft  
**Author:** Alex  

---

## Table of Contents

1. [Introduction](#1-introduction)
2. [Overall Description](#2-overall-description)
3. [System Architecture](#3-system-architecture)
4. [Aspire AppHost Configuration](#4-aspire-apphost-configuration)
5. [Service Components](#5-service-components)
6. [Observability & Telemetry](#6-observability--telemetry)
7. [Grafana Alloy Configuration](#7-grafana-alloy-configuration)
8. [Business Metrics](#8-business-metrics)
9. [Distributed Tracing](#9-distributed-tracing)
10. [Grafana Dashboards & Queries](#10-grafana-dashboards--queries)
11. [Data Requirements](#11-data-requirements)
12. [Non-Functional Requirements](#12-non-functional-requirements)
13. [Security Requirements](#13-security-requirements)
14. [Deployment & Infrastructure](#14-deployment--infrastructure)
15. [Appendix](#15-appendix)

---

## 1. Introduction

### 1.1 Purpose

This Software Requirements Specification (SRS) document describes the functional and non-functional requirements for the **OrderForge** — a cloud-native, observable microservices reference implementation built on **.NET Aspire 13+**. The application demonstrates best practices for distributed systems including structured logging, distributed tracing, metrics collection, and centralized observability using the Grafana LGTM stack (Loki, Grafana, Tempo, Mimir).

### 1.2 Scope

OrderForge covers:

- A multi-service .NET Aspire 13+ solution with an AppHost orchestrator
- An API Gateway service (frontend HTTP API)
- A background Worker service
- A PostgreSQL database with EF Core integration
- A Redis cache layer
- Full OpenTelemetry instrumentation (traces, metrics, logs)
- Grafana Alloy as the telemetry collector/pipeline
- Grafana, Loki, Tempo, and Mimir as the observability backend
- Business-level KPI dashboards in Grafana

### 1.3 Definitions and Acronyms

| Term | Definition |
|------|-----------|
| Aspire | .NET Aspire 13+ — an opinionated cloud-ready stack for building observable, distributed applications |
| AppHost | The orchestration project in .NET Aspire that wires up all services and dependencies |
| OTEL | OpenTelemetry — vendor-neutral observability framework |
| OTLP | OpenTelemetry Protocol — the wire protocol for telemetry export |
| Alloy | Grafana Alloy — the OpenTelemetry-compatible collector pipeline |
| Loki | Grafana Loki — log aggregation system |
| Tempo | Grafana Tempo — distributed tracing backend |
| Mimir | Grafana Mimir — scalable Prometheus-compatible metrics store |
| SLO | Service Level Objective |
| SLI | Service Level Indicator |
| SRS | Software Requirements Specification |
| EF Core | Entity Framework Core — ORM for .NET |
| PromQL | Prometheus Query Language |
| LogQL | Loki Query Language |
| TraceQL | Tempo's trace query language |

### 1.4 References

- [.NET Aspire Documentation](https://learn.microsoft.com/en-us/dotnet/aspire/)
- [OpenTelemetry .NET SDK](https://github.com/open-telemetry/opentelemetry-dotnet)
- [Grafana Alloy Documentation](https://grafana.com/docs/alloy/)
- [Grafana Loki Documentation](https://grafana.com/docs/loki/)
- [Grafana Tempo Documentation](https://grafana.com/docs/tempo/)
- [Grafana Mimir Documentation](https://grafana.com/docs/mimir/)

---

## 2. Overall Description

### 2.1 Product Perspective

OrderForge is a self-contained reference system that demonstrates how to build a production-grade distributed application using the .NET Aspire ecosystem. It serves as:

- A learning resource for teams adopting .NET Aspire
- A baseline for real-world microservices projects
- A demonstration of full-stack observability with the Grafana LGTM stack

### 2.2 Product Functions

The application implements the following high-level capabilities:

1. **Order Processing Pipeline** — accept, validate, and process customer orders via a REST API
2. **Background Job Execution** — scheduled and event-driven background tasks via a Worker service
3. **Persistent Storage** — store orders and related entities in PostgreSQL
4. **Caching** — cache frequently read data in Redis
5. **Full Observability** — emit OpenTelemetry signals (traces, metrics, logs) to Grafana Alloy → LGTM stack
6. **Business KPI Tracking** — expose and visualize custom business metrics

### 2.3 User Classes and Characteristics

| User Class | Description |
|------------|-------------|
| Developer | Runs the solution locally via `dotnet run --project AppHost`; uses Aspire Dashboard |
| Operations | Monitors live services via Grafana dashboards and alerting |
| QA Engineer | Validates traces and logs against acceptance criteria |
| Architect | Reviews SRS; evaluates the system design |

### 2.4 Operating Environment

- **Runtime:** .NET 10.0+
- **Language:** C# 14
- **Framework:** .NET Aspire 13+
- **Container Runtime:** Docker / Podman (local); Azure Container Apps (production)
- **OS:** Linux (containers), Windows/macOS (developer workstations)
- **Observability Stack:** Grafana Alloy, Loki 3.x, Tempo 2.x, Mimir 2.x, Grafana 11.x

### 2.5 Constraints

- All services must export telemetry via OTLP/gRPC or OTLP/HTTP
- No vendor-specific SDKs may be used for telemetry (OpenTelemetry only)
- Secrets must not appear in logs or traces
- All database migrations must be idempotent

---

## 3. System Architecture

### 3.1 High-Level Architecture

```mermaid
graph TB
    subgraph Client["Client Layer"]
        HTTP["HTTP Client / Browser"]
    end

    subgraph Aspire["Aspire Solution"]
        AppHost["AppHost Orchestrator"]
        API["ApiService\n(ASP.NET Core)"]
        Worker["WorkerService\n(.NET Worker)"]
    end

    subgraph Storage["Data Layer"]
        PG["PostgreSQL\n(EF Core)"]
        Redis["Redis Cache"]
    end

    subgraph Observability["Observability Stack"]
        Alloy["Grafana Alloy\n(OTLP Collector)"]
        Loki["Loki\n(Logs)"]
        Tempo["Tempo\n(Traces)"]
        Mimir["Mimir\n(Metrics)"]
        Grafana["Grafana\n(Dashboards)"]
    end

    HTTP -->|REST / JSON| API
    API -->|EF Core| PG
    API -->|StackExchange.Redis| Redis
    API -->|Publishes jobs| Worker
    Worker -->|EF Core| PG

    AppHost -.->|Orchestrates| API
    AppHost -.->|Orchestrates| Worker

    API -->|OTLP gRPC| Alloy
    Worker -->|OTLP gRPC| Alloy

    Alloy -->|Loki push API| Loki
    Alloy -->|Tempo OTLP| Tempo
    Alloy -->|Remote write| Mimir

    Loki --> Grafana
    Tempo --> Grafana
    Mimir --> Grafana
```

### 3.2 Service Interaction Diagram

```mermaid
sequenceDiagram
    participant C as Client
    participant A as ApiService
    participant R as Redis
    participant DB as PostgreSQL
    participant W as WorkerService
    participant Al as Alloy

    C->>+A: POST /orders
    A->>R: GET cache:orders (miss)
    R-->>A: null
    A->>+DB: INSERT order
    DB-->>-A: order_id
    A->>R: SET cache:orders (TTL 60s)
    A->>W: Enqueue(OrderCreatedEvent)
    A-->>-C: 201 Created {orderId}

    W->>+DB: UPDATE order SET status=Processing
    DB-->>-W: ok
    W->>Al: Emit span + metric order.processed

    A->>Al: Emit trace span + log entry
```

### 3.3 Deployment Topology

```mermaid
graph LR
    subgraph Docker["Docker Compose (local) / Azure Container Apps (production)"]
        direction TB
        api["orderforge-api\n:8080"]
        worker["orderforge-worker"]
        pg["postgres:16\n:5432"]
        redis["redis:7\n:6379"]
        alloy["grafana/alloy\n:4317 (gRPC)\n:4318 (HTTP)"]
        loki["grafana/loki\n:3100"]
        tempo["grafana/tempo\n:3200"]
        mimir["grafana/mimir\n:9009"]
        grafana["grafana/grafana\n:3000"]
    end

    api --> pg
    api --> redis
    worker --> pg
    api -->|OTLP| alloy
    worker -->|OTLP| alloy
    alloy --> loki
    alloy --> tempo
    alloy --> mimir
    grafana --> loki
    grafana --> tempo
    grafana --> mimir
```

---

## 4. Aspire AppHost Configuration

### 4.1 Project Structure

```
OrderForge/
├── OrderForge.AppHost/          # Orchestration project
│   ├── Program.cs
│   └── OrderForge.AppHost.csproj
├── OrderForge.ApiService/       # ASP.NET Core Web API
│   ├── Program.cs
│   ├── Endpoints/
│   ├── Models/
│   ├── Data/
│   └── OrderForge.ApiService.csproj
├── OrderForge.WorkerService/    # .NET Background Worker
│   ├── Program.cs
│   ├── Workers/
│   └── OrderForge.WorkerService.csproj
├── OrderForge.ServiceDefaults/  # Shared extension methods
│   ├── Extensions.cs
│   └── OrderForge.ServiceDefaults.csproj
└── docker-compose.observability.yml
```

### 4.2 AppHost Program.cs

The AppHost is the single entry point for the entire stack — application services **and** the full LGTM observability stack. No separate `docker-compose.observability.yml` is needed; everything is orchestrated by Aspire.

```csharp
var builder = DistributedApplication.CreateBuilder(args);

// ── Infrastructure ────────────────────────────────────────────────────────────

var postgres = builder
    .AddPostgres("postgres")
    .WithDataVolume("orderforge-pg-data")
    .WithPgAdmin();

var db = postgres.AddDatabase("aspiredb");

var redis = builder
    .AddRedis("redis")
    .WithDataVolume("orderforge-redis-data")
    .WithRedisInsight();

// ── Observability: LGTM Stack ─────────────────────────────────────────────────

var loki = builder
    .AddContainer("loki", "grafana/loki", "3.0.0")
    .WithBindMount("./config/loki/config.yaml", "/etc/loki/config.yaml")
    .WithArgs("-config.file=/etc/loki/config.yaml")
    .WithEndpoint(3100, 3100, name: "http", scheme: "http");

var tempo = builder
    .AddContainer("tempo", "grafana/tempo", "2.4.0")
    .WithBindMount("./config/tempo/config.yaml", "/etc/tempo/config.yaml")
    .WithArgs("-config.file=/etc/tempo/config.yaml")
    .WithEndpoint(3200, 3200, name: "http", scheme: "http")
    .WithEndpoint(9095, 9095, name: "grpc", scheme: "http");

var mimir = builder
    .AddContainer("mimir", "grafana/mimir", "2.12.0")
    .WithBindMount("./config/mimir/config.yaml", "/etc/mimir/config.yaml")
    .WithArgs("--config.file=/etc/mimir/config.yaml", "--target=all")
    .WithEndpoint(9009, 9009, name: "http", scheme: "http");

var grafana = builder
    .AddContainer("grafana", "grafana/grafana", "11.0.0")
    .WithBindMount("./config/grafana/provisioning", "/etc/grafana/provisioning")
    .WithEnvironment("GF_AUTH_ANONYMOUS_ENABLED", "true")
    .WithEnvironment("GF_AUTH_ANONYMOUS_ORG_ROLE", "Admin")
    .WithEnvironment("GF_FEATURE_TOGGLES_ENABLE", "traceqlEditor metricsSummary")
    .WithEndpoint(3000, 3000, name: "ui", scheme: "http")
    .WaitFor(loki)
    .WaitFor(tempo)
    .WaitFor(mimir);

var alloy = builder
    .AddContainer("alloy", "grafana/alloy", "latest")
    .WithBindMount("./config/alloy/config.alloy", "/etc/alloy/config.alloy")
    .WithArgs("run", "/etc/alloy/config.alloy")
    .WithEnvironment("DEPLOYMENT_ENV", "local")
    .WithEndpoint(4317, 4317, name: "otlp-grpc", scheme: "http")
    .WithEndpoint(4318, 4318, name: "otlp-http", scheme: "http")
    .WithEndpoint(12345, 12345, name: "ui", scheme: "http")
    .WaitFor(loki)
    .WaitFor(tempo)
    .WaitFor(mimir);

// ── Application Services ──────────────────────────────────────────────────────

var api = builder
    .AddProject<Projects.OrderForge_ApiService>("apiservice")
    .WithReference(db)
    .WithReference(redis)
    .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", alloy.GetEndpoint("otlp-grpc"))
    .WithExternalHttpEndpoints()
    .WaitFor(alloy);

builder
    .AddProject<Projects.OrderForge_WorkerService>("workerservice")
    .WithReference(db)
    .WithReference(redis)
    .WithReference(api)
    .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", alloy.GetEndpoint("otlp-grpc"))
    .WaitFor(alloy);

builder.Build().Run();
```

### 4.3 ServiceDefaults Extensions

```csharp
// OrderForge.ServiceDefaults/Extensions.cs

public static class Extensions
{
    public static IHostApplicationBuilder AddServiceDefaults(
        this IHostApplicationBuilder builder)
    {
        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();
        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });
        return builder;
    }

    public static IHostApplicationBuilder ConfigureOpenTelemetry(
        this IHostApplicationBuilder builder)
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddProcessInstrumentation()
                    // Custom business meters
                    .AddMeter("OrderForge.ApiService")
                    .AddMeter("OrderForge.WorkerService");
            })
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(opts =>
                    {
                        opts.RecordException = true;
                    })
                    .AddHttpClientInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation()
                    .AddRedisInstrumentation()
                    .AddSource("OrderForge.*");
            });

        builder.AddOpenTelemetryExporters();
        return builder;
    }

    private static IHostApplicationBuilder AddOpenTelemetryExporters(
        this IHostApplicationBuilder builder)
    {
        var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            builder.Services.AddOpenTelemetry()
                .UseOtlpExporter();
        }

        return builder;
    }

    public static IHostApplicationBuilder AddDefaultHealthChecks(
        this IHostApplicationBuilder builder)
    {
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);
        return builder;
    }
}
```

---

## 5. Service Components

### 5.1 ApiService

#### 5.1.1 Responsibilities

- Expose REST endpoints for order CRUD operations
- Validate incoming requests using FluentValidation
- Read/write data via EF Core → PostgreSQL
- Read-through cache via Redis (TTL: 60 s)
- Publish `OrderCreatedEvent` to WorkerService message channel
- Emit OTEL traces, metrics, and structured logs

#### 5.1.2 Endpoints

| Method | Path | Description | Auth |
|--------|------|-------------|------|
| `GET` | `/health/live` | Liveness probe | None |
| `GET` | `/health/ready` | Readiness probe | None |
| `GET` | `/orders` | List all orders (paged) | Bearer |
| `POST` | `/orders` | Create a new order | Bearer |
| `GET` | `/orders/{id}` | Get order by ID | Bearer |
| `PUT` | `/orders/{id}` | Update order | Bearer |
| `DELETE` | `/orders/{id}` | Soft-delete order | Bearer |
| `GET` | `/metrics` | Prometheus scrape endpoint | Internal |

#### 5.1.3 ApiService Program.cs

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDbContext<AppDbContext>("aspiredb");
builder.AddRedisClient("redis");

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Custom business metrics
builder.Services.AddSingleton<OrderMetrics>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();

app.MapDefaultEndpoints();       // /health/live, /health/ready
app.MapOrderEndpoints();         // /orders

app.Run();
```

#### 5.1.4 Custom Metrics Registration

```csharp
// OrderMetrics.cs
public sealed class OrderMetrics
{
    private readonly Counter<long> _ordersCreated;
    private readonly Counter<long> _ordersFailed;
    private readonly Histogram<double> _orderProcessingDuration;
    private readonly UpDownCounter<long> _ordersInFlight;

    public OrderMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create("OrderForge.ApiService");

        _ordersCreated = meter.CreateCounter<long>(
            "orders.created",
            unit: "{orders}",
            description: "Total number of orders successfully created");

        _ordersFailed = meter.CreateCounter<long>(
            "orders.failed",
            unit: "{orders}",
            description: "Total number of orders that failed validation or processing");

        _orderProcessingDuration = meter.CreateHistogram<double>(
            "orders.processing.duration",
            unit: "ms",
            description: "Time taken to process an order end-to-end");

        _ordersInFlight = meter.CreateUpDownCounter<long>(
            "orders.in_flight",
            unit: "{orders}",
            description: "Number of orders currently being processed");
    }

    public void RecordOrderCreated(string region, string tier) =>
        _ordersCreated.Add(1,
            new("region", region),
            new("customer.tier", tier));

    public void RecordOrderFailed(string region, string reason) =>
        _ordersFailed.Add(1,
            new("region", region),
            new("failure.reason", reason));

    public void RecordProcessingDuration(double ms, string region) =>
        _orderProcessingDuration.Record(ms, new("region", region));

    public void IncrementInFlight() => _ordersInFlight.Add(1);
    public void DecrementInFlight() => _ordersInFlight.Add(-1);
}
```

### 5.2 WorkerService

#### 5.2.1 Responsibilities

- Consume `OrderCreatedEvent` messages from a channel
- Execute long-running order processing logic
- Update order status in PostgreSQL
- Emit spans and metrics for each job execution

#### 5.2.2 WorkerService Program.cs

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDbContext<AppDbContext>("aspiredb");

builder.Services.AddSingleton<Channel<OrderCreatedEvent>>(
    Channel.CreateUnbounded<OrderCreatedEvent>());

builder.Services.AddSingleton<WorkerMetrics>();
builder.Services.AddHostedService<OrderProcessingWorker>();

var host = builder.Build();
host.Run();
```

#### 5.2.3 Worker Implementation

```csharp
// OrderProcessingWorker.cs
public class OrderProcessingWorker : BackgroundService
{
    private readonly ILogger<OrderProcessingWorker> _logger;
    private readonly Channel<OrderCreatedEvent> _channel;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkerMetrics _metrics;
    private static readonly ActivitySource _activitySource =
        new("OrderForge.WorkerService");

    public OrderProcessingWorker(
        ILogger<OrderProcessingWorker> logger,
        Channel<OrderCreatedEvent> channel,
        IServiceScopeFactory scopeFactory,
        WorkerMetrics metrics)
    {
        _logger = logger;
        _channel = channel;
        _scopeFactory = scopeFactory;
        _metrics = metrics;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var evt in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            using var activity = _activitySource.StartActivity(
                "ProcessOrder",
                ActivityKind.Consumer);

            activity?.SetTag("order.id", evt.OrderId);
            activity?.SetTag("order.region", evt.Region);

            var sw = Stopwatch.StartNew();
            try
            {
                _metrics.IncrementInFlight();
                await ProcessOrderAsync(evt, stoppingToken);
                sw.Stop();

                _metrics.RecordJobSuccess(evt.Region, sw.Elapsed.TotalMilliseconds);
                _logger.LogInformation(
                    "Order {OrderId} processed successfully in {ElapsedMs}ms",
                    evt.OrderId, sw.Elapsed.TotalMilliseconds);
            }
            catch (Exception ex)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                _metrics.RecordJobFailure(evt.Region, ex.GetType().Name);
                _logger.LogError(ex, "Failed to process order {OrderId}", evt.OrderId);
            }
            finally
            {
                _metrics.DecrementInFlight();
            }
        }
    }

    private async Task ProcessOrderAsync(
        OrderCreatedEvent evt,
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.FindAsync([evt.OrderId], ct)
            ?? throw new InvalidOperationException($"Order {evt.OrderId} not found");

        order.Status = OrderStatus.Processing;
        await db.SaveChangesAsync(ct);

        // Simulate processing delay
        await Task.Delay(Random.Shared.Next(100, 500), ct);

        order.Status = OrderStatus.Completed;
        order.CompletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
```

---

## 6. Observability & Telemetry

### 6.1 OpenTelemetry Signal Overview

```mermaid
graph LR
    subgraph Services
        API["ApiService"]
        Worker["WorkerService"]
    end

    subgraph OTEL["OpenTelemetry SDK"]
        Traces["Traces\n(ActivitySource)"]
        Metrics["Metrics\n(IMeterFactory)"]
        Logs["Logs\n(ILogger → OTEL)"]
    end

    subgraph Alloy["Grafana Alloy"]
        OTLP_In["otelcol.receiver.otlp"]
        Proc["otelcol.processor.batch\notelcol.processor.attributes"]
        Log_Out["otelcol.exporter.loki"]
        Trace_Out["otelcol.exporter.otlp (Tempo)"]
        Metric_Out["otelcol.exporter.prometheus (Mimir)"]
    end

    API --> OTEL
    Worker --> OTEL
    Traces --> Alloy
    Metrics --> Alloy
    Logs --> Alloy

    OTLP_In --> Proc
    Proc --> Log_Out
    Proc --> Trace_Out
    Proc --> Metric_Out
```

### 6.2 Telemetry Attributes

All telemetry signals MUST include the following resource attributes:

| Attribute | Description | Example |
|-----------|-------------|---------|
| `service.name` | Name of the emitting service | `apiservice` |
| `service.version` | Build version | `1.2.0` |
| `service.namespace` | Solution namespace | `orderforge` |
| `deployment.environment` | Target environment | `production` |
| `host.name` | Container/host hostname | `pod-xyz-123` |

### 6.3 Span Conventions

Custom spans MUST follow OpenTelemetry semantic conventions:

```csharp
// Correct span naming: "<verb> <noun>" in PascalCase
using var activity = _activitySource.StartActivity("ProcessOrder", ActivityKind.Consumer);

// Required span attributes
activity?.SetTag("order.id", orderId);
activity?.SetTag("order.region", region);
activity?.SetTag("db.system", "postgresql");

// Error recording
activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
activity?.RecordException(exception);
```

---

## 7. Grafana Alloy Configuration

### 7.1 Full Alloy Pipeline Config

```hcl
// config/alloy/config.alloy
// ─────────────────────────────────────────────────────────────────────────────
// Grafana Alloy configuration for OrderForge
// Receives OTLP signals → routes Logs→Loki, Traces→Tempo, Metrics→Mimir
// ─────────────────────────────────────────────────────────────────────────────

// ── OTLP Receiver ─────────────────────────────────────────────────────────────
otelcol.receiver.otlp "default" {
  grpc {
    endpoint = "0.0.0.0:4317"
  }
  http {
    endpoint = "0.0.0.0:4318"
  }

  output {
    metrics = [otelcol.processor.batch.default.input]
    logs    = [otelcol.processor.batch.default.input]
    traces  = [otelcol.processor.batch.default.input]
  }
}

// ── Batch Processor ───────────────────────────────────────────────────────────
otelcol.processor.batch "default" {
  timeout          = "5s"
  send_batch_size  = 1000

  output {
    metrics = [otelcol.processor.attributes.add_env.input]
    logs    = [otelcol.processor.attributes.add_env.input]
    traces  = [otelcol.processor.attributes.add_env.input]
  }
}

// ── Attributes Processor: enrich with environment label ───────────────────────
otelcol.processor.attributes "add_env" {
  action {
    key    = "deployment.environment"
    value  = env("DEPLOYMENT_ENV")
    action = "upsert"
  }

  output {
    metrics = [otelcol.exporter.prometheus.mimir.input]
    logs    = [otelcol.exporter.loki.default.input]
    traces  = [otelcol.exporter.otlp.tempo.input]
  }
}

// ── Metrics Exporter → Mimir (remote_write) ───────────────────────────────────
otelcol.exporter.prometheus "mimir" {
  forward_to = [prometheus.remote_write.mimir.receiver]
}

prometheus.remote_write "mimir" {
  endpoint {
    url = "http://mimir:9009/api/v1/push"

    headers = {
      "X-Scope-OrgID" = "orderforge",
    }
  }

  queue_config {
    capacity             = 10000
    max_shards           = 50
    max_samples_per_send = 2000
  }

  wal {
    truncate_frequency = "2h"
    max_keepalive_time = "8h"
  }
}

// ── Logs Exporter → Loki ──────────────────────────────────────────────────────
otelcol.exporter.loki "default" {
  forward_to = [loki.write.default.receiver]
}

loki.write "default" {
  endpoint {
    url = "http://loki:3100/loki/api/v1/push"
  }

  external_labels = {
    cluster = "local",
  }
}

// ── Traces Exporter → Tempo ───────────────────────────────────────────────────
otelcol.exporter.otlp "tempo" {
  client {
    endpoint = "http://tempo:4317"

    tls {
      insecure = true
    }
  }
}

// ── Alloy Self-monitoring ──────────────────────────────────────────────────────
prometheus.exporter.self "alloy_metrics" {}

prometheus.scrape "alloy_self" {
  targets    = prometheus.exporter.self.alloy_metrics.targets
  forward_to = [prometheus.remote_write.mimir.receiver]

  scrape_interval = "15s"
}
```

### 7.2 Alloy Component Graph

```mermaid
flowchart TD
    A["otelcol.receiver.otlp\n(gRPC :4317 / HTTP :4318)"]
    B["otelcol.processor.batch\n(5s / 1000 items)"]
    C["otelcol.processor.attributes\n(add deployment.environment)"]
    D["otelcol.exporter.prometheus\n→ prometheus.remote_write → Mimir"]
    E["otelcol.exporter.loki\n→ loki.write → Loki"]
    F["otelcol.exporter.otlp\n→ Tempo gRPC"]
    G["prometheus.exporter.self\n→ Alloy self-metrics → Mimir"]

    A -->|all signals| B
    B -->|all signals| C
    C -->|metrics| D
    C -->|logs| E
    C -->|traces| F
    G -->|self metrics| D
```

---

## 8. Business Metrics

### 8.1 Metric Catalog

#### 8.1.1 ApiService Metrics

| Metric Name | Type | Unit | Labels | Description |
|-------------|------|------|--------|-------------|
| `orders_created_total` | Counter | `{orders}` | `region`, `customer.tier` | Total orders successfully created |
| `orders_failed_total` | Counter | `{orders}` | `region`, `failure.reason` | Total orders that failed |
| `orders_processing_duration_ms` | Histogram | `ms` | `region` | End-to-end order processing duration |
| `orders_in_flight` | UpDownCounter | `{orders}` | — | Orders currently being processed |
| `http_server_request_duration_seconds` | Histogram | `s` | `http.method`, `http.route`, `http.status_code` | ASP.NET Core HTTP duration (auto-instrumented) |

#### 8.1.2 WorkerService Metrics

| Metric Name | Type | Unit | Labels | Description |
|-------------|------|------|--------|-------------|
| `worker_jobs_success_total` | Counter | `{jobs}` | `region` | Successfully processed jobs |
| `worker_jobs_failed_total` | Counter | `{jobs}` | `region`, `exception.type` | Failed jobs |
| `worker_job_duration_ms` | Histogram | `ms` | `region` | Job execution duration |
| `worker_jobs_in_flight` | UpDownCounter | `{jobs}` | — | Jobs currently executing |

### 8.2 WorkerMetrics Implementation

```csharp
// WorkerMetrics.cs
public sealed class WorkerMetrics
{
    private readonly Counter<long> _jobsSuccess;
    private readonly Counter<long> _jobsFailed;
    private readonly Histogram<double> _jobDuration;
    private readonly UpDownCounter<long> _jobsInFlight;

    public WorkerMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create("OrderForge.WorkerService");

        _jobsSuccess = meter.CreateCounter<long>(
            "worker.jobs.success",
            unit: "{jobs}",
            description: "Number of successfully processed background jobs");

        _jobsFailed = meter.CreateCounter<long>(
            "worker.jobs.failed",
            unit: "{jobs}",
            description: "Number of failed background jobs");

        _jobDuration = meter.CreateHistogram<double>(
            "worker.job.duration",
            unit: "ms",
            description: "Duration of background job execution");

        _jobsInFlight = meter.CreateUpDownCounter<long>(
            "worker.jobs.in_flight",
            unit: "{jobs}",
            description: "Number of jobs currently being processed");
    }

    public void RecordJobSuccess(string region, double elapsedMs)
    {
        _jobsSuccess.Add(1, new("region", region));
        _jobDuration.Record(elapsedMs, new("region", region));
    }

    public void RecordJobFailure(string region, string exceptionType)
    {
        _jobsFailed.Add(1,
            new("region", region),
            new("exception.type", exceptionType));
    }

    public void IncrementInFlight() => _jobsInFlight.Add(1);
    public void DecrementInFlight() => _jobsInFlight.Add(-1);
}
```

---

## 9. Distributed Tracing

### 9.1 Trace Context Propagation

The application uses **W3C TraceContext** propagation (default in OpenTelemetry .NET):

```
traceparent: 00-{trace-id}-{span-id}-{flags}
tracestate: (optional vendor-specific data)
```

HTTP clients automatically propagate context via `AddHttpClientInstrumentation()`. Internal channels (e.g., `Channel<T>`) require manual context injection.

### 9.2 Manual Context Injection for Channel Messages

```csharp
// Inject trace context into the OrderCreatedEvent before enqueuing
public record OrderCreatedEvent(
    Guid OrderId,
    string Region,
    string CustomerTier,
    ActivityContext TraceContext);   // <-- carry parent context

// Producer side (ApiService):
var currentActivity = Activity.Current;
var evt = new OrderCreatedEvent(
    order.Id,
    order.Region,
    order.CustomerTier,
    currentActivity?.Context ?? default);

await _channel.Writer.WriteAsync(evt, ct);

// Consumer side (WorkerService):
using var activity = _activitySource.StartActivity(
    "ProcessOrder",
    ActivityKind.Consumer,
    evt.TraceContext);   // <-- restore parent context
```

### 9.3 Expected Trace Shape

```
[POST /orders] ApiService ───────────────────────────────────── 450ms
  ├── [db] INSERT orders ────────────────────────────────────── 30ms
  ├── [cache] SET cache:orders ─────────────────────────────── 5ms
  └── [produce] Enqueue OrderCreatedEvent ────────────────────  1ms

[ProcessOrder] WorkerService ────────────────────────────────── 380ms
  ├── [db] SELECT orders WHERE id = ? ────────────────────────  12ms
  ├── [db] UPDATE orders SET status = 'Processing' ──────────── 8ms
  ├── [internal] Business Logic ──────────────────────────────  340ms
  └── [db] UPDATE orders SET status = 'Completed' ─────────────  8ms
```

### 9.4 TraceQL Example Queries (Tempo)

```
// Find all traces for a specific order
{ span.order.id = "f47ac10b-58cc-4372-a567-0e02b2c3d479" }

// Find slow order processing spans (> 300ms)
{ name = "ProcessOrder" && duration > 300ms }

// Find all failed spans in the worker service
{ resource.service.name = "workerservice" && status = error }

// Find traces with DB errors
{ span.db.system = "postgresql" && status = error }

// Find traces crossing the ApiService → WorkerService boundary
{ resource.service.name = "apiservice" } >> { resource.service.name = "workerservice" }
```

---

## 10. Grafana Dashboards & Queries

### 10.1 Dashboard: Business KPIs

#### 10.1.1 Orders Created Rate (PromQL)

```promql
# Order creation rate per minute, by region
sum by (region) (
  rate(orders_created_total{service_name="apiservice"}[5m])
) * 60
```

#### 10.1.2 Order Failure Rate (PromQL)

```promql
# Percentage of orders that failed in the last 5 minutes
(
  sum(rate(orders_failed_total{service_name="apiservice"}[5m]))
  /
  (
    sum(rate(orders_created_total{service_name="apiservice"}[5m]))
    +
    sum(rate(orders_failed_total{service_name="apiservice"}[5m]))
  )
) * 100
```

#### 10.1.3 Orders In-Flight (PromQL)

```promql
# Current number of orders being processed
orders_in_flight{service_name="apiservice"}
```

#### 10.1.4 P99 Order Processing Duration (PromQL)

```promql
# 99th percentile of end-to-end order processing duration
histogram_quantile(0.99,
  sum by (le, region) (
    rate(orders_processing_duration_ms_bucket{service_name="apiservice"}[5m])
  )
)
```

#### 10.1.5 Worker Job Throughput (PromQL)

```promql
# Worker job success rate per minute
sum by (region) (
  rate(worker_jobs_success_total{service_name="workerservice"}[5m])
) * 60
```

#### 10.1.6 Worker Job Failure Rate (PromQL)

```promql
# Worker job failure rate as a percentage
(
  sum(rate(worker_jobs_failed_total{service_name="workerservice"}[5m]))
  /
  (
    sum(rate(worker_jobs_success_total{service_name="workerservice"}[5m]))
    +
    sum(rate(worker_jobs_failed_total{service_name="workerservice"}[5m]))
  )
) * 100
```

### 10.2 Dashboard: HTTP Performance

#### 10.2.1 Request Rate (PromQL)

```promql
# HTTP request rate by route and status code
sum by (http_route, http_status_code) (
  rate(http_server_request_duration_seconds_count{
    service_name="apiservice"
  }[5m])
)
```

#### 10.2.2 Latency Percentiles (PromQL)

```promql
# P50 / P95 / P99 HTTP latency
histogram_quantile(0.50,
  sum by (le, http_route) (
    rate(http_server_request_duration_seconds_bucket{
      service_name="apiservice"
    }[5m])
  )
)

histogram_quantile(0.95,
  sum by (le, http_route) (
    rate(http_server_request_duration_seconds_bucket{
      service_name="apiservice"
    }[5m])
  )
)

histogram_quantile(0.99,
  sum by (le, http_route) (
    rate(http_server_request_duration_seconds_bucket{
      service_name="apiservice"
    }[5m])
  )
)
```

#### 10.2.3 Error Rate by Endpoint (PromQL)

```promql
# 5xx error rate per route
sum by (http_route) (
  rate(http_server_request_duration_seconds_count{
    service_name="apiservice",
    http_status_code=~"5.."
  }[5m])
)
/
sum by (http_route) (
  rate(http_server_request_duration_seconds_count{
    service_name="apiservice"
  }[5m])
)
```

### 10.3 Dashboard: Runtime Health

#### 10.3.1 .NET GC Pause Duration (PromQL)

```promql
# Total GC pause time per second
sum by (service_name) (
  rate(process_runtime_dotnet_gc_pause_ratio_total[5m])
)
```

#### 10.3.2 Thread Pool Queue Length (PromQL)

```promql
# Thread pool work item queue depth
process_runtime_dotnet_threadpool_queue_length{
  service_name=~"apiservice|workerservice"
}
```

#### 10.3.3 Memory Usage (PromQL)

```promql
# Working set memory in MB
process_working_set_bytes{
  service_name=~"apiservice|workerservice"
} / 1024 / 1024
```

### 10.4 Log Queries (LogQL)

#### 10.4.1 All Error Logs

```logql
{service_name=~"apiservice|workerservice"} |= `level=error` | json
```

#### 10.4.2 Errors for a Specific Order

```logql
{service_name=~"apiservice|workerservice"}
  |= `level=error`
  | json
  | OrderId = "f47ac10b-58cc-4372-a567-0e02b2c3d479"
```

#### 10.4.3 Slow Request Log Lines

```logql
{service_name="apiservice"}
  | json
  | ElapsedMs > 300
  | line_format "{{.Timestamp}} {{.RequestPath}} {{.ElapsedMs}}ms"
```

#### 10.4.4 Log Rate by Level (for Graph Panel)

```logql
sum by (level) (
  rate(
    {service_name=~"apiservice|workerservice"}[5m]
  )
)
```

### 10.5 Alerting Rules

#### 10.5.1 High Error Rate Alert

```yaml
# grafana/alerts/high-error-rate.yaml
apiVersion: 1
groups:
  - name: orderforge-alerts
    folder: OrderForge
    interval: 1m
    rules:
      - uid: order-failure-rate-high
        title: Order Failure Rate High
        condition: C
        data:
          - refId: A
            queryType: ''
            relativeTimeRange:
              from: 600
              to: 0
            datasourceUid: mimir
            model:
              expr: |
                (
                  sum(rate(orders_failed_total[5m]))
                  /
                  (sum(rate(orders_created_total[5m]))
                   + sum(rate(orders_failed_total[5m])))
                ) * 100
              intervalMs: 1000
              maxDataPoints: 43200
              refId: A
          - refId: C
            queryType: ''
            relativeTimeRange:
              from: 0
              to: 0
            datasourceUid: __expr__
            model:
              conditions:
                - evaluator:
                    params: [5]
                    type: gt
                  operator:
                    type: and
                  query:
                    params: [A]
                  reducer:
                    type: last
              refId: C
              type: classic_conditions
        noDataState: NoData
        execErrState: Alerting
        for: 2m
        annotations:
          summary: Order failure rate exceeds 5%
          description: >
            The order failure rate has been above 5% for the last 2 minutes.
            Current value: {{ $values.A.Value | printf "%.2f" }}%
        labels:
          severity: critical
          team: platform
```

---

## 11. Data Requirements

### 11.1 Entity Model

```mermaid
erDiagram
    ORDER {
        uuid id PK
        string customer_id FK
        string region
        string status
        string customer_tier
        decimal total_amount
        timestamp created_at
        timestamp updated_at
        timestamp completed_at
        boolean is_deleted
    }

    ORDER_ITEM {
        uuid id PK
        uuid order_id FK
        string product_id
        int quantity
        decimal unit_price
    }

    CUSTOMER {
        uuid id PK
        string email
        string tier
        string region
        timestamp created_at
    }

    ORDER ||--o{ ORDER_ITEM : contains
    CUSTOMER ||--o{ ORDER : places
```

### 11.2 EF Core DbContext

```csharp
// Data/AppDbContext.cs
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Customer> Customers => Set<Customer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Status).HasConversion<string>();
            e.Property(o => o.TotalAmount).HasPrecision(18, 2);
            e.HasQueryFilter(o => !o.IsDeleted);     // soft-delete filter
            e.HasMany(o => o.Items)
             .WithOne(i => i.Order)
             .HasForeignKey(i => i.OrderId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.HasKey(c => c.Id);
            e.HasIndex(c => c.Email).IsUnique();
        });
    }
}
```

### 11.3 Data Retention Policy

| Data Type | Retention Period | Storage |
|-----------|-----------------|---------|
| PostgreSQL orders | 7 years | PostgreSQL with partitioning |
| Redis cache | 60 seconds (TTL) | Redis |
| Loki logs | 30 days | Loki object storage |
| Tempo traces | 14 days | Tempo object storage |
| Mimir metrics | 90 days | Mimir block storage |

---

## 12. Non-Functional Requirements

### 12.1 Performance

| Requirement | Target |
|-------------|--------|
| API P99 latency | < 500 ms |
| API P95 latency | < 200 ms |
| Throughput | ≥ 500 req/s (single instance) |
| Worker job processing | ≤ 1 s per job (P95) |
| Database query time | < 50 ms (P95) |
| Cache hit ratio | ≥ 80% |

### 12.2 Availability & Reliability

| Requirement | Target |
|-------------|--------|
| API uptime SLO | 99.9% monthly |
| Worker uptime SLO | 99.5% monthly |
| Error budget (monthly) | 43.8 minutes downtime |
| Order loss tolerance | Zero (at-least-once processing) |

### 12.3 Scalability

- The ApiService MUST scale horizontally without state affinity
- The WorkerService MUST support concurrent job processing via partitioned channels
- All metrics and traces MUST remain consistent across multiple replicas
- Mimir and Loki MUST be configured for multi-tenant operation

### 12.4 Observability SLOs

| Signal | SLO |
|--------|-----|
| Trace coverage | 100% of requests sampled |
| Log delivery latency | < 10 s from emission to Loki |
| Metric scrape interval | 15 s |
| Alloy pipeline lag | < 5 s |
| Dashboard data freshness | < 30 s |

---

## 13. Security Requirements

### 13.1 Transport Security

- All inter-service communication in production MUST use TLS 1.2+
- Alloy → Loki/Tempo/Mimir connections MUST use TLS in production
- Developer local environment may use insecure (`tls.insecure = true`) only

### 13.2 Secrets Management

- Database credentials MUST be injected via environment variables or secret stores (e.g., Azure Key Vault, ACA Secrets)
- Secrets MUST NOT appear in:
  - Log messages
  - Span attributes or events
  - Metric label values
  - Grafana dashboard queries

### 13.3 Telemetry Data Classification

| Data Type | Classification | Notes |
|-----------|---------------|-------|
| Order ID | Internal | Safe to include in traces and logs |
| Customer ID | Confidential | Use hashed/opaque ID in telemetry |
| Email address | PII | MUST NOT appear in any telemetry |
| Payment data | Sensitive | MUST NOT appear in any telemetry |
| Stack traces | Internal | Safe in logs; scrub before external sharing |

### 13.4 Grafana Access Control

- Grafana dashboards MUST be protected by authentication (OAuth2 / LDAP)
- Loki, Tempo, and Mimir APIs MUST NOT be publicly exposed
- Alloy UI (`:12345`) MUST be restricted to internal network

---

## 14. Deployment & Infrastructure

### 14.1 Local Development with the Aspire CLI

The entire stack — application services and the full LGTM observability backend — is orchestrated by the Aspire AppHost. There is no separate `docker-compose.observability.yml`; a single `aspire run` starts everything.

#### Install the Aspire CLI (one-time setup)

```bash
# Windows
irm https://aspire.dev/install.ps1 | iex

# macOS / Linux
curl -sSL https://aspire.dev/install.sh | bash
```

Requires .NET SDK 10.0.100 or later.

#### Verify your environment

```bash
aspire doctor
```

#### Run the full stack

```bash
# Interactive mode (attached to terminal)
aspire run

# Background / detached mode
aspire start
```

`aspire run` will:
1. Build and start PostgreSQL, Redis, Loki, Tempo, Mimir, Grafana, Alloy
2. Start ApiService and WorkerService (waiting for Alloy to be ready first)
3. Launch the Aspire Dashboard and print its URL

#### Useful day-to-day commands

```bash
aspire ps                 # list running AppHosts and dashboard URLs
aspire logs               # stream logs from all resources
aspire otel traces        # view distributed traces in the terminal
aspire otel logs          # view structured logs in the terminal
aspire stop               # stop everything
aspire wait --resource apiservice --status healthy   # block until API is up (CI use)
```

#### Local endpoints

| Service | URL |
|---------|-----|
| Aspire Dashboard | printed by `aspire run` (e.g. `https://localhost:17244`) |
| ApiService | `http://localhost:8080` |
| Grafana | `http://localhost:3000` |
| Alloy UI | `http://localhost:12345` |
| Loki | `http://localhost:3100` |
| Tempo | `http://localhost:3200` |
| Mimir | `http://localhost:9009` |

### 14.2 Grafana Data Source Provisioning

```yaml
# config/grafana/provisioning/datasources/datasources.yaml
apiVersion: 1
datasources:

  - name: Loki
    type: loki
    uid: loki
    url: http://loki:3100
    access: proxy
    jsonData:
      derivedFields:
        - name: TraceID
          matcherRegex: '"TraceId":"(\w+)"'
          url: "$${__value.raw}"
          datasourceUid: tempo

  - name: Tempo
    type: tempo
    uid: tempo
    url: http://tempo:3200
    access: proxy
    jsonData:
      tracesToLogsV2:
        datasourceUid: loki
        filterByTraceID: true
        filterBySpanID: false
      tracesToMetrics:
        datasourceUid: mimir
      serviceMap:
        datasourceUid: mimir
      nodeGraph:
        enabled: true
      lokiSearch:
        datasourceUid: loki

  - name: Mimir
    type: prometheus
    uid: mimir
    url: http://mimir:9009/prometheus
    access: proxy
    jsonData:
      httpHeaderName1: "X-Scope-OrgID"
    secureJsonData:
      httpHeaderValue1: "orderforge"
```

### 14.3 Azure Container Apps Deployment (Production)

OrderForge is deployed to **Azure Container Apps (ACA)** using Bicep templates. ACA provides serverless container hosting with built-in autoscaling, managed ingress, and native Azure Monitor integration.

#### Infrastructure Overview

| Resource | Purpose |
|----------|---------|
| ACA Environment | Shared network boundary for all containers |
| Container App: `orderforge-api` | ApiService — external ingress enabled |
| Container App: `orderforge-worker` | WorkerService — internal only, no ingress |
| Azure Container Registry (ACR) | Container image store |
| Azure Key Vault | Secrets (DB connection string, Redis) |
| Azure Managed Identity | Passwordless access to ACR + Key Vault |
| Azure Log Analytics Workspace | ACA platform logs |

#### 14.3.1 ACA Environment & ApiService — Bicep

```bicep
// infra/orderforge.bicep

param location string = resourceGroup().location
param environmentName string = 'orderforge-prod'
param acrName string = 'orderforgeacr'
param keyVaultName string = 'orderforge-kv'

// ── Managed Identity ─────────────────────────────────────────────────────────
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'orderforge-identity'
  location: location
}

// ── Log Analytics Workspace ──────────────────────────────────────────────────
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2022-10-01' = {
  name: 'orderforge-logs'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

// ── ACA Environment ──────────────────────────────────────────────────────────
resource acaEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: environmentName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

// ── ApiService Container App ─────────────────────────────────────────────────
resource apiApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'orderforge-api'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  properties: {
    managedEnvironmentId: acaEnv.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
        transport: 'http2'
      }
      registries: [{
        server: '${acrName}.azurecr.io'
        identity: identity.id
      }]
      secrets: [
        {
          name: 'postgres-connection-string'
          keyVaultUrl: 'https://${keyVaultName}.vault.azure.net/secrets/postgres-connection-string'
          identity: identity.id
        }
        {
          name: 'redis-connection-string'
          keyVaultUrl: 'https://${keyVaultName}.vault.azure.net/secrets/redis-connection-string'
          identity: identity.id
        }
      ]
    }
    template: {
      containers: [{
        name: 'apiservice'
        image: '${acrName}.azurecr.io/orderforge/apiservice:latest'
        resources: { cpu: json('0.5'), memory: '1Gi' }
        env: [
          { name: 'OTEL_EXPORTER_OTLP_ENDPOINT',  value: 'http://orderforge-alloy:4317' }
          { name: 'OTEL_SERVICE_NAME',             value: 'apiservice' }
          { name: 'OTEL_RESOURCE_ATTRIBUTES',      value: 'service.namespace=orderforge,deployment.environment=production' }
          { name: 'OTEL_TRACES_SAMPLER',           value: 'parentbased_always_on' }
          { name: 'DEPLOYMENT_ENV',                value: 'production' }
          { name: 'ConnectionStrings__aspiredb',    secretRef: 'postgres-connection-string' }
          { name: 'ConnectionStrings__redis',       secretRef: 'redis-connection-string' }
        ]
        probes: [
          { type: 'Readiness', httpGet: { path: '/health/ready', port: 8080 }, initialDelaySeconds: 10, periodSeconds: 5 }
          { type: 'Liveness',  httpGet: { path: '/health/live',  port: 8080 }, initialDelaySeconds: 30, periodSeconds: 10 }
        ]
      }]
      scale: {
        minReplicas: 2
        maxReplicas: 10
        rules: [{ name: 'http-scaling', http: { metadata: { concurrentRequests: '50' } } }]
      }
    }
  }
}
```

#### 14.3.2 WorkerService Container App — Bicep

```bicep
resource workerApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'orderforge-worker'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  properties: {
    managedEnvironmentId: acaEnv.id
    configuration: {
      ingress: { external: false, targetPort: 8080, transport: 'http' }
      registries: [{ server: '${acrName}.azurecr.io', identity: identity.id }]
      secrets: [{
        name: 'postgres-connection-string'
        keyVaultUrl: 'https://${keyVaultName}.vault.azure.net/secrets/postgres-connection-string'
        identity: identity.id
      }]
    }
    template: {
      containers: [{
        name: 'workerservice'
        image: '${acrName}.azurecr.io/orderforge/workerservice:latest'
        resources: { cpu: json('0.25'), memory: '0.5Gi' }
        env: [
          { name: 'OTEL_EXPORTER_OTLP_ENDPOINT',  value: 'http://orderforge-alloy:4317' }
          { name: 'OTEL_SERVICE_NAME',             value: 'workerservice' }
          { name: 'OTEL_RESOURCE_ATTRIBUTES',      value: 'service.namespace=orderforge,deployment.environment=production' }
          { name: 'DEPLOYMENT_ENV',                value: 'production' }
          { name: 'ConnectionStrings__aspiredb',    secretRef: 'postgres-connection-string' }
        ]
      }]
      scale: {
        minReplicas: 1
        maxReplicas: 5
        rules: [{ name: 'queue-scaling', custom: { type: 'azure-servicebus', metadata: { messageCount: '20' } } }]
      }
    }
  }
}
```

#### 14.3.3 ACA CLI Deployment Commands

```bash
# Login and target subscription
az login
az account set --subscription "<your-subscription-id>"

# Create resource group
az group create --name orderforge-rg --location eastus

# Deploy all infrastructure via Bicep
az deployment group create \
  --resource-group orderforge-rg \
  --template-file infra/orderforge.bicep \
  --parameters environmentName=orderforge-prod

# Build and push images to ACR
az acr build --registry orderforgeacr \
  --image orderforge/apiservice:latest \
  --file src/OrderForge.ApiService/Dockerfile .

az acr build --registry orderforgeacr \
  --image orderforge/workerservice:latest \
  --file src/OrderForge.WorkerService/Dockerfile .

# Update running container apps to latest image
az containerapp update \
  --name orderforge-api \
  --resource-group orderforge-rg \
  --image orderforgeacr.azurecr.io/orderforge/apiservice:latest

az containerapp update \
  --name orderforge-worker \
  --resource-group orderforge-rg \
  --image orderforgeacr.azurecr.io/orderforge/workerservice:latest
```


---

## 15. Appendix

### 15.1 Environment Variables Reference

| Variable | Service | Description | Example |
|----------|---------|-------------|---------|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | All | OTLP export endpoint | `http://alloy:4317` |
| `OTEL_SERVICE_NAME` | All | Service name for telemetry | `apiservice` |
| `OTEL_RESOURCE_ATTRIBUTES` | All | Additional resource attributes | `service.namespace=orderforge` |
| `OTEL_TRACES_SAMPLER` | All | Sampling strategy | `parentbased_always_on` |
| `DEPLOYMENT_ENV` | Alloy | Environment label injected into all signals | `production` |
| `ConnectionStrings__aspiredb` | ApiService, Worker | PostgreSQL connection string | `Host=postgres;...` |
| `ConnectionStrings__redis` | ApiService | Redis connection string | `redis:6379` |

### 15.2 Local Development Quick Start

```bash
# 1. Clone the repository
git clone https://github.com/your-org/orderforge.git
cd orderforge

# 2. Install the Aspire CLI (one-time)
#    Windows:
irm https://aspire.dev/install.ps1 | iex
#    macOS / Linux:
#    curl -sSL https://aspire.dev/install.sh | bash

# 3. Run the entire stack — services + full LGTM observability
aspire run

# 4. Open the Aspire Dashboard (URL printed in terminal output)

# 5. Open Grafana
open http://localhost:3000

# 6. Send a test order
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

### 15.3 Aspire Dashboard vs Grafana

| Feature | Aspire Dashboard | Grafana |
|---------|-----------------|---------|
| Scope | Local dev only | Any environment |
| Traces | ✅ Built-in | ✅ via Tempo |
| Logs | ✅ Built-in | ✅ via Loki |
| Metrics | ✅ Basic | ✅ Full PromQL |
| Alerts | ❌ | ✅ |
| Long-term retention | ❌ In-memory | ✅ Configurable |
| Custom dashboards | ❌ | ✅ |

### 15.4 Revision History

| Version | Date | Author | Changes |
|---------|------|--------|---------|
| 1.0.0 | 2026-06-03 | Alex | Initial SRS document |
| 1.0.1 | 2026-06-03 | Alex | Updated tech stack: .NET 10, C# 14, Aspire 13+ |
| 1.0.2 | 2026-06-03 | Alex | Renamed project to OrderForge throughout |
| 1.0.3 | 2026-06-04 | Alex | Replaced Kubernetes with Azure Container Apps |
| 1.0.1 | 2026-06-03 | Alex | Updated tech stack: .NET 10, C# 14, Aspire 13+ |

---

*End of SRS — OrderForge v1.0.3*
