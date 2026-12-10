namespace FStore.EventBus.Events;

/// <summary>Published by the Order service, through its outbox, when an admin marks the order as shipped.</summary>
public record OrderShippedEvent
{
  public Guid OrderId { get; init; }
  public Guid UserId { get; init; }
  public DateTime OccurredAt { get; init; }
}
