namespace FStore.EventBus.Events;

public record StockReservedEvent
{
  public Guid OrderId { get; init; }
}
