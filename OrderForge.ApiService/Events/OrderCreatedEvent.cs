using System.Diagnostics;

namespace OrderForge.ApiService.Events;

/// <summary>
/// Carries an order ID and the W3C trace context from the creating request
/// so WorkerService can restore the distributed trace across the channel boundary.
/// </summary>
public record OrderCreatedEvent(
    Guid OrderId,
    string Region,
    string CustomerTier,
    ActivityContext TraceContext);
