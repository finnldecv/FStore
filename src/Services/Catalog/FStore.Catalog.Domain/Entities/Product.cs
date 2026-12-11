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

  /// <summary>Optional sale price in the same currency as <see cref="Price"/>. Null means not on sale.</summary>
  public decimal? SalePrice { get; private set; }

  /// <summary>Up to <see cref="MaxAdditionalImages"/> extra gallery images. <see cref="ImageUrl"/> stays the primary one.</summary>
  public List<ProductImage> AdditionalImages { get; private set; } = new();

  public const int MaxAdditionalImages = 4;

  /// <summary>What the shopper pays: the sale price when there is one, otherwise the regular price.</summary>
  public decimal EffectivePrice => SalePrice ?? Price.Amount;
  public Guid CategoryId { get; set; }
  public Category? Category { get; set; }
  /// <summary>The creator's user id (the token's <c>sub</c>). Null means unowned, so only an Admin manages it.</summary>
  public Guid? OwnerId { get; private set; }

  public byte[] RowVersion { get; set; } = Array.Empty<byte>();

  /// <summary>Sets, changes or (with null) clears the owner.</summary>
  public void AssignOwner(Guid? ownerId)
  {
    OwnerId = ownerId;
    UpdatedAt = DateTime.UtcNow;
  }

  /// <summary>Sets the regular price. A sale price that is no longer below it is cleared.</summary>
  public void ChangePrice(decimal amount)
  {
    if (amount <= 0)
    {
      throw new ArgumentException("Price must be positive", nameof(amount));
    }

    Price = Money.Usd(amount);
    if (SalePrice is not null && SalePrice >= amount)
    {
      SalePrice = null;
    }
    UpdatedAt = DateTime.UtcNow;
  }

  /// <summary>Sets or (with null) clears the sale price. It must be positive, below the regular price and have at most two decimal places.</summary>
  public void SetSalePrice(decimal? salePrice)
  {
    if (salePrice is { } value && value != decimal.Round(value, 2))
    {
      throw new ArgumentException("Sale price must have no more than two decimal places", nameof(salePrice));
    }

    if (salePrice is not null)
    {
      if (salePrice <= 0)
      {
        throw new ArgumentException("Sale price must be positive", nameof(salePrice));
      }

      if (salePrice >= Price.Amount)
      {
        throw new ArgumentException("Sale price must be below the regular price", nameof(salePrice));
      }
    }

    SalePrice = salePrice;
    UpdatedAt = DateTime.UtcNow;
  }

  /// <summary>Replaces the extra gallery images, keeping the given order.</summary>
  public void SetAdditionalImages(IEnumerable<string> urls)
  {
    var list = urls.ToList();
    if (list.Count > MaxAdditionalImages)
    {
      throw new ArgumentException($"A product can have at most {MaxAdditionalImages} additional images", nameof(urls));
    }

    AdditionalImages.Clear();
    for (var i = 0; i < list.Count; i++)
    {
      AdditionalImages.Add(new ProductImage { Url = list[i], SortOrder = i });
    }
    UpdatedAt = DateTime.UtcNow;
  }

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