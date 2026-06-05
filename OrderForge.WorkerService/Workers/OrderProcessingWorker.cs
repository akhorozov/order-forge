using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using OrderForge.ApiService.Data;
using OrderForge.ApiService.Events;
using OrderForge.ApiService.Models;
using OrderForge.WorkerService.Metrics;

namespace OrderForge.WorkerService.Workers;

public class OrderProcessingWorker : BackgroundService
{
    private readonly ILogger<OrderProcessingWorker> _logger;
    private readonly Channel<OrderCreatedEvent> _channel;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkerMetrics _metrics;

    // ActivitySource name must match AddSource("OrderForge.*") in ServiceDefaults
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
        _logger.LogInformation("OrderProcessingWorker started");

        await foreach (var evt in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            await ProcessEventAsync(evt, stoppingToken);
        }
    }

    private async Task ProcessEventAsync(
        OrderCreatedEvent evt,
        CancellationToken ct)
    {
        // DP-25: Restore W3C parent trace context from the event so this span
        // becomes a child of the original POST /orders request span.
        using var activity = _activitySource.StartActivity(
            "ProcessOrder",
            ActivityKind.Consumer,
            evt.TraceContext);   // <── restores distributed trace

        activity?.SetTag("order.id", evt.OrderId);
        activity?.SetTag("order.region", evt.Region);

        var sw = Stopwatch.StartNew();
        _metrics.IncrementInFlight();

        try
        {
            await ProcessOrderAsync(evt, ct);
            sw.Stop();

            _metrics.RecordJobSuccess(evt.Region, sw.Elapsed.TotalMilliseconds);
            _logger.LogInformation(
                "Order {OrderId} processed successfully in {ElapsedMs}ms",
                evt.OrderId, sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);
            _metrics.RecordJobFailure(evt.Region, ex.GetType().Name);
            _logger.LogError(ex, "Failed to process order {OrderId}", evt.OrderId);
            // Don't rethrow — keep the worker loop alive
        }
        finally
        {
            _metrics.DecrementInFlight();
        }
    }

    private async Task ProcessOrderAsync(OrderCreatedEvent evt, CancellationToken ct)
    {
        // Use a new scope per job — DbContext is scoped, worker is singleton
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var order = await db.Orders
            .FirstOrDefaultAsync(o => o.Id == evt.OrderId, ct)
            ?? throw new InvalidOperationException(
                $"Order {evt.OrderId} not found");

        // Pending → Processing
        order.Status = OrderStatus.Processing;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        // Simulate processing work (100–500ms)
        await Task.Delay(Random.Shared.Next(100, 500), ct);

        // Processing → Completed
        order.Status = OrderStatus.Completed;
        order.CompletedAt = DateTimeOffset.UtcNow;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
