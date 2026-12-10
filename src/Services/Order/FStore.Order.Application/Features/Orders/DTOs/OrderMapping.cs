using FStore.Order.Domain.Entities;

namespace FStore.Order.Application.Features.Orders.DTOs;

public static class OrderMapping
{
  public static OrderDto ToDto(this OrderEntity order) => new(
    order.Id,
    order.UserId,
    order.Status.ToString(),
    order.TotalAmount,
    order.ShippingAddress,
    order.Notes,
    order.CreatedAt,
    order.Items.Select(i => new OrderItemDto(
      i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.LineTotal)).ToList(),
    order.CancellationReason,
    order.UpdatedAt);
}
