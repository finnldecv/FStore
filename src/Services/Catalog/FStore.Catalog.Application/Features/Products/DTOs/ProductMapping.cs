using FStore.Catalog.Domain.Entities;

namespace FStore.Catalog.Application.Features.Products.DTOs;

public static class ProductMapping
{
  /// <summary>
  /// Maps a product whose <see cref="Product.AdditionalImages"/> are loaded.
  /// The owner id is private: pass <paramref name="includeOwner"/> only for the owner or an admin.
  /// </summary>
  public static ProductDto ToDto(this Product p, bool includeOwner = false)
  {
    var urls = new List<string>();
    if (!string.IsNullOrWhiteSpace(p.ImageUrl)) urls.Add(p.ImageUrl);
    urls.AddRange(p.AdditionalImages.OrderBy(i => i.SortOrder).Select(i => i.Url));

    return new ProductDto(
      p.Id, p.Name, p.Description,
      p.Price.Amount, p.Price.Currency,
      p.StockQuantity, p.CategoryId,
      p.ImageUrl, p.SalePrice, urls, p.CreatedAt,
      includeOwner ? p.OwnerId : null);
  }
}
