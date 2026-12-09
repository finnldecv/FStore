using System.Collections.Concurrent;
using FStore.Basket.Infrastructure.Catalog;

namespace FStore.Basket.IntegrationTests.Fixtures;

public sealed class FakeCatalogClient : ICatalogClient
{
  private readonly ConcurrentDictionary<Guid, CatalogProduct> _products = new();

  public void Set(CatalogProduct product) => _products[product.Id] = product;

  public Task<CatalogProduct?> GetProductAsync(Guid productId, bool bypassCache = false, CancellationToken ct = default) =>
    Task.FromResult(_products.TryGetValue(productId, out var p) ? p : null);

  public Task InvalidateAsync(Guid productId) => Task.CompletedTask;
}
