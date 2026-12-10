using FStore.Order.Domain.Common;
using FStore.Order.Domain.Enums;
using FStore.Order.Domain.Exceptions;

namespace FStore.Order.Domain.Entities;

public class OrderEntity : BaseEntity
{
  public Guid UserId { get; set; }

  /// <summary>Id of the basket checkout that produced this order. Null for orders created directly. Unique.</summary>
  public Guid? CheckoutId { get; set; }
  public OrderStatus Status { get; private set; } = OrderStatus.Pending;
  public string? CancellationReason { get; private set; }

  public string ShippingAddress { get; set; } = string.Empty;
  public string? Notes { get; set; }

  private readonly List<OrderItem> _items = new();
  public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();

  public decimal TotalAmount => _items.Sum(i => i.LineTotal);

  public void AddItem(Guid productId, string productName, decimal unitPrice, int quantity)
  {
    if (quantity <= 0)
    {
      throw new ArgumentException("Quantity must be positive", nameof(quantity));
    }

    if (unitPrice < 0)
    {
      throw new ArgumentException("Unit price cannot be negative", nameof(unitPrice));
    }

    _items.Add(new OrderItem
    {
      ProductId = productId,
      ProductName = productName,
      UnitPrice = unitPrice,
      Quantity = quantity,
      OrderId = Id
    });
  }

  public void MarkAsStockReserved()
  {
    if (Status != OrderStatus.Pending)
    {
      throw new InvalidOrderTransitionException(
        $"Cannot reserve stock for an order in status {Status}."
      );
    }

    Status = OrderStatus.StockReserved;
    UpdatedAt = DateTime.UtcNow;
  }

  public void MarkAsPaid()
  {
    if (Status != OrderStatus.StockReserved)
    {
      throw new InvalidOrderTransitionException(
        $"Cannot mark an order in status {Status} as paid."
      );
    }

    Status = OrderStatus.Paid;
    UpdatedAt = DateTime.UtcNow;
  }

  public void MarkAsCancelled(string reason)
  {
    if (Status == OrderStatus.Cancelled)
    {
      throw new InvalidOrderTransitionException("Order is already cancelled.");
    }

    if (Status == OrderStatus.Shipped || Status == OrderStatus.Delivered)
    {
      throw new InvalidOrderTransitionException(
        $"Cannot cancel an order that has been {Status}");
    }

    Status = OrderStatus.Cancelled;
    CancellationReason = reason;
    UpdatedAt = DateTime.UtcNow;
  }

  public void MarkAsShipped()
  {
    if (Status != OrderStatus.Paid && Status != OrderStatus.Confirmed)
    {
      throw new InvalidOrderTransitionException(
        $"Cannot ship an order in status {Status}"
      );
    }

    Status = OrderStatus.Shipped;
    UpdatedAt = DateTime.UtcNow;
  }

  public void MarkAsDelivered()
  {
    if (Status != OrderStatus.Shipped)
    {
      throw new InvalidOrderTransitionException(
        $"Cannot deliver an order in status {Status}"
      );
    }

    Status = OrderStatus.Delivered;
    UpdatedAt = DateTime.UtcNow;
  }
}