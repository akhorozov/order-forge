namespace OrderForge.ApiService.Models.Requests;

public record CreateOrderRequest(
    Guid CustomerId,
    string Region,
    string CustomerTier,
    IReadOnlyList<OrderItemRequest> Items);

public record OrderItemRequest(
    string ProductId,
    int Quantity,
    decimal UnitPrice);
