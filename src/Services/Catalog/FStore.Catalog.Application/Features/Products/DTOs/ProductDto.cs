namespace FStore.Catalog.Application.Features.Products.DTOs;

/// <summary>
/// <c>ImageUrl</c> is the primary image. <c>ImageUrls</c> lists every image, primary first.
/// <c>SalePrice</c>, when set, is what the shopper pays (always below <c>Price</c>).
/// </summary>
public record ProductDto(
  Guid Id,
  string Name,
  string Description,
  decimal Price,
  string Currency,
  int StockQuantity,
  Guid CategoryId,
  string? ImageUrl = null,
  decimal? SalePrice = null,
  IReadOnlyList<string>? ImageUrls = null,
  DateTime CreatedAt = default
);
