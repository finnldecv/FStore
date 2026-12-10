using System.Text.Json.Serialization;

namespace FStore.Basket.Infrastructure.Catalog;

/// <summary>What Basket needs to know about a product. Always comes from Catalog, never from the client.</summary>
public sealed record CatalogProduct(Guid Id, string Name, decimal Price, int StockQuantity, decimal? SalePrice = null)
{
  /// <summary>What the shopper pays: the sale price when there is one, otherwise the regular price.</summary>
  [JsonIgnore]
  public decimal EffectivePrice => SalePrice ?? Price;
}

public interface ICatalogClient
{
  /// <summary>
  /// Returns the product, or null when Catalog says it doesn't exist.
  /// Reads through a short Redis cache unless <paramref name="bypassCache"/> is set.
  /// Throws <see cref="FStore.Common.Exceptions.ServiceUnavailableException"/> when Catalog can't be reached.
  /// </summary>
  Task<CatalogProduct?> GetProductAsync(Guid productId, bool bypassCache = false, CancellationToken ct = default);

  /// <summary>Drops the cached copy so the next read sees fresh data.</summary>
  Task InvalidateAsync(Guid productId);
}
