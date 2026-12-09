namespace FStore.EventBus.Events;

public record OrderCancelledEvent
{
  public Guid OrderId { get; init; }
  public Guid UserId { get; init; }
  public string Reason { get; init; } = string.Empty;
  public List<OrderCancelledItem> Items { get; init; } = new();
}

public record OrderCancelledItem
{
  public Guid ProductId { get; init; }
  public string ProductName { get; init; } = string.Empty;
  public decimal UnitPrice { get; init; }
  public int Quantity { get; init; }
}
