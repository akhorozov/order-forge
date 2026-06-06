using System.Threading.Channels;
using OrderForge.ApiService.Data;
using OrderForge.ApiService.Events;
using OrderForge.ServiceDefaults;
using OrderForge.WorkerService.Metrics;
using OrderForge.WorkerService.Workers;

var builder = Host.CreateApplicationBuilder(args);

// ── Aspire service defaults (OTEL, health checks, service discovery) ──────────
builder.AddServiceDefaults();

// ── Persistence (AppDbContext shared from ApiService project) ─────────────────
builder.AddNpgsqlDbContext<AppDbContext>("aspiredb");

// ── Messaging channel (same Channel singleton ApiService writes to) ───────────
builder.Services.AddSingleton(Channel.CreateUnbounded<OrderCreatedEvent>());

// ── Business metrics ──────────────────────────────────────────────────────────
builder.Services.AddSingleton<WorkerMetrics>();

// ── Background worker ─────────────────────────────────────────────────────────
builder.Services.AddHostedService<OrderProcessingWorker>();

var host = builder.Build();
host.Run();
