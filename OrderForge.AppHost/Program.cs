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
