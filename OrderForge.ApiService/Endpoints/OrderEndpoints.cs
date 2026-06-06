using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OrderForge.ApiService.Data;
using OrderForge.ApiService.Events;
using OrderForge.ApiService.Metrics;
using OrderForge.ApiService.Models;
using OrderForge.ApiService.Models.Requests;
using StackExchange.Redis;

namespace OrderForge.ApiService.Endpoints;

public static class OrderEndpoints
{
    private const string CacheKey = "cache:orders";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    private static readonly ActivitySource ActivitySource =
        new("OrderForge.ApiService");

    public static IEndpointRouteBuilder MapOrderEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders")
            .WithTags("Orders")
            .WithOpenApi();

        group.MapGet("/", GetOrdersAsync);
        group.MapPost("/", CreateOrderAsync);
        group.MapGet("/{id:guid}", GetOrderByIdAsync);
        group.MapPut("/{id:guid}", UpdateOrderAsync);
        group.MapDelete("/{id:guid}", DeleteOrderAsync);

        return app;
    }

    // ── GET /orders ───────────────────────────────────────────────────────────

    private static async Task<IResult> GetOrdersAsync(
        IDatabase redis,
        AppDbContext db,
        CancellationToken ct)
    {
        // Redis read-through: try cache first
        var cached = await redis.StringGetAsync(CacheKey);
        if (cached.HasValue)
        {
            var cachedOrders = JsonSerializer.Deserialize<List<Order>>(cached!);
            return Results.Ok(cachedOrders);
        }

        var orders = await db.Orders
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(ct);

        // Populate cache
        await redis.StringSetAsync(
            CacheKey,
            JsonSerializer.Serialize(orders),
            CacheTtl);

        return Results.Ok(orders);
    }

    // ── GET /orders/{id} ──────────────────────────────────────────────────────

    private static async Task<IResult> GetOrderByIdAsync(
        Guid id,
        AppDbContext db,
        CancellationToken ct)
    {
        var order = await db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        return order is null ? Results.NotFound() : Results.Ok(order);
    }

    // ── POST /orders ──────────────────────────────────────────────────────────

    private static async Task<IResult> CreateOrderAsync(
        CreateOrderRequest request,
        IValidator<CreateOrderRequest> validator,
        AppDbContext db,
        IDatabase redis,
        Channel<OrderCreatedEvent> channel,
        OrderMetrics metrics,
        ILogger<OrderEndpoints> logger,
        CancellationToken ct)
    {
        // Validate
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            metrics.RecordOrderFailed(request.Region, "ValidationError");
            return Results.ValidationProblem(validation.ToDictionary());
        }

        metrics.IncrementInFlight();
        var sw = Stopwatch.StartNew();

        using var activity = ActivitySource.StartActivity(
            "CreateOrder", ActivityKind.Server);
        activity?.SetTag("order.region", request.Region);
        // Use hashed customer ID in telemetry — never raw customer ID
        activity?.SetTag("customer.id.hash",
            Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    request.CustomerId.ToByteArray()))[..16]);

        try
        {
            var order = new Order
            {
                CustomerId  = request.CustomerId,
                Region      = request.Region,
                CustomerTier = request.CustomerTier,
                Status      = OrderStatus.Pending,
                Items = request.Items.Select(i => new OrderItem
                {
                    ProductId = i.ProductId,
                    Quantity  = i.Quantity,
                    UnitPrice = i.UnitPrice
                }).ToList()
            };
            order.TotalAmount = order.Items.Sum(i => i.Quantity * i.UnitPrice);

            db.Orders.Add(order);
            await db.SaveChangesAsync(ct);

            activity?.SetTag("order.id", order.Id);

            // Invalidate cache
            await redis.KeyDeleteAsync(CacheKey);

            // Publish event with W3C trace context for WorkerService to restore
            await channel.Writer.WriteAsync(
                new OrderCreatedEvent(
                    order.Id,
                    order.Region,
                    order.CustomerTier,
                    Activity.Current?.Context ?? default),
                ct);

            sw.Stop();
            metrics.RecordOrderCreated(order.Region, order.CustomerTier);
            metrics.RecordProcessingDuration(sw.Elapsed.TotalMilliseconds, order.Region);

            logger.LogInformation(
                "Order {OrderId} created in {ElapsedMs}ms",
                order.Id, sw.Elapsed.TotalMilliseconds);

            return Results.Created($"/orders/{order.Id}", order);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);
            metrics.RecordOrderFailed(request.Region, ex.GetType().Name);
            logger.LogError(ex, "Failed to create order for region {Region}",
                request.Region);
            throw;
        }
        finally
        {
            metrics.DecrementInFlight();
        }
    }

    // ── PUT /orders/{id} ──────────────────────────────────────────────────────

    private static async Task<IResult> UpdateOrderAsync(
        Guid id,
        UpdateOrderRequest request,
        AppDbContext db,
        IDatabase redis,
        CancellationToken ct)
    {
        var order = await db.Orders.FindAsync([id], ct);
        if (order is null) return Results.NotFound();

        if (request.Region is not null)      order.Region      = request.Region;
        if (request.CustomerTier is not null) order.CustomerTier = request.CustomerTier;
        order.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        await redis.KeyDeleteAsync(CacheKey);

        return Results.Ok(order);
    }

    // ── DELETE /orders/{id} (soft-delete) ─────────────────────────────────────

    private static async Task<IResult> DeleteOrderAsync(
        Guid id,
        AppDbContext db,
        IDatabase redis,
        ILogger<OrderEndpoints> logger,
        CancellationToken ct)
    {
        // IgnoreQueryFilters to find even soft-deleted records
        var order = await db.Orders
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order is null) return Results.NotFound();

        order.IsDeleted = true;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await redis.KeyDeleteAsync(CacheKey);

        logger.LogInformation("Order {OrderId} soft-deleted", id);
        return Results.NoContent();
    }
}
