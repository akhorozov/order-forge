namespace OrderForge.ApiService.Models.Requests;

public record UpdateOrderRequest(
    string? Region,
    string? CustomerTier);
