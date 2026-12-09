namespace FStore.Catalog.Domain.Entities;

public enum StockReservationStatus
{
  Reserved = 0,
  Released = 1
}

/// <summary>
/// Records exactly what was reserved for an order, so it can be released correctly
/// and so both stock consumers are idempotent.
/// </summary>
public class StockReservation
{
  public Guid Id { get; private set; } = Guid.NewGuid();
  public Guid OrderId { get; private set; }
  public Guid ProductId { get; private set; }
  public int Quantity { get; private set; }
  public StockReservationStatus Status { get; private set; } = StockReservationStatus.Reserved;
  public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
  public DateTime? ReleasedAt { get; private set; }

  private StockReservation() { }

  public static StockReservation Create(Guid orderId, Guid productId, int quantity)
  {
    if (quantity <= 0)
    {
      throw new ArgumentException("Quantity must be positive", nameof(quantity));
    }

    return new StockReservation { OrderId = orderId, ProductId = productId, Quantity = quantity };
  }

  public void MarkReleased()
  {
    if (Status == StockReservationStatus.Released)
    {
      throw new InvalidOperationException("Reservation is already released.");
    }

    Status = StockReservationStatus.Released;
    ReleasedAt = DateTime.UtcNow;
  }
}
