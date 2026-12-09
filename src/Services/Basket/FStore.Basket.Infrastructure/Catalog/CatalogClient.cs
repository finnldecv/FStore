using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FStore.Common.Exceptions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace FStore.Basket.Infrastructure.Catalog;

public sealed class CatalogClient : ICatalogClient
{
  private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  private readonly HttpClient _http;
  private readonly IDatabase _cache;
  private readonly ILogger<CatalogClient> _logger;

  public CatalogClient(HttpClient http, IConnectionMultiplexer redis, ILogger<CatalogClient> logger)
  {
    _http = http;
    _cache = redis.GetDatabase();
    _logger = logger;
  }

  private static string Key(Guid productId) => $"catalog:product:{productId}";

  public async Task<CatalogProduct?> GetProductAsync(Guid productId, bool bypassCache = false, CancellationToken ct = default)
  {
    if (!bypassCache)
    {
      var cached = await _cache.StringGetAsync(Key(productId));
      if (!cached.IsNullOrEmpty)
        return JsonSerializer.Deserialize<CatalogProduct>(cached.ToString(), Json);
    }

    HttpResponseMessage response;
    try
    {
      response = await _http.GetAsync($"api/products/{productId}", ct);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
      _logger.LogError(ex, "Catalog request for product {ProductId} failed", productId);
      throw new ServiceUnavailableException("The product catalog is currently unavailable. Please try again.");
    }

    using (response)
    {
      if (response.StatusCode == HttpStatusCode.NotFound)
        return null;

      if (!response.IsSuccessStatusCode)
      {
        _logger.LogError("Catalog returned {StatusCode} for product {ProductId}", (int)response.StatusCode, productId);
        throw new ServiceUnavailableException("The product catalog is currently unavailable. Please try again.");
      }

      var product = await response.Content.ReadFromJsonAsync<CatalogProduct>(Json, ct)
        ?? throw new ServiceUnavailableException("The product catalog returned an unreadable response.");

      await _cache.StringSetAsync(Key(productId), JsonSerializer.Serialize(product, Json), CacheTtl);
      return product;
    }
  }

  public Task InvalidateAsync(Guid productId) => _cache.KeyDeleteAsync(Key(productId));
}
