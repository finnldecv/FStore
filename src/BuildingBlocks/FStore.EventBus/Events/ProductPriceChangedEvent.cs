namespace FStore.EventBus.Events;

public record ProductPriceChangedEvent
{
  public Guid ProductId {get; init;}
  public string ProductName {get; init;} = string.Empty;
  public decimal OldPrice {get; init;}
  public decimal NewPrice {get; init;}
  /// <summary>Sale price after the change, null when not on sale. Consumers should use SalePrice ?? NewPrice.</summary>
  public decimal? SalePrice {get; init;}
  public DateTime OccurredAt {get; init;} = DateTime.UtcNow;
}