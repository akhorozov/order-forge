using System.Diagnostics.Metrics;

namespace OrderForge.ApiService.Metrics;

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
            new KeyValuePair<string, object?>("region", region),
            new KeyValuePair<string, object?>("customer.tier", tier));

    public void RecordOrderFailed(string region, string reason) =>
        _ordersFailed.Add(1,
            new KeyValuePair<string, object?>("region", region),
            new KeyValuePair<string, object?>("failure.reason", reason));

    public void RecordProcessingDuration(double ms, string region) =>
        _orderProcessingDuration.Record(ms,
            new KeyValuePair<string, object?>("region", region));

    public void IncrementInFlight() => _ordersInFlight.Add(1);
    public void DecrementInFlight() => _ordersInFlight.Add(-1);
}
