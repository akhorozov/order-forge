using System.Threading.Channels;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OrderForge.ApiService.Data;
using OrderForge.ApiService.Endpoints;
using OrderForge.ApiService.Events;
using OrderForge.ApiService.Metrics;
using OrderForge.ApiService.Validators;
using OrderForge.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

// ── Aspire service defaults (OTEL, health checks, service discovery) ──────────
builder.AddServiceDefaults();

// ── Persistence ───────────────────────────────────────────────────────────────
builder.AddNpgsqlDbContext<AppDbContext>("aspiredb");

// ── Cache ─────────────────────────────────────────────────────────────────────
builder.AddRedisClient("redis");

// ── Messaging channel (in-process; WorkerService shares same channel) ─────────
builder.Services.AddSingleton(Channel.CreateUnbounded<OrderCreatedEvent>());

// ── Business metrics ──────────────────────────────────────────────────────────
builder.Services.AddSingleton<OrderMetrics>();

// ── Validation ────────────────────────────────────────────────────────────────
builder.Services.AddValidatorsFromAssemblyContaining<CreateOrderRequestValidator>();

// ── API ───────────────────────────────────────────────────────────────────────
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

var app = builder.Build();

// ── Middleware ────────────────────────────────────────────────────────────────
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Apply pending EF Core migrations at startup (idempotent — safe in production)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

// ── Endpoints ─────────────────────────────────────────────────────────────────
app.MapDefaultEndpoints(); // /health/live, /health/ready
app.MapOrderEndpoints();   // /orders

app.Run();
