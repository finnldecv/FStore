namespace FStore.Order.Application.Features.Orders.DTOs;

/// <param name="CancellationReason">Set only for a cancelled order.</param>
/// <param name="UpdatedAt">When the status last changed. Null for an order that never changed or that predates the column.</param>
public record OrderDto(
    Guid Id,
    Guid UserId,
    string Status,
    decimal TotalAmount,
    string ShippingAddress,
    string? Notes,
    DateTime CreatedAt,
    List<OrderItemDto> Items,
    string? CancellationReason = null,
    DateTime? UpdatedAt = null);

public record OrderItemDto(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

/// <summary>One row of the admin order list.</summary>
public record OrderSummaryDto(
    Guid Id,
    Guid UserId,
    string Status,
    decimal TotalAmount,
    int ItemCount,
    DateTime CreatedAt);
