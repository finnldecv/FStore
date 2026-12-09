using FStore.Catalog.Domain.Common;
using FStore.Catalog.Domain.ValueObjects;

namespace FStore.Catalog.Domain.Entities;

public class Product : BaseEntity
{
  public string Name { get; set; } = string.Empty;
  public string Description { get; set; } = string.Empty;
  public Money Price { get; set; } = Money.Usd(0);
  public int StockQuantity { get; set; }
  public string? ImageUrl { get; set; }
  public Guid CategoryId { get; set; }
  public Category? Category { get; set; }
  public byte[] RowVersion { get; set; } = Array.Empty<byte>();

  /// <summary>
  /// Takes <paramref name="quantity"/> units out of stock.
  /// Returns false and changes nothing when there is not enough stock.
  /// </summary>
  public bool ReserveStock(int quantity)
  {
    if (quantity <= 0)
    {
      throw new ArgumentException("Quantity must be positive", nameof(quantity));
    }

    if (StockQuantity < quantity)
    {
      return false;
    }

    StockQuantity -= quantity;
    UpdatedAt = DateTime.UtcNow;
    return true;
  }

  /// <summary>Puts <paramref name="quantity"/> previously reserved units back into stock.</summary>
  public void ReleaseStock(int quantity)
  {
    if (quantity <= 0)
    {
      throw new ArgumentException("Quantity must be positive", nameof(quantity));
    }

    StockQuantity += quantity;
    UpdatedAt = DateTime.UtcNow;
  }
}