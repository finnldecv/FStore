namespace FStore.Basket.Infrastructure.Catalog;

/// <summary>What Basket needs to know about a product. Always comes from Catalog, never from the client.</summary>
public sealed record CatalogProduct(Guid Id, string Name, decimal Price, int StockQuantity);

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
